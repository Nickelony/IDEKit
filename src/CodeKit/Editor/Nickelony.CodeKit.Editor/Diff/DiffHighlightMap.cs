using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>The lines and inline runs of one editor's document that a diff view paints, read from a diff.</summary>
/// <remarks>
/// A changed run on the original side is <see cref="DiffHighlightKind.Removed"/>, and one on the modified
/// side is <see cref="DiffHighlightKind.Added"/>. A hunk that has no lines on this side becomes an empty line span
/// of the opposite kind, which marks where the other side has lines this side lacks.
/// </remarks>
public sealed class DiffHighlightMap
{
	private DiffHighlightMap(IReadOnlyList<DiffLineSpan> lineSpans, IReadOnlyList<DiffInlineSpan> inlineSpans)
	{
		LineSpans = lineSpans;
		InlineSpans = inlineSpans;
	}

	/// <summary>A map that paints nothing.</summary>
	public static DiffHighlightMap Empty { get; } = new([], []);

	/// <summary>The line runs in document order.</summary>
	public IReadOnlyList<DiffLineSpan> LineSpans { get; }

	/// <summary>The inline runs in document order.</summary>
	public IReadOnlyList<DiffInlineSpan> InlineSpans { get; }

	/// <summary>Reads the runs of the original text.</summary>
	/// <param name="result">The diff.</param>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	public static DiffHighlightMap ForOriginal(DiffResult result)
	{
		ArgumentNullException.ThrowIfNull(result);

		return Create(
			result,
			getLines: hunk => hunk.Original,
			getCharacters: change => change.Original,
			kind: DiffHighlightKind.Removed,
			markerKind: DiffHighlightKind.Added
		);
	}

	/// <summary>Reads the runs of the modified text.</summary>
	/// <param name="result">The diff.</param>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	public static DiffHighlightMap ForModified(DiffResult result)
	{
		ArgumentNullException.ThrowIfNull(result);

		return Create(
			result,
			getLines: hunk => hunk.Modified,
			getCharacters: change => change.Modified,
			kind: DiffHighlightKind.Added,
			markerKind: DiffHighlightKind.Removed
		);
	}

	/// <summary>
	/// Creates a map from runs that a caller computed, such as those of an <see cref="InlineDiffDocument"/>.
	/// </summary>
	/// <param name="lineSpans">The line runs in document order.</param>
	/// <param name="inlineSpans">The inline runs in document order.</param>
	/// <exception cref="ArgumentNullException">A list is <see langword="null"/>.</exception>
	public static DiffHighlightMap Create(IReadOnlyList<DiffLineSpan> lineSpans, IReadOnlyList<DiffInlineSpan> inlineSpans)
	{
		ArgumentNullException.ThrowIfNull(lineSpans);
		ArgumentNullException.ThrowIfNull(inlineSpans);

		return new DiffHighlightMap([.. lineSpans], [.. inlineSpans]);
	}

	private static DiffHighlightMap Create(
		DiffResult result,
		Func<DiffHunk, LineSpan> getLines,
		Func<InlineChange, CharacterSpan> getCharacters,
		DiffHighlightKind kind,
		DiffHighlightKind markerKind
	)
	{
		var lineSpans = new List<DiffLineSpan>(result.Hunks.Count);
		var inlineSpans = new List<DiffInlineSpan>();

		foreach (DiffHunk hunk in result.Hunks)
		{
			LineSpan span = getLines(hunk);
			lineSpans.Add(new DiffLineSpan(span, span.IsEmpty ? markerKind : kind));

			foreach (InlineChange change in hunk.InlineChanges)
			{
				CharacterSpan run = getCharacters(change);

				if (!run.IsEmpty)
					inlineSpans.Add(new DiffInlineSpan(new TextRange(run.Start, run.Length), kind));
			}
		}

		return new DiffHighlightMap(lineSpans, inlineSpans);
	}
}
