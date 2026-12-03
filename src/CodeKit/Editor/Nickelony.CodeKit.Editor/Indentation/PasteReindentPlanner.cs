using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// Plans the edits that move a pasted block of lines to the indentation of the place it was pasted at.
/// </summary>
/// <remarks>
/// <para>
/// The planner is stateless and engine-free: a binding captures its document after the paste, calls <see cref="Plan"/>,
/// and applies the edits in the undo step of the paste. Only the leading whitespace of the pasted lines changes,
/// and a paste of one line changes nothing.
/// </para>
/// <para>
/// The lines keep their indentation relative to each other. Their common indentation is the smallest of the lines
/// after the first one, and of the first one when it starts with whitespace, because a block copied from the middle
/// of a line has lost the indentation of its first line. The block takes a target indentation that depends
/// on the caret:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>When only whitespace precedes the caret on its line, the target is that whitespace.</description>
/// </item>
/// <item><description>When code precedes the caret, the target is the indentation of the line.</description></item>
/// <item>
/// <description>
/// At the start of a line, the target is the indentation of the line that the block pushes down when the paste
/// ends with a line break; otherwise, the indentation that <see cref="PasteReindentRequest.IndentationPolicy"/>
/// gives the line; otherwise, the indentation of the line above.
/// </description>
/// </item>
/// </list>
/// <para>
/// The new indentation is written in the style of <see cref="PasteReindentRequest.IndentationUnit"/>, and blank lines
/// stay as they are. A block that starts at its first non-whitespace character and whose later lines are all deeper
/// than its first line, such as a block header copied without its closer, takes the shallowest of those lines
/// as its base, because the text does not say how deep the first line was.
/// </para>
/// </remarks>
public static class PasteReindentPlanner
{
	/// <summary>Plans the re-indentation of a pasted block.</summary>
	/// <param name="request">The text after the paste, the range that was pasted and the indentation settings.</param>
	/// <returns>
	/// The edits in text order, in offsets of <see cref="PasteReindentRequest.Snapshot"/>, which do not overlap;
	/// empty when the block needs no change.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <see cref="PasteReindentRequest.Snapshot"/> or <see cref="PasteReindentRequest.IndentationUnit"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <see cref="PasteReindentRequest.TabSize"/> is not positive
	/// or exceeds <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	public static IReadOnlyList<TextIncrementalEdit> Plan(in PasteReindentRequest request)
	{
		ITextSnapshot snapshot = request.Snapshot;
		string unit = request.IndentationUnit;
		int tabSize = request.TabSize;

		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(unit);

		ArgumentOutOfRangeException.ThrowIfLessThan(tabSize, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(tabSize, IndentationOperations.MaxSize);

		int length = snapshot.TextLength;
		int start = Math.Clamp(request.Pasted.Offset, 0, length);
		int end = Math.Clamp(request.Pasted.EndOffset, start, length);

		if (end == start)
			return [];

		string text = snapshot.GetText(start, end - start);
		List<PastedLine> lines = Split(text, tabSize);

		if (lines.Count < 2 || !lines.Skip(1).Any(line => !line.IsBlank))
			return [];

		int common = lines.Where((line, index) => !line.IsBlank && (index > 0 || line.WhitespaceLength > 0)).Min(line => line.Columns);

		ITextLine firstLine = snapshot.GetLineByOffset(start);

		string prefix = snapshot.GetText(firstLine.Offset, start - firstLine.Offset);
		string tail = snapshot.GetText(end, snapshot.GetLineByOffset(end).EndOffset - end);

		if (!TryFindTarget(request, firstLine, prefix, tail, endsWithLineTerminator: lines[^1].IsBlank, out string target))
			return [];

		bool usesTabs = unit.Length > 0 && unit[0] == '\t';
		List<TextIncrementalEdit> edits = [];

		for (int index = 0; index < lines.Count; index++)
		{
			PastedLine line = lines[index];
			string? indentation = FindIndentation(lines, index, prefix, tail, target, common, tabSize, usesTabs);

			if (
				indentation is null
				|| (
					line.WhitespaceLength == indentation.Length
					&& string.CompareOrdinal(strA: text, indexA: line.Start, strB: indentation, indexB: 0, length: indentation.Length) == 0
				)
			)
			{
				continue;
			}

			edits.Add(new TextIncrementalEdit(new TextRange(start + line.Start, line.WhitespaceLength), indentation));
		}

		return edits;
	}

	// The leading whitespace that a pasted line takes, or null when the line stays as it is.
	private static string? FindIndentation(
		List<PastedLine> lines,
		int index,
		string prefix,
		string tail,
		string target,
		int common,
		int tabSize,
		bool usesTabs
	)
	{
		PastedLine line = lines[index];

		bool isFirst = index == 0;
		bool isLast = index == lines.Count - 1;

		if (isLast && !isFirst && line.IsBlank)
		{
			// The paste ended with a line break, so the text that followed the caret now starts the last line and keeps its place in the block.
			return tail.Length > 0 && !WhitespaceScan.IsSpaceOrTab(tail[0]) && !IsBlank(tail) ? target : null;
		}

		if (line.IsBlank)
			return null;

		int relative = line.WhitespaceLength == 0 && isFirst ? 0 : Math.Max(0, line.Columns - common);
		string relativeIndentation = Whitespace(relative, tabSize, usesTabs);

		if (!isFirst)
			return target + relativeIndentation;

		if (prefix.Length == 0)
			return target + relativeIndentation;

		// Whitespace before the caret is the indentation already, and code before the caret leaves the first line as it is.
		return IsBlank(prefix) ? relativeIndentation : null;
	}

	private static bool TryFindTarget(
		in PasteReindentRequest request,
		ITextLine firstLine,
		string prefix,
		string tail,
		bool endsWithLineTerminator,
		out string target
	)
	{
		ITextSnapshot snapshot = request.Snapshot;
		string? policyIndentation = null;
		bool hasPreviousLine = firstLine.LineNumber > 1;

		if (hasPreviousLine && (request.IndentationPolicy is not null || prefix.Length == 0))
		{
			ITextLine previous = snapshot.GetLineByNumber(firstLine.LineNumber - 1);

			string previousText = snapshot.GetText(previous.Offset, previous.Length);
			string previousIndentation = LineTextOperations.GetLeadingWhitespace(previousText);

			policyIndentation = previousIndentation;

			if (request.IndentationPolicy is { } policy)
			{
				var question = new IndentationRequest(
					PreviousLineText: previousText,
					CurrentLineText: prefix + tail,
					IndentationUnit: request.IndentationUnit,
					UseSmartIndent: true
				)
				{
					Snapshot = snapshot,
					PreviousLineOffset = previous.Offset,
				};

				EnterAction action = policy.GetEnterAction(in question);

				if (action.Kind == EnterActionKind.LeaveUnchanged)
				{
					target = string.Empty;
					return false;
				}

				policyIndentation = IndentationOperations.ApplyEnterIndent(
					previousIndentation,
					request.IndentationUnit,
					action.Kind == EnterActionKind.IndentOutdent ? EnterActionKind.None : action.Kind
				);
			}
		}

		if (prefix.Length > 0)
		{
			target = IsBlank(prefix) ? prefix : LineTextOperations.GetLeadingWhitespace(prefix);
			return true;
		}

		// At the start of a line, a block that ends with a line break pushes the line under it down, and takes that line's indentation.
		target = endsWithLineTerminator && !IsBlank(tail) ? LineTextOperations.GetLeadingWhitespace(tail) : policyIndentation ?? string.Empty;

		return true;
	}

	private static List<PastedLine> Split(string text, int tabSize)
	{
		List<PastedLine> lines = [];
		int index = 0;

		while (true)
		{
			int offset = text.AsSpan(index).IndexOfAny('\r', '\n');

			if (offset < 0)
			{
				lines.Add(Measure(text, start: index, length: text.Length - index, tabSize));
				return lines;
			}

			int contentEnd = index + offset;

			lines.Add(Measure(text, start: index, length: offset, tabSize));
			index = contentEnd + (text[contentEnd] == '\r' && contentEnd + 1 < text.Length && text[contentEnd + 1] == '\n' ? 2 : 1);
		}
	}

	private static PastedLine Measure(string text, int start, int length, int tabSize)
	{
		int columns = 0;
		int whitespaceLength = 0;

		while (whitespaceLength < length && WhitespaceScan.IsSpaceOrTab(text[start + whitespaceLength]))
		{
			columns = IndentationOperations.AdvanceColumn(columns, text[start + whitespaceLength], tabSize);
			whitespaceLength++;
		}

		return new PastedLine(start, length, whitespaceLength, columns);
	}

	private static string Whitespace(int columns, int tabSize, bool usesTabs) =>
		usesTabs ? new string('\t', columns / tabSize) + new string(' ', columns % tabSize) : new string(' ', columns);

	private static bool IsBlank(string text) => LineTextOperations.GetLeadingWhitespaceLength(text) == text.Length;

	private readonly record struct PastedLine(int Start, int Length, int WhitespaceLength, int Columns)
	{
		internal bool IsBlank => WhitespaceLength == Length;
	}
}
