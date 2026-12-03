using System.Text;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;

/// <summary>
/// Plans a multi-line completion insertion for the line it lands on, keeping its caret and tabstops on the text
/// they described.
/// </summary>
/// <remarks>
/// <para>
/// Under <see cref="CompletionInsertTextMode.AdjustIndentation"/> each continuation line takes the leading spaces
/// and tabs of the line the insertion lands on, up to the replacement offset, and each tab in the indentation the text
/// carries becomes the indentation unit of the request. Under <see cref="CompletionInsertTextMode.AsIs"/> the text
/// keeps its whitespace. In both modes every line terminator of the text becomes the terminator of the document
/// at the replacement offset.
/// </para>
/// <para>
/// An offset at the start of a continuation line maps to the start of that line's own text, after the indentation
/// the plan added, so a tabstop there stays in front of the text it stood in front of. A text without a line terminator
/// is returned as it is.
/// </para>
/// </remarks>
public static class CompletionInsertionPlanner
{
	/// <summary>Plans the insertion for the line it lands on.</summary>
	/// <param name="request">The complete input of the plan.</param>
	/// <returns>
	/// The insertion with its text, caret offset and placeholders mapped to the planned text, or the request's
	/// insertion when its text needs no change.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// The snapshot or the insertion text of <paramref name="request"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The replacement offset lies outside the snapshot, the mode is not a defined value, or a placeholder
	/// of a multi-line text lies outside the text.
	/// </exception>
	public static CompletionInsertion Plan(in CompletionInsertionPlanRequest request)
	{
		ArgumentNullException.ThrowIfNull(request.Snapshot);
		ArgumentNullException.ThrowIfNull(request.Insertion.Text);

		TextOffsetValidation.ValidateOffset(
			textLength: request.Snapshot.TextLength,
			offset: request.ReplacementOffset,
			parameterName: nameof(request),
			offsetDescription: "replacement"
		);

		if (!Enum.IsDefined(request.Mode))
			throw new ArgumentOutOfRangeException(nameof(request), request.Mode, "The insert-text mode is not defined.");

		CompletionInsertion insertion = request.Insertion;
		string text = insertion.Text;

		if (text.AsSpan().IndexOfAny('\r', '\n') < 0)
			return insertion;

		ITextLine line = request.Snapshot.GetLineByOffset(request.ReplacementOffset);
		bool adjustsIndentation = request.Mode == CompletionInsertTextMode.AdjustIndentation;

		(string planned, int[] offsetMap) = Rewrite(
			text,
			terminator: GetDocumentTerminator(request.Snapshot, line),
			indentation: adjustsIndentation ? GetIndentation(request.Snapshot, line, request.ReplacementOffset) : string.Empty,
			indentationUnit: adjustsIndentation ? request.IndentationUnit : null
		);

		if (string.Equals(planned, text, StringComparison.Ordinal))
			return insertion;

		return new CompletionInsertion(planned, MapCaretOffset(insertion.CaretOffsetInText, offsetMap))
		{
			Placeholders = MapPlaceholders(insertion.Placeholders, offsetMap),
		};
	}

	// The map holds, for each offset of the original text up to its end, the offset of the same position in the planned text.
	private static (string Text, int[] OffsetMap) Rewrite(string text, string terminator, string indentation, string? indentationUnit)
	{
		int[] offsetMap = new int[text.Length + 1];
		var builder = new StringBuilder(text.Length + indentation.Length);
		int lineStart = 0;

		while (true)
		{
			int lineEnd = FindLineEnd(text, lineStart);
			bool isContinuation = lineStart > 0;

			if (isContinuation)
				builder.Append(indentation);

			AppendLine(text, lineStart, lineEnd, indentationUnit: isContinuation ? indentationUnit : null, builder, offsetMap);

			offsetMap[lineEnd] = builder.Length;

			if (lineEnd == text.Length)
				return (builder.ToString(), offsetMap);

			int terminatorLength = lineEnd + 1 < text.Length && LineTerminatorOperations.IsCrLfPair(text[lineEnd], text[lineEnd + 1]) ? 2 : 1;

			builder.Append(terminator);

			// A position between the two characters of a CRLF pair is no position of the text, so it maps behind the new terminator.
			if (terminatorLength == 2)
				offsetMap[lineEnd + 1] = builder.Length;

			lineStart = lineEnd + terminatorLength;
		}
	}

	private static int FindLineEnd(string text, int lineStart)
	{
		int found = text.AsSpan(lineStart).IndexOfAny('\r', '\n');
		return found < 0 ? text.Length : lineStart + found;
	}

	private static void AppendLine(string text, int lineStart, int lineEnd, string? indentationUnit, StringBuilder builder, int[] offsetMap)
	{
		int index = lineStart;

		for (; index < lineEnd && WhitespaceScan.IsSpaceOrTab(text[index]); index++)
		{
			offsetMap[index] = builder.Length;

			if (text[index] == '\t' && indentationUnit is not null)
				builder.Append(indentationUnit);
			else
				builder.Append(text[index]);
		}

		for (; index < lineEnd; index++)
		{
			offsetMap[index] = builder.Length;
			builder.Append(text[index]);
		}
	}

	// The spaces and tabs the line starts with, as far as the offset: the part of the indentation that lies before the insertion.
	private static string GetIndentation(ITextSnapshot snapshot, ITextLine line, int offset)
	{
		int end = Math.Min(line.EndOffset, offset);
		int index = line.Offset;

		while (index < end && WhitespaceScan.IsSpaceOrTab(snapshot.GetCharAt(index)))
			index++;

		return snapshot.GetText(line.Offset, index - line.Offset);
	}

	// The terminator of the line, or of the line before it when the line is the last and has none, or the platform's when the document has no terminator.
	private static string GetDocumentTerminator(ITextSnapshot snapshot, ITextLine line)
	{
		ITextLine source = line;

		if (LineTerminatorProbe.GetTerminatorLength(snapshot, line.EndOffset) == 0 && line.LineNumber > 1)
			source = snapshot.GetLineByNumber(line.LineNumber - 1);

		int length = LineTerminatorProbe.GetTerminatorLength(snapshot, source.EndOffset);

		return length == 0 ? Environment.NewLine : snapshot.GetText(source.EndOffset, length);
	}

	// A caret beyond the text is left for the commit plan to clamp.
	private static int? MapCaretOffset(int? caretOffset, int[] offsetMap) =>
		caretOffset is int caret && (uint)caret < (uint)offsetMap.Length ? offsetMap[caret] : caretOffset;

	private static List<SnippetPlaceholder>? MapPlaceholders(IReadOnlyList<SnippetPlaceholder>? placeholders, int[] offsetMap)
	{
		if (placeholders is null)
			return null;

		int textLength = offsetMap.Length - 1;
		var mapped = new List<SnippetPlaceholder>(placeholders.Count);

		foreach (SnippetPlaceholder placeholder in placeholders)
		{
			TextRange range = placeholder.Range;

			TextOffsetValidation.ValidateRange(textLength, range, parameterName: nameof(placeholders), rangeDescription: "placeholder");
			mapped.Add(placeholder with { Range = TextRange.FromBounds(offsetMap[range.Offset], offsetMap[range.EndOffset]) });
		}

		return mapped;
	}
}
