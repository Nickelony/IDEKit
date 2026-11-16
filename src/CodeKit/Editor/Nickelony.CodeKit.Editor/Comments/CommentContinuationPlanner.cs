using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>Plans the text that continues a comment on the line that Enter adds below it.</summary>
/// <remarks>
/// <para>
/// A line that is a comment by itself continues with its own marker: the line-comment delimiter,
/// any repeats of its last character such as the third slash of <c>///</c>, and the whitespace
/// that followed it. A comment line with no text after its marker ends the comment, so a second Enter does not add
/// another empty one, and a comment that trails code does not continue.
/// </para>
/// <para>
/// A block comment in the <c>/*</c> and <c>*/</c> style continues with a star: the line that opens
/// the comment adds <c>" * "</c>, and a line that starts with a star and lies inside the comment adds
/// <c>"* "</c> under it, until the line that closes the comment. A star line is code when it continues an expression,
/// as <c>* factor;</c> does, so the planner continues it only when the document shows that the comment is open
/// at the start of the line. Any other block comment style continues with nothing.
/// </para>
/// </remarks>
internal static class CommentContinuationPlanner
{
	/// <summary>Tries to plan the continuation of the comment that a line holds.</summary>
	/// <param name="previousLineText">
	/// The text of the line above the new line, up to the caret that Enter split it at.
	/// </param>
	/// <param name="syntax">The comment syntax of the language.</param>
	/// <param name="snapshot">
	/// The document that holds the line, or <see langword="null"/> when the caller has only the line.
	/// </param>
	/// <param name="previousLineOffset">The offset in <paramref name="snapshot"/> where the line starts.</param>
	/// <param name="continuation">
	/// The text that follows the indentation of the new line
	/// when the method returns <see langword="true"/>; otherwise, <see langword="null"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the new line continues a comment; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool TryPlan(
		string previousLineText,
		CommentSyntax syntax,
		ITextSnapshot? snapshot,
		int previousLineOffset,
		[NotNullWhen(true)] out string? continuation
	)
	{
		int indentation = LineTextOperations.GetLeadingWhitespaceLength(previousLineText);
		ReadOnlySpan<char> content = previousLineText.AsSpan(indentation);
		int contentOffset = previousLineOffset + indentation;

		// A line that opens a block comment is no line comment, even when the opener begins with the line delimiter, as the Lua opener does.
		continuation =
			syntax.BlockComments is { } block && content.StartsWith(block.Open, StringComparison.Ordinal)
				? FindBlockContinuation(content, syntax, snapshot, contentOffset)
				: FindLineContinuation(content, syntax.LineCommentDelimiter) ?? FindBlockContinuation(content, syntax, snapshot, contentOffset);

		return continuation is not null;
	}

	private static string? FindLineContinuation(ReadOnlySpan<char> content, string? delimiter)
	{
		if (string.IsNullOrEmpty(delimiter) || !content.StartsWith(delimiter, StringComparison.Ordinal))
			return null;

		int markerLength = delimiter.Length;

		while (markerLength < content.Length && content[markerLength] == delimiter[^1])
			markerLength++;

		int textStart = markerLength;

		while (textStart < content.Length && content[textStart] is ' ' or '\t')
			textStart++;

		// A comment line with nothing after its marker has no text to continue.
		return textStart == content.Length ? null : content[..textStart].ToString();
	}

	private static string? FindBlockContinuation(ReadOnlySpan<char> content, CommentSyntax syntax, ITextSnapshot? snapshot, int contentOffset)
	{
		if (syntax.BlockComments is not { } block || !IsStarStyle(block))
			return null;

		if (content.StartsWith(block.Open, StringComparison.Ordinal))
			return content[block.Open.Length..].Contains(block.Close, StringComparison.Ordinal) ? null : " * ";

		bool isStarLine =
			content.Length > 0
			&& content[0] == '*'
			&& (content.Length == 1 || content[1] == ' ')
			&& !content.StartsWith(block.Close, StringComparison.Ordinal);

		if (!isStarLine || content.Contains(block.Close, StringComparison.Ordinal))
			return null;

		return snapshot is not null && IsInsideBlockComment(snapshot, offset: contentOffset, syntax, block) ? "* " : null;
	}

	/// <summary>Determines whether a block comment is open at an offset, by scanning the text before it.</summary>
	private static bool IsInsideBlockComment(ITextSnapshot snapshot, int offset, CommentSyntax syntax, BlockCommentSyntax block)
	{
		string text = snapshot.GetText(0, Math.Clamp(offset, 0, snapshot.TextLength));
		CommentSpan? last = null;

		foreach (CommentSpan comment in CommentOperations.EnumerateComments(text, syntax))
			last = comment;

		// An unclosed block comment runs to the end of the scanned text, and a closed one ends with its closer.
		return last is { IsBlockComment: true } span
			&& span.Range.EndOffset == text.Length
			&& !(text.Length - span.DelimiterStart >= block.Open.Length + block.Close.Length && text.EndsWith(block.Close, StringComparison.Ordinal));
	}

	/// <summary>
	/// Determines whether the block comment is the <c>/*</c> and <c>*/</c> style, whose lines carry a star.
	/// </summary>
	private static bool IsStarStyle(BlockCommentSyntax block) =>
		block.Open.Length == 2 && block.Open[1] == '*' && block.Close.Length == 2 && block.Close[0] == '*' && block.Close[1] == block.Open[0];
}
