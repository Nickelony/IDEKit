using System.Text;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Builds the unified text of an inline diff view from a diff.</summary>
/// <remarks>
/// The document shows the modified text in order. A hunk shows its removed lines first
/// and its added lines after them, and the changed inline runs inside both are in the highlights. A line that ends
/// the text without a terminator gets an LF when another line follows, so every line of the document is one line of the
/// editor that shows it.
/// </remarks>
public static class InlineDiffDocumentBuilder
{
	/// <summary>Builds the document of <paramref name="result"/>.</summary>
	/// <param name="result">The diff.</param>
	/// <returns>The unified text, the origin of its lines and the runs to paint.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	public static InlineDiffDocument Build(DiffResult result)
	{
		ArgumentNullException.ThrowIfNull(result);

		var writer = new DocumentWriter();

		int original = 0;
		int modified = 0;

		foreach (DiffHunk hunk in result.Hunks)
		{
			for (; modified < hunk.Modified.Start; modified++, original++)
				writer.Append(result.ModifiedLines[modified], new InlineDiffLine(InlineDiffLineKind.Unchanged, original, modified), null);

			int removedStart = writer.Length;

			for (int lineIndex = hunk.Original.Start; lineIndex < hunk.Original.End; lineIndex++)
				writer.Append(result.OriginalLines[lineIndex], new InlineDiffLine(InlineDiffLineKind.Removed, lineIndex, -1), DiffHighlightKind.Removed);

			int addedStart = writer.Length;

			for (int lineIndex = hunk.Modified.Start; lineIndex < hunk.Modified.End; lineIndex++)
				writer.Append(result.ModifiedLines[lineIndex], new InlineDiffLine(InlineDiffLineKind.Added, -1, lineIndex), DiffHighlightKind.Added);

			AddInlineSpans(writer, result, hunk, removedStart, addedStart);

			original = hunk.Original.End;
			modified = hunk.Modified.End;
		}

		for (; modified < result.ModifiedLines.Count; modified++, original++)
			writer.Append(result.ModifiedLines[modified], new InlineDiffLine(InlineDiffLineKind.Unchanged, original, modified), null);

		return writer.ToDocument();
	}

	// An inline change holds offsets into the whole text of its side, so the offset inside the hunk moves to where the hunk's lines start in the
	// unified text.
	private static void AddInlineSpans(DocumentWriter writer, DiffResult result, DiffHunk hunk, int removedStart, int addedStart)
	{
		int originalBase = result.GetOriginalSpan(hunk.Original).Start;
		int modifiedBase = result.GetModifiedSpan(hunk.Modified).Start;

		foreach (InlineChange change in hunk.InlineChanges)
		{
			if (!change.Original.IsEmpty)
				writer.AddInlineSpan(removedStart + change.Original.Start - originalBase, change.Original.Length, DiffHighlightKind.Removed);

			if (!change.Modified.IsEmpty)
				writer.AddInlineSpan(addedStart + change.Modified.Start - modifiedBase, change.Modified.Length, DiffHighlightKind.Added);
		}
	}

	private sealed class DocumentWriter
	{
		private readonly StringBuilder _text = new();
		private readonly List<InlineDiffLine> _lines = [];
		private readonly List<DiffLineSpan> _lineSpans = [];
		private readonly List<DiffInlineSpan> _inlineSpans = [];

		private bool _lastLineIsOpen;

		internal int Length => _text.Length + (_lastLineIsOpen ? 1 : 0);

		internal void Append(string line, InlineDiffLine origin, DiffHighlightKind? kind)
		{
			if (_lastLineIsOpen)
				_text.Append('\n');

			_text.Append(line);

			// An empty line is the empty last line of a side whose text ends with a terminator, and it is a line of the editor like any other,
			// so a line that follows it needs the separator.
			_lastLineIsOpen = line.Length == 0 || line[^1] is not '\n' and not '\r';

			if (kind is { } highlight)
				AddLine(_lines.Count, highlight);

			_lines.Add(origin);
		}

		internal void AddInlineSpan(int offset, int length, DiffHighlightKind kind) =>
			_inlineSpans.Add(new DiffInlineSpan(new TextRange(offset, length), kind));

		internal InlineDiffDocument ToDocument() => new(_text.ToString(), [.. _lines], DiffHighlightMap.Create(_lineSpans, _inlineSpans));

		// A run of the same kind on neighboring lines is one span.
		private void AddLine(int lineIndex, DiffHighlightKind kind)
		{
			if (
				_lineSpans.Count > 0
				&& _lineSpans[^1] is { Kind: var previousKind, Lines: var previous }
				&& previousKind == kind
				&& previous.End == lineIndex
			)
			{
				_lineSpans[^1] = new DiffLineSpan(new LineSpan(previous.Start, previous.Count + 1), kind);
			}
			else
			{
				_lineSpans.Add(new DiffLineSpan(new LineSpan(lineIndex, 1), kind));
			}
		}
	}
}
