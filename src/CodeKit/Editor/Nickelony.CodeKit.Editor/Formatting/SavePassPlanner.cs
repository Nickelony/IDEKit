using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Formatting;

/// <summary>
/// Plans the one pass before a save: the final newline, the trailing whitespace and the line terminators, as one batch
/// of edits.
/// </summary>
/// <remarks>
/// <para>
/// The planner is stateless and engine-free: a binding captures its document
/// into a snapshot, calls <see cref="Plan"/> and applies the edits as one undo step. The three changes share one walk
/// over the lines, and a line that needs more than one of them gets one edit, so the edits never overlap and the pass
/// is one planned edit.
/// </para>
/// <para>
/// Only spaces and tabs count as trailing whitespace, as for <see cref="TrimTrailingWhitespaceFormatter"/>. The trim spares the lines of
/// the carets of <see cref="SavePassRequest.CaretOffsets"/> and <see cref="SavePassOptions.ExtraCaretOffsets"/>, and the line before
/// each entry of <see cref="SavePassOptions.LiteralLineNumbers"/>, which is the line whose end lies inside the literal. A text that is
/// empty stays empty, and a text whose last line is blank ends with the terminator before it.
/// </para>
/// </remarks>
public static class SavePassPlanner
{
	/// <summary>Plans the edits that bring a text to the form that the options ask for.</summary>
	/// <param name="request">The text, the options and the carets.</param>
	/// <returns>The edits in text order, or an empty list when the text already has the form.</returns>
	/// <exception cref="ArgumentNullException">
	/// <see cref="SavePassRequest.Snapshot"/> or <see cref="SavePassRequest.Options"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <see cref="SavePassOptions.LineTerminator"/> or <see cref="SavePassRequest.FallbackLineTerminator"/> is not a defined terminator.
	/// </exception>
	/// <remarks>
	/// The final newline takes <see cref="SavePassOptions.LineTerminator"/>,
	/// otherwise the last terminator of the text, otherwise <see cref="SavePassRequest.FallbackLineTerminator"/>,
	/// otherwise <see cref="Environment.NewLine"/>.
	/// </remarks>
	public static IReadOnlyList<TextIncrementalEdit> Plan(in SavePassRequest request)
	{
		ITextSnapshot snapshot = request.Snapshot;
		SavePassOptions options = request.Options;

		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(options);

		if (options.LineTerminator is { } optionTerminator && !Enum.IsDefined(optionTerminator))
			throw new ArgumentOutOfRangeException(nameof(request), optionTerminator, "The line terminator of the options is not defined.");

		if (request.FallbackLineTerminator is { } fallbackTerminator && !Enum.IsDefined(fallbackTerminator))
			throw new ArgumentOutOfRangeException(nameof(request), fallbackTerminator, "The fallback line terminator is not defined.");

		string? target = GetTerminator(options.LineTerminator);

		if (!options.InsertFinalNewline && !options.TrimTrailingWhitespace && target is null)
			return [];

		HashSet<int> sparedLineNumbers = FindCaretLineNumbers(snapshot, request.CaretOffsets, options.ExtraCaretOffsets);

		// An entry of the set names a line that begins inside a literal, so the line before it ends inside the literal and keeps its whitespace.
		foreach (int lineNumber in options.LiteralLineNumbers)
			sparedLineNumbers.Add(lineNumber - 1);

		string? finalTerminator = null;

		List<TextIncrementalEdit> edits = [];

		foreach (ITextLine line in snapshot.Lines)
		{
			int contentEnd = line.EndOffset;
			int terminatorLength = LineTerminatorProbe.GetTerminatorLength(snapshot, contentEnd);
			int keptEnd = contentEnd;

			if (options.TrimTrailingWhitespace && !sparedLineNumbers.Contains(line.LineNumber))
			{
				while (keptEnd > line.Offset && WhitespaceScan.IsSpaceOrTab(snapshot.GetCharAt(keptEnd - 1)))
					keptEnd--;
			}

			bool trims = keptEnd < contentEnd;

			string? conversion =
				target is not null && terminatorLength > 0 && !Matches(snapshot, offset: contentEnd, length: terminatorLength, terminator: target)
					? target
					: null;

			bool endsWithoutTerminator = terminatorLength == 0 && options.InsertFinalNewline && keptEnd > line.Offset;

			if (!trims && conversion is null && !endsWithoutTerminator)
				continue;

			if (conversion is not null)
			{
				edits.Add(new TextIncrementalEdit(TextRange.FromBounds(keptEnd, contentEnd + terminatorLength), conversion));
			}
			else if (endsWithoutTerminator)
			{
				finalTerminator ??= target ?? FindLastTerminator(snapshot) ?? GetTerminator(request.FallbackLineTerminator) ?? Environment.NewLine;
				edits.Add(new TextIncrementalEdit(TextRange.FromBounds(keptEnd, contentEnd), finalTerminator));
			}
			else
			{
				edits.Add(new TextIncrementalEdit(TextRange.FromBounds(keptEnd, contentEnd), string.Empty));
			}
		}

		return edits;
	}

	private static HashSet<int> FindCaretLineNumbers(ITextSnapshot snapshot, IReadOnlyList<int>? caretOffsets, IReadOnlyList<int>? extraCaretOffsets)
	{
		HashSet<int> lineNumbers = [];

		foreach (int offset in (caretOffsets ?? []).Concat(extraCaretOffsets ?? []))
			lineNumbers.Add(snapshot.GetLineByOffset(Math.Clamp(offset, 0, snapshot.TextLength)).LineNumber);

		return lineNumbers;
	}

	private static string? FindLastTerminator(ITextSnapshot snapshot)
	{
		for (int number = snapshot.LineCount; number >= 1; number--)
		{
			ITextLine line = snapshot.GetLineByNumber(number);
			int length = LineTerminatorProbe.GetTerminatorLength(snapshot, line.EndOffset);

			if (length > 0)
				return snapshot.GetText(line.EndOffset, length);
		}

		return null;
	}

	private static string? GetTerminator(LineTerminator? terminator) => terminator is { } value ? LineTerminatorOperations.GetText(value) : null;

	private static bool Matches(ITextSnapshot snapshot, int offset, int length, string terminator)
	{
		if (length != terminator.Length)
			return false;

		for (int index = 0; index < length; index++)
		{
			if (snapshot.GetCharAt(offset + index) != terminator[index])
				return false;
		}

		return true;
	}
}
