using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>
/// Plans the commands that <see cref="LineEditKind"/> names, such as moving, joining and sorting lines
/// and converting case.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The planner is stateless and engine-free. A binding captures
/// its document into a snapshot, calls <see cref="TryPlan"/>, prepares the edits against the snapshot,
/// and applies them as one undo step.
/// </description>
/// </item>
/// <item>
/// <description>
/// The commands
/// that work on lines act on the lines the selection touches: a non-empty selection that ends at the start of a line
/// excludes that line, and a collapsed selection acts on the caret's line. <see cref="LineEditKind.DeleteToLineEnd"/>,
/// <see cref="LineEditKind.TransposeCharacters"/> and <see cref="LineEditKind.TransposeWords"/> act from the caret, and
/// the case commands act on the selected text, or on the word at the caret when nothing is selected.
/// </description>
/// </item>
/// <item>
/// <description>
/// A copy takes the terminator of the block's last line,
/// otherwise the nearest earlier terminator, otherwise <see cref="LineEditRequest.FallbackLineTerminator"/>,
/// otherwise <see cref="Environment.NewLine"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A move or a join never changes the number of terminators, so a text without a final terminator
/// stays without one, and a move keeps the terminator of every line it moves, so a move down followed by a move
/// up restores the text.
/// </description>
/// </item>
/// </list>
/// </remarks>
public static class LineEditPlanner
{
	/// <summary>Tries to plan a line command.</summary>
	/// <param name="request">The command and the text it acts on.</param>
	/// <param name="plan">
	/// The planned edits and selection
	/// when the method returns <see langword="true"/>; otherwise, <see langword="default"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the command changes the text; otherwise, <see langword="false"/>,
	/// for example for a move above the first line, a move below the last line, a join on the last line, or a delete
	/// in an empty text.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <see cref="LineEditRequest.Snapshot"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <see cref="LineEditRequest.Kind"/> is not a member of <see cref="LineEditKind"/>, or
	/// <see cref="LineEditRequest.FallbackLineTerminator"/> is not a defined terminator.
	/// </exception>
	/// <remarks>
	/// A move deletes the line it steps over and inserts it on the other side of the block,
	/// so the block keeps its own text. The caret and the selection keep their place in the block, except after a join,
	/// which collapses them to the last junction, and after a delete, which places the caret on the line that took
	/// the block's place, in the same column when the line is long enough.
	/// </remarks>
	public static bool TryPlan(in LineEditRequest request, out LineEditPlan plan)
	{
		ITextSnapshot snapshot = request.Snapshot;
		ArgumentNullException.ThrowIfNull(snapshot);

		if (!Enum.IsDefined(request.Kind))
			throw new ArgumentOutOfRangeException(nameof(request), request.Kind, "The line command is not a member of LineEditKind.");

		if (request.FallbackLineTerminator is { } fallbackTerminator && !Enum.IsDefined(fallbackTerminator))
			throw new ArgumentOutOfRangeException(nameof(request), fallbackTerminator, "The fallback line terminator is not defined.");

		var context = new PlanContext(
			snapshot,
			selection: request.Selection,
			foldedRanges: request.FoldedRanges,
			fallbackLineTerminator: request.FallbackLineTerminator
		)
		{
			IndentationPolicy = request.IndentationPolicy,
			IndentationUnit = request.IndentationUnit,
		};

		LineEditPlan? planned = request.Kind switch
		{
			LineEditKind.DuplicateLinesUp => context.DuplicateLinesUp(),
			LineEditKind.DuplicateLinesDown => context.DuplicateLinesDown(),
			LineEditKind.MoveLinesUp => context.MoveLinesUp(),
			LineEditKind.MoveLinesDown => context.MoveLinesDown(),
			LineEditKind.JoinLines => context.JoinLines(),
			LineEditKind.DeleteLines => context.DeleteLines(),
			LineEditKind.InsertLineBelow => context.InsertLineBelow(),
			LineEditKind.InsertLineAbove => context.InsertLineAbove(),
			LineEditKind.DeleteToLineEnd => context.DeleteToLineEnd(),
			LineEditKind.ToggleCase => context.ToggleCase(),
			LineEditKind.SortLinesAscending => context.SortLines(descending: false),
			LineEditKind.SortLinesDescending => context.SortLines(descending: true),
			LineEditKind.ReverseLines => context.ReverseLines(),
			LineEditKind.RemoveDuplicateLines => context.RemoveDuplicateLines(),
			LineEditKind.TrimTrailingWhitespace => context.TrimTrailingWhitespace(),

			LineEditKind.ConvertToTitleCase
			or LineEditKind.ConvertToCamelCase
			or LineEditKind.ConvertToSnakeCase
			or LineEditKind.ConvertToKebabCase => context.ConvertCase(request.Kind),

			LineEditKind.TransposeCharacters => context.TransposeCharacters(),
			LineEditKind.TransposeWords => context.TransposeWords(),
			_ => throw new ArgumentOutOfRangeException(nameof(request), request.Kind, "The line command has no plan."),
		};

		plan = planned ?? default;

		return planned is not null;
	}

	internal static EditorSelection CaretAt(int offset) => new(offset, new TextRange(offset, 0));

	private sealed class PlanContext
	{
		private readonly ITextSnapshot _snapshot;
		private readonly EditorSelection _selection;
		private readonly LineTerminator? _fallbackLineTerminator;
		private readonly List<(int First, int Last)> _folds;

		private readonly int _firstLineNumber;
		private readonly int _lastLineNumber;

		internal IIndentationPolicy? IndentationPolicy { get; init; }

		internal string? IndentationUnit { get; init; }

		internal PlanContext(
			ITextSnapshot snapshot,
			EditorSelection selection,
			IReadOnlyList<TextRange>? foldedRanges,
			LineTerminator? fallbackLineTerminator
		)
		{
			_snapshot = snapshot;

			int length = snapshot.TextLength;
			int caret = Math.Clamp(selection.CaretOffset, 0, length);
			int start = Math.Clamp(selection.Selection.Offset, 0, length);
			int end = Math.Clamp(selection.Selection.EndOffset, start, length);

			if (start == end)
				start = end = caret;

			_selection = new EditorSelection(caret, TextRange.FromBounds(start, end));
			_folds = MapFolds(snapshot, foldedRanges);
			_fallbackLineTerminator = fallbackLineTerminator;

			int firstLineNumber = snapshot.GetLineByOffset(start).LineNumber;
			ITextLine endLine = snapshot.GetLineByOffset(end);
			int lastLineNumber = endLine.LineNumber;

			// A non-collapsed selection that ends at the start of a line does not include that line.
			if (lastLineNumber > firstLineNumber && endLine.Offset == end)
				lastLineNumber--;

			(_firstLineNumber, _lastLineNumber) = ExpandOverFolds(firstLineNumber, lastLineNumber);
		}

		internal LineEditPlan? DuplicateLinesUp()
		{
			string copy = BlockText() + TerminatorAtOrBefore(_lastLineNumber);
			return new LineEditPlan([Insert(LineStart(_firstLineNumber), copy)], _selection);
		}

		internal LineEditPlan? DuplicateLinesDown()
		{
			string copy = TerminatorAtOrBefore(_lastLineNumber) + BlockText();
			return new LineEditPlan([Insert(LineEnd(_lastLineNumber), copy)], Shift(_selection, copy.Length));
		}

		internal LineEditPlan? MoveLinesUp()
		{
			if (_firstLineNumber == 1)
				return null;

			int stepFirst = _firstLineNumber - 1;

			while (FindFold(stepFirst, startsAbove: true) is { } fold)
				stepFirst = fold.First;

			int stepStart = LineStart(stepFirst);
			int blockStart = LineStart(_firstLineNumber);
			int blockEnd = LineEnd(_lastLineNumber);

			// The stepped-over lines leave with their terminator and return after the block. A block that ends the text has no terminator to
			// return them behind, so they bring the one they left with.
			string stepped = _snapshot.GetText(stepStart, blockStart - stepStart);
			bool blockHasTerminator = LineTerminatorProbe.GetTerminatorLength(_snapshot, blockEnd) > 0;

			TextIncrementalEdit insertion;

			if (blockHasTerminator)
			{
				insertion = Insert(LineStartAfter(_lastLineNumber), stepped);
			}
			else
			{
				int terminatorLength = TrailingTerminatorLength(stepped);
				insertion = Insert(blockEnd, stepped[^terminatorLength..] + stepped[..^terminatorLength]);
			}

			return new LineEditPlan(
				[new TextIncrementalEdit(new TextRange(stepStart, blockStart - stepStart), string.Empty), insertion],
				Shift(_selection, stepStart - blockStart)
			);
		}

		internal LineEditPlan? MoveLinesDown()
		{
			if (_lastLineNumber >= _snapshot.LineCount)
				return null;

			int stepLast = _lastLineNumber + 1;

			while (FindFold(stepLast, startsAbove: false) is { } fold)
				stepLast = fold.Last;

			int blockStart = LineStart(_firstLineNumber);
			int blockEnd = LineEnd(_lastLineNumber);
			int stepEnd = LineEnd(stepLast);

			// The stepped-over lines leave and return before the block, and every line keeps its own terminator, as a move up keeps it.
			// The lines come back with the terminator that followed them, and the block takes the one that followed it. A last stepped line
			// with no terminator comes back with the block's, which keeps the text without a final one.
			string stepped = _snapshot.GetText(blockEnd, stepEnd - blockEnd);

			int blockTerminatorLength = LineTerminatorProbe.GetTerminatorLength(_snapshot, blockEnd);
			int steppedTerminatorLength = LineTerminatorProbe.GetTerminatorLength(_snapshot, stepEnd);

			string blockTerminator = stepped[..blockTerminatorLength];
			string steppedLines = stepped[blockTerminatorLength..];
			string steppedTerminator = _snapshot.GetText(stepEnd, steppedTerminatorLength);

			if (steppedTerminatorLength == 0 || string.Equals(blockTerminator, steppedTerminator, StringComparison.Ordinal))
			{
				string returned = steppedLines + blockTerminator;

				// An empty block leaves nothing between the insertion and the removal, so one replacement carries both.
				IReadOnlyList<TextIncrementalEdit> edits =
					blockStart == blockEnd
						? [new TextIncrementalEdit(TextRange.FromBounds(blockStart, stepEnd), returned)]
						: [Insert(blockStart, returned), new TextIncrementalEdit(TextRange.FromBounds(blockEnd, stepEnd), string.Empty)];

				return new LineEditPlan(edits, ShiftWithin(_selection, stepEnd - blockEnd, edits));
			}

			// The terminators differ, so the one after the stepped lines moves with them and the block's terminator moves behind the block.
			IReadOnlyList<TextIncrementalEdit> mixedEdits =
				blockStart == blockEnd
					?
					[
						new TextIncrementalEdit(
							TextRange.FromBounds(blockStart, stepEnd + steppedTerminatorLength),
							steppedLines + steppedTerminator + blockTerminator
						),
					]
					:
					[
						Insert(blockStart, steppedLines + steppedTerminator),
						new TextIncrementalEdit(TextRange.FromBounds(blockEnd, stepEnd + steppedTerminatorLength), blockTerminator),
					];

			return new LineEditPlan(mixedEdits, ShiftWithin(_selection, steppedLines.Length + steppedTerminatorLength, mixedEdits));
		}

		internal LineEditPlan? JoinLines()
		{
			int lastLineNumber = _lastLineNumber;

			if (_firstLineNumber == lastLineNumber)
				lastLineNumber++;

			if (lastLineNumber > _snapshot.LineCount)
				return null;

			var edits = new List<TextIncrementalEdit>(lastLineNumber - _firstLineNumber);
			ITextLine first = _snapshot.GetLineByNumber(_firstLineNumber);

			string leftText = _snapshot.GetText(first.Offset, first.Length);

			int delta = 0;
			int caret = first.EndOffset;

			for (int number = _firstLineNumber; number < lastLineNumber; number++)
			{
				ITextLine next = _snapshot.GetLineByNumber(number + 1);
				string nextText = _snapshot.GetText(next.Offset, next.Length);
				int indentation = LineTextOperations.GetLeadingWhitespaceLength(nextText);
				bool nextIsBlank = indentation == nextText.Length;
				int joinStart = LineEnd(number);

				// A line of whitespace only joins as nothing, and a junction next to whitespace or an empty side takes no space of its own.
				bool takesSpace = !nextIsBlank && leftText.Length > 0 && leftText[^1] is not (' ' or '\t');
				string separator = takesSpace ? " " : string.Empty;
				int joinEnd = nextIsBlank ? next.EndOffset : next.Offset + indentation;

				edits.Add(new TextIncrementalEdit(TextRange.FromBounds(joinStart, joinEnd), separator));

				caret = joinStart + delta;
				delta += separator.Length - (joinEnd - joinStart);

				if (!nextIsBlank)
					leftText = nextText[indentation..];
			}

			return new LineEditPlan(edits, new EditorSelection(caret, new TextRange(caret, 0)));
		}

		internal LineEditPlan? DeleteLines()
		{
			int textLength = _snapshot.TextLength;

			if (textLength == 0)
				return null;

			int character = _selection.CaretOffset - _snapshot.GetLineByOffset(_selection.CaretOffset).Offset;

			TextRange removed;
			int caret;

			if (_lastLineNumber < _snapshot.LineCount)
			{
				// The line below takes the place of the block.
				removed = TextRange.FromBounds(LineStart(_firstLineNumber), LineStart(_lastLineNumber + 1));
				caret = removed.Offset + Math.Min(character, _snapshot.GetLineByNumber(_lastLineNumber + 1).Length);
			}
			else if (_firstLineNumber > 1)
			{
				// A block that ends the text takes the terminator before it along, and the line above becomes the last line.
				removed = TextRange.FromBounds(LineEnd(_firstLineNumber - 1), LineEnd(_lastLineNumber));
				caret = LineStart(_firstLineNumber - 1) + Math.Min(character, _snapshot.GetLineByNumber(_firstLineNumber - 1).Length);
			}
			else
			{
				removed = new TextRange(0, textLength);
				caret = 0;
			}

			return new LineEditPlan([new TextIncrementalEdit(removed, string.Empty)], new EditorSelection(caret, new TextRange(caret, 0)));
		}

		internal LineEditPlan? InsertLineBelow()
		{
			string indentation = IndentationOfNewLine(previousNumber: _lastLineNumber, besideNumber: _lastLineNumber, appendsText: true);
			string text = TerminatorAtOrBefore(_lastLineNumber) + indentation;

			int offset = LineEnd(_lastLineNumber);

			return new LineEditPlan([Insert(offset, text)], CaretAt(offset + text.Length));
		}

		internal LineEditPlan? InsertLineAbove()
		{
			string indentation = IndentationOfNewLine(previousNumber: _firstLineNumber - 1, besideNumber: _firstLineNumber, appendsText: false);
			int offset = LineStart(_firstLineNumber);

			return new LineEditPlan([Insert(offset, indentation + TerminatorAtOrBefore(_lastLineNumber))], CaretAt(offset + indentation.Length));
		}

		internal LineEditPlan? DeleteToLineEnd()
		{
			int caret = _selection.CaretOffset;
			int lineEnd = _snapshot.GetLineByOffset(caret).EndOffset;
			int removedEnd = lineEnd;

			// At the end of a line the line break goes, so the next line joins it.
			if (caret == lineEnd)
			{
				int terminatorLength = LineTerminatorProbe.GetTerminatorLength(_snapshot, lineEnd);

				if (terminatorLength == 0)
					return null;

				removedEnd += terminatorLength;
			}

			return new LineEditPlan([new TextIncrementalEdit(TextRange.FromBounds(caret, removedEnd), string.Empty)], CaretAt(caret));
		}

		internal LineEditPlan? ToggleCase()
		{
			TextRange range = _selection.Selection;

			if (range.Length == 0)
				range = CaretWordProbe.FindWordAt(_snapshot, range.Offset);

			if (range.Length == 0)
				return null;

			string text = _snapshot.GetText(range.Offset, range.Length);
			string upper = text.ToUpperInvariant();
			string toggled = string.Equals(text, upper, StringComparison.Ordinal) ? text.ToLowerInvariant() : upper;

			// A text with no letter, or one whose case change would change its length, stays as it is.
			if (string.Equals(text, toggled, StringComparison.Ordinal) || toggled.Length != text.Length)
				return null;

			return new LineEditPlan([new TextIncrementalEdit(range, toggled)], _selection);
		}

		internal LineEditPlan? SortLines(bool descending) => LineBlockPlanner.Sort(_snapshot, FindUnits(), descending);

		internal LineEditPlan? ReverseLines() => LineBlockPlanner.Reverse(_snapshot, FindUnits());

		internal LineEditPlan? RemoveDuplicateLines() => LineBlockPlanner.RemoveDuplicates(_snapshot, FindUnits());

		internal LineEditPlan? TrimTrailingWhitespace() =>
			LineBlockPlanner.TrimTrailingWhitespace(snapshot: _snapshot, firstLineNumber: _firstLineNumber, lastLineNumber: _lastLineNumber, selection: _selection);

		internal LineEditPlan? ConvertCase(LineEditKind kind) => CaseConversionPlanner.Plan(_snapshot, _selection, kind);

		internal LineEditPlan? TransposeCharacters() => TranspositionPlanner.TransposeCharacters(_snapshot, _selection.CaretOffset);

		internal LineEditPlan? TransposeWords() => TranspositionPlanner.TransposeWords(_snapshot, _selection.CaretOffset);

		// A unit is a line, or the lines of a collapsed fold, so a command that orders lines moves a fold whole.
		private List<(int First, int Last)> FindUnits()
		{
			var units = new List<(int First, int Last)>();

			for (int lineNumber = _firstLineNumber; lineNumber <= _lastLineNumber; lineNumber++)
			{
				int last = lineNumber;

				foreach ((int foldFirst, int foldLast) in _folds)
				{
					if (foldFirst == lineNumber && foldLast > last)
						last = foldLast;
				}

				units.Add((lineNumber, last));
				lineNumber = last;
			}

			return units;
		}

		// The indentation of a line that starts below or above a block: the policy answers as for a line that a line break creates after the
		// previous line, and without a policy or after a LeaveUnchanged the line takes the indentation of the line it starts beside.
		private string IndentationOfNewLine(int previousNumber, int besideNumber, bool appendsText)
		{
			string besideIndentation = LineTextOperations.GetLeadingWhitespace(TextOfLine(besideNumber));

			if (IndentationPolicy is null || IndentationUnit is null || previousNumber < 1)
				return besideIndentation;

			ITextLine previous = _snapshot.GetLineByNumber(previousNumber);
			string previousText = _snapshot.GetText(previous.Offset, previous.Length);

			var request = new IndentationRequest(PreviousLineText: previousText, CurrentLineText: string.Empty, IndentationUnit, UseSmartIndent: true)
			{
				Snapshot = _snapshot,
				PreviousLineOffset = previous.Offset,
			};

			EnterAction action = IndentationPolicy.GetEnterAction(in request);

			if (action.Kind == EnterActionKind.LeaveUnchanged)
				return besideIndentation;

			string indentation = IndentationOperations.ApplyEnterIndent(
				LineTextOperations.GetLeadingWhitespace(previousText),
				IndentationUnit,
				action.Kind
			);

			return appendsText ? indentation + action.AppendText : indentation;
		}

		private string TextOfLine(int number)
		{
			ITextLine line = _snapshot.GetLineByNumber(number);
			return _snapshot.GetText(line.Offset, line.Length);
		}

		private static EditorSelection Shift(EditorSelection selection, int amount)
		{
			return new EditorSelection(
				selection.CaretOffset + amount,
				new TextRange(selection.Selection.Offset + amount, selection.Selection.Length)
			);
		}

		// A block that steps over the empty last line moves by the terminator of that step, which the text does not keep, so the shifted
		// selection can end past the text; it stops at the end of the text the edits leave.
		private EditorSelection ShiftWithin(EditorSelection selection, int amount, IReadOnlyList<TextIncrementalEdit> edits)
		{
			int length = _snapshot.TextLength + edits.Sum(edit => edit.NewText.Length - edit.Range.Length);

			EditorSelection shifted = Shift(selection, amount);

			return new EditorSelection(
				Math.Min(shifted.CaretOffset, length),
				TextRange.FromBounds(Math.Min(shifted.Selection.Offset, length), Math.Min(shifted.Selection.EndOffset, length))
			);
		}

		private static TextIncrementalEdit Insert(int offset, string text) => new(new TextRange(offset, 0), text);

		private static int TrailingTerminatorLength(string text)
		{
			if (text.EndsWith("\r\n", StringComparison.Ordinal))
				return 2;

			return text.Length > 0 && LineTerminatorOperations.IsTerminator(text[^1]) ? 1 : 0;
		}

		private static List<(int First, int Last)> MapFolds(ITextSnapshot snapshot, IReadOnlyList<TextRange>? foldedRanges)
		{
			var folds = new List<(int First, int Last)>();

			if (foldedRanges is null)
				return folds;

			int length = snapshot.TextLength;

			foreach (TextRange range in foldedRanges)
			{
				int first = snapshot.GetLineByOffset(Math.Min(range.Offset, length)).LineNumber;
				int last = snapshot.GetLineByOffset(Math.Min(range.EndOffset, length)).LineNumber;

				if (last > first)
					folds.Add((first, last));
			}

			return folds;
		}

		/// <summary>Widens the lines to take every fold that reaches into them whole.</summary>
		private (int First, int Last) ExpandOverFolds(int first, int last)
		{
			bool changed = true;

			while (changed)
			{
				changed = false;

				foreach ((int foldFirst, int foldLast) in _folds)
				{
					if (foldFirst > last || foldLast < first || (foldFirst >= first && foldLast <= last))
						continue;

					first = Math.Min(first, foldFirst);
					last = Math.Max(last, foldLast);
					changed = true;
				}
			}

			return (first, last);
		}

		/// <summary>
		/// Finds a fold that holds a line the move steps onto and reaches past it, away from the block.
		/// </summary>
		/// <param name="lineNumber">The line that the move steps onto.</param>
		/// <param name="startsAbove">
		/// <see langword="true"/> for a fold that starts above the line, otherwise for one that ends below it.
		/// </param>
		private (int First, int Last)? FindFold(int lineNumber, bool startsAbove)
		{
			foreach ((int first, int last) in _folds)
			{
				if (first > lineNumber || last < lineNumber)
					continue;

				if (startsAbove ? first < lineNumber : last > lineNumber)
					return (first, last);
			}

			return null;
		}

		private int LineStart(int number) => _snapshot.GetLineByNumber(number).Offset;

		private int LineEnd(int number) => _snapshot.GetLineByNumber(number).EndOffset;

		private int LineStartAfter(int number) => LineEnd(number) + LineTerminatorProbe.GetTerminatorLength(_snapshot, LineEnd(number));

		/// <summary>The text of the block without the terminator of its last line.</summary>
		private string BlockText() => _snapshot.GetText(LineStart(_firstLineNumber), LineEnd(_lastLineNumber) - LineStart(_firstLineNumber));

		/// <summary>
		/// The terminator after a line, or the nearest earlier one, or the one the request names, or the platform's.
		/// </summary>
		private string TerminatorAtOrBefore(int number)
		{
			for (int lineNumber = number; lineNumber >= 1; lineNumber--)
			{
				int end = LineEnd(lineNumber);
				int length = LineTerminatorProbe.GetTerminatorLength(_snapshot, end);

				if (length > 0)
					return _snapshot.GetText(end, length);
			}

			return _fallbackLineTerminator is { } fallback ? LineTerminatorOperations.GetText(fallback) : Environment.NewLine;
		}
	}
}
