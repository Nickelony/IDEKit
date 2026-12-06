using System.Text;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>
/// Creates editor-neutral line-comment edits for the lines touched by a selection: commenting, uncommenting,
/// or toggling them.
/// </summary>
/// <remarks>
/// The planner is the editor-neutral, stateless core of line-comment editing: a binding captures
/// its document into a snapshot, calls the planner, and applies the returned edit. The transformation preserves
/// each line's leading whitespace, leaves whitespace-only lines unchanged, and keeps each line's original terminator,
/// so a final unterminated line gains none. Reading snapshot line metadata is a cost the planner accepts
/// because comment toggling is a user-rate command.
/// </remarks>
public static class LineCommentPlanner
{
	/// <summary>Tries to create an edit for the requested line-comment transformation on the selected lines.</summary>
	/// <param name="request">The transformation inputs.</param>
	/// <param name="edit">
	/// The created edit when the method returns <see langword="true"/>; otherwise, <see langword="default"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the edit changes the text; otherwise, <see langword="false"/>, for a snapshot with
	/// no text, a <see cref="LineCommentRequest.Syntax"/> without a non-blank line-comment delimiter, and a
	/// transformation that leaves every selected line as it is, such as an uncomment of lines without the delimiter.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <see cref="LineCommentRequest.Snapshot"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The transformation covers every line the selection touches: a non-collapsed selection
	/// that ends at the start of a line excludes that line, while a collapsed selection at the start
	/// of a line includes it, and offsets outside the snapshot are clamped. A transformation that changes nothing
	/// returns <see langword="false"/>, so a caller that applies the edit adds no pointless undo entry.
	/// </remarks>
	public static bool TryPlan(in LineCommentRequest request, out LineCommentEdit edit)
	{
		ITextSnapshot snapshot = request.Snapshot;
		ArgumentNullException.ThrowIfNull(snapshot);

		edit = default;

		string? commentPrefix = request.Syntax.LineCommentDelimiter;

		if (string.IsNullOrWhiteSpace(commentPrefix) || snapshot.TextLength == 0)
			return false;

		int safeSelectionStart = Math.Clamp(request.Selection.Offset, 0, snapshot.TextLength);
		int safeSelectionEnd = Math.Max(safeSelectionStart, Math.Clamp(request.Selection.EndOffset, 0, snapshot.TextLength));

		ITextLine startLine = snapshot.GetLineByOffset(safeSelectionStart);
		ITextLine endLine = snapshot.GetLineByOffset(safeSelectionEnd);

		// A non-collapsed selection that ends at the start of a line does not include that line.
		if (endLine.LineNumber > startLine.LineNumber && endLine.Offset == safeSelectionEnd)
			endLine = snapshot.GetLineByNumber(endLine.LineNumber - 1);

		int lineCount = endLine.LineNumber - startLine.LineNumber + 1;

		var lines = new List<ITextLine>(lineCount);
		var lineTexts = new List<string>(lineCount);

		// The selected lines are materialized once and shared by the toggle decision and the
		// transform, so each line's text is read from the snapshot a single time.
		for (int lineNumber = startLine.LineNumber; lineNumber <= endLine.LineNumber; lineNumber++)
		{
			ITextLine line = snapshot.GetLineByNumber(lineNumber);

			lines.Add(line);
			lineTexts.Add(snapshot.GetText(line.Offset, line.Length));
		}

		LineCommentActionKind effectiveAction = request.Action;

		if (request.Action == LineCommentActionKind.Toggle)
		{
			effectiveAction = ShouldUncommentSelectedLines(lineTexts, commentPrefix)
				? LineCommentActionKind.Uncomment
				: LineCommentActionKind.Comment;
		}

		string? sharedIndentation =
			effectiveAction == LineCommentActionKind.Comment && request.Placement == LineCommentPlacementMode.AtMinimumIndentation
				? FindSharedIndentation(lineTexts)
				: null;

		// Every line is blank only once for the whole selection, so the check does not run again for each line.
		bool commentsBlankLines = sharedIndentation is not null && lineTexts.TrueForAll(IsBlank);

		var builder = new StringBuilder();

		int totalLineLength = 0;
		int lastLineTerminatorLength = 0;

		for (int index = 0; index < lines.Count; index++)
		{
			ITextLine currentLine = lines[index];

			builder.Append(
				TransformLine(
					currentLineText: lineTexts[index],
					commentPrefix,
					action: effectiveAction,
					spacing: request.Spacing,
					sharedIndentation,
					commentsBlankLines
				)
			);

			// Preserve the line's original terminator (CRLF, LF, or none for a final unterminated
			// line).
			int terminatorLength = LineTerminatorProbe.GetTerminatorLength(snapshot, currentLine.EndOffset);

			builder.Append(snapshot.GetText(currentLine.EndOffset, terminatorLength));

			totalLineLength += currentLine.Length + terminatorLength;
			lastLineTerminatorLength = terminatorLength;
		}

		string newText = builder.ToString();

		// An edit that replaces the lines with identical text would only add an undo step, so the plan is none.
		if (string.Equals(snapshot.GetText(startLine.Offset, totalLineLength), newText, StringComparison.Ordinal))
			return false;

		// The post-edit selection covers the transformed content but not the final line's terminator.
		edit = new LineCommentEdit(
			new TextRange(startLine.Offset, totalLineLength),
			newText,
			new TextRange(startLine.Offset, Math.Max(0, newText.Length - lastLineTerminatorLength))
		);

		return true;
	}

	/// <summary>Determines whether a toggle should uncomment the selected lines.</summary>
	/// <remarks>
	/// At least one non-blank line must be present, and every non-blank line must start with the line-comment
	/// delimiter after its leading indentation. The decision uses exactly the indentation rule of the uncomment
	/// transform (spaces and tabs), so every line it counts as commented is a line the transform can uncomment;
	/// a mismatch would make the toggle a permanent no-op on the affected lines.
	/// </remarks>
	private static bool ShouldUncommentSelectedLines(List<string> lineTexts, string commentPrefix)
	{
		bool foundNonWhitespaceLine = false;

		for (int index = 0; index < lineTexts.Count; index++)
		{
			string currentLineText = lineTexts[index];

			// Lines that are only spaces and tabs are ignored; at least one non-indentation-only line
			// must be present for the toggle to switch to uncommenting. The space/tab alphabet matches
			// the transforms and CommentOperations.IsBlankOrStartsWithLineComment, so a line whose only
			// whitespace is some other character is content.
			if (LineTextOperations.GetLeadingWhitespaceLength(currentLineText) == currentLineText.Length)
				continue;

			foundNonWhitespaceLine = true;

			if (!StartsWithLineComment(currentLineText, commentPrefix))
				return false;
		}

		return foundNonWhitespaceLine;
	}

	/// <summary>
	/// Determines whether the line carries the line-comment delimiter after its leading indentation,
	/// under exactly the indentation rule of the transforms.
	/// </summary>
	/// <param name="currentLineText">The line text without its terminator.</param>
	/// <param name="commentPrefix">The line-comment delimiter.</param>
	/// <returns><see langword="true"/> when the delimiter follows the leading indentation.</returns>
	private static bool StartsWithLineComment(string currentLineText, string commentPrefix)
	{
		int indentationLength = LineTextOperations.GetLeadingWhitespaceLength(currentLineText);
		return currentLineText.AsSpan(indentationLength).StartsWith(commentPrefix, StringComparison.Ordinal);
	}

	/// <summary>Applies the requested transformation to one line of text.</summary>
	/// <param name="currentLineText">The line text without its terminator.</param>
	/// <param name="commentPrefix">The line-comment delimiter.</param>
	/// <param name="action">The effective transformation to apply.</param>
	/// <param name="spacing">How a commented line follows its delimiter.</param>
	/// <param name="sharedIndentation">
	/// The indentation that every line shares when the delimiters line up, or <see langword="null"/> for none.
	/// </param>
	/// <param name="commentsBlankLines">
	/// Whether a line of whitespace only takes the delimiter too, which a placement at the shared indentation
	/// does when every selected line is blank.
	/// </param>
	/// <returns>The transformed line text.</returns>
	private static string TransformLine(
		string currentLineText,
		string commentPrefix,
		LineCommentActionKind action,
		LineCommentSpacingStyle spacing,
		string? sharedIndentation,
		bool commentsBlankLines
	)
	{
		if (action == LineCommentActionKind.Uncomment)
			return UncommentLine(currentLineText, commentPrefix);

		return sharedIndentation is null
			? CommentLine(currentLineText, commentPrefix, spacing)
			: CommentLineAtSharedIndentation(currentLineText, commentPrefix, spacing, sharedIndentation, commentsBlankLines);
	}

	/// <summary>
	/// Adds the comment delimiter after the line's leading whitespace, with a space after it when requested.
	/// </summary>
	/// <param name="currentLineText">The line text without its terminator.</param>
	/// <param name="commentPrefix">The line-comment delimiter.</param>
	/// <param name="spacing">How the delimiter is followed.</param>
	/// <returns>The commented line text.</returns>
	/// <remarks>
	/// Whitespace that is not a space or tab is content, so the delimiter is inserted before it.
	/// </remarks>
	private static string CommentLine(string currentLineText, string commentPrefix, LineCommentSpacingStyle spacing)
	{
		// Only spaces and tabs are indentation; other whitespace (for example a non-breaking space)
		// is content. A line that is only spaces and tabs is left as it is.
		if (LineTextOperations.GetLeadingWhitespaceLength(currentLineText) == currentLineText.Length)
			return currentLineText;

		int indentationLength = LineTextOperations.GetLeadingWhitespaceLength(currentLineText);
		string commentedPrefix = spacing == LineCommentSpacingStyle.SpaceAfterDelimiter ? commentPrefix + " " : commentPrefix;

		return currentLineText[..indentationLength] + commentedPrefix + currentLineText[indentationLength..];
	}

	/// <summary>
	/// Adds the delimiter after the indentation that every selected line shares, so the delimiters line up.
	/// </summary>
	/// <param name="currentLineText">The line text without its terminator.</param>
	/// <param name="commentPrefix">The line-comment delimiter.</param>
	/// <param name="spacing">How the delimiter is followed.</param>
	/// <param name="sharedIndentation">The indentation that every selected line begins with.</param>
	/// <param name="commentsBlankLines">Whether a line of whitespace only takes the delimiter as well.</param>
	/// <returns>The commented line text.</returns>
	private static string CommentLineAtSharedIndentation(
		string currentLineText,
		string commentPrefix,
		LineCommentSpacingStyle spacing,
		string sharedIndentation,
		bool commentsBlankLines
	)
	{
		if (IsBlank(currentLineText) && !commentsBlankLines)
			return currentLineText;

		string commentedPrefix = spacing == LineCommentSpacingStyle.SpaceAfterDelimiter ? commentPrefix + " " : commentPrefix;

		return currentLineText[..sharedIndentation.Length] + commentedPrefix + currentLineText[sharedIndentation.Length..];
	}

	/// <summary>
	/// Finds the longest leading run of spaces and tabs that every non-blank
	/// line begins with, or, when every line is blank, that every line begins with.
	/// </summary>
	private static string FindSharedIndentation(List<string> lineTexts)
	{
		bool allBlank = lineTexts.TrueForAll(IsBlank);
		string? shared = null;

		foreach (string lineText in lineTexts)
		{
			if (!allBlank && IsBlank(lineText))
				continue;

			string indentation = lineText[..LineTextOperations.GetLeadingWhitespaceLength(lineText)];

			shared = shared is null ? indentation : shared[..CommonPrefixLength(shared, indentation)];
		}

		return shared ?? string.Empty;
	}

	private static int CommonPrefixLength(string first, string second)
	{
		int length = 0;

		while (length < first.Length && length < second.Length && first[length] == second[length])
			length++;

		return length;
	}

	private static bool IsBlank(string lineText) => LineTextOperations.GetLeadingWhitespaceLength(lineText) == lineText.Length;

	/// <summary>
	/// Removes one leading comment delimiter and the single space that follows it when present; the space is removed
	/// regardless of the insertion setting, so edits round-trip.
	/// </summary>
	/// <param name="currentLineText">The line text without its terminator.</param>
	/// <param name="commentPrefix">The line-comment delimiter.</param>
	/// <returns>The uncommented line text, or the original text when it has no leading delimiter.</returns>
	private static string UncommentLine(string currentLineText, string commentPrefix)
	{
		// Only spaces and tabs are indentation, so whitespace such as a non-breaking space counts as
		// content and keeps the line from starting with the comment marker.
		if (!StartsWithLineComment(currentLineText, commentPrefix))
			return currentLineText;

		int indentationLength = LineTextOperations.GetLeadingWhitespaceLength(currentLineText);
		int delimiterEnd = indentationLength + commentPrefix.Length;

		// The delimiter's own trailing space is removed with it, matching the convention of
		// mainstream desktop editors; a run of spaces loses exactly one space.
		if (delimiterEnd < currentLineText.Length && currentLineText[delimiterEnd] == ' ')
			delimiterEnd++;

		return currentLineText[..indentationLength] + currentLineText[delimiterEnd..];
	}
}
