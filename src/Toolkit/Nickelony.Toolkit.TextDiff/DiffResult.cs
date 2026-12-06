using System.Text;

namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// The difference between two texts: the hunks, the moved blocks and the tools to stage, revert and navigate them.
/// </summary>
/// <remarks>
/// <para>
/// The result holds the lines of both texts, so an offset it reports is an offset into the concatenation of the lines
/// that were compared. For the string overload of <see cref="LineDiffer"/> that is the text itself.
/// </para>
/// <para>
/// A hunk edit is valid for the texts that were compared. After an edit applies, compare the new texts,
/// because the offsets and line numbers of every later hunk have moved.
/// </para>
/// </remarks>
public sealed class DiffResult
{
	private readonly string[] _originalLines;
	private readonly int[] _originalLineStarts;
	private readonly string[] _modifiedLines;
	private readonly int[] _modifiedLineStarts;

	internal DiffResult(
		string[] originalLines,
		int[] originalLineStarts,
		string[] modifiedLines,
		int[] modifiedLineStarts,
		IReadOnlyList<DiffHunk> hunks,
		IReadOnlyList<MovedBlock> movedBlocks,
		bool hitTimeout
	)
	{
		_originalLines = originalLines;
		_originalLineStarts = originalLineStarts;
		_modifiedLines = modifiedLines;
		_modifiedLineStarts = modifiedLineStarts;

		Hunks = hunks;
		MovedBlocks = movedBlocks;
		HitTimeout = hitTimeout;
	}

	/// <summary>The runs of changed lines, in text order.</summary>
	public IReadOnlyList<DiffHunk> Hunks { get; }

	/// <summary>
	/// The blocks of lines that moved, in modified-text order; empty unless the options asked for them.
	/// </summary>
	public IReadOnlyList<MovedBlock> MovedBlocks { get; }

	/// <summary>Whether a search stopped at the time budget.</summary>
	/// <remarks>
	/// The hunks are still correct, but a hunk may cover lines or words that did not change.
	/// </remarks>
	public bool HitTimeout { get; }

	/// <summary>Whether the texts differ by at least one hunk.</summary>
	/// <remarks>
	/// A comparison mode that ignores whitespace may report no hunk for two different texts.
	/// </remarks>
	public bool HasChanges => Hunks.Count > 0;

	/// <summary>
	/// The lines of the original text as they were compared, with the terminators the caller left on them.
	/// </summary>
	public IReadOnlyList<string> OriginalLines => _originalLines;

	/// <summary>
	/// The lines of the modified text as they were compared, with the terminators the caller left on them.
	/// </summary>
	public IReadOnlyList<string> ModifiedLines => _modifiedLines;

	/// <summary>Returns the offsets of the lines of the original text.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="lines"/> reaches past the original text.
	/// </exception>
	public CharacterSpan GetOriginalSpan(LineSpan lines) => GetSpan(_originalLineStarts, lines, nameof(lines));

	/// <summary>Returns the offsets of the lines of the modified text.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="lines"/> reaches past the modified text.
	/// </exception>
	public CharacterSpan GetModifiedSpan(LineSpan lines) => GetSpan(_modifiedLineStarts, lines, nameof(lines));

	/// <summary>
	/// Returns the edit of the modified text that gives the lines of <paramref name="hunk"/> their original text back.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="hunk"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The lines of <paramref name="hunk"/> do not belong to these texts.
	/// </exception>
	public DiffEdit GetRevertEdit(DiffHunk hunk)
	{
		ArgumentNullException.ThrowIfNull(hunk);

		CharacterSpan target = GetSpan(_modifiedLineStarts, hunk.Modified, nameof(hunk));
		_ = GetSpan(_originalLineStarts, hunk.Original, nameof(hunk));

		return new DiffEdit(target.Start, target.Length, Join(_originalLines, hunk.Original));
	}

	/// <summary>
	/// Returns the edit of the original text that accepts the lines of <paramref name="hunk"/>, so the two texts agree
	/// on the hunk.
	/// </summary>
	/// <exception cref="ArgumentNullException"><paramref name="hunk"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The lines of <paramref name="hunk"/> do not belong to these texts.
	/// </exception>
	public DiffEdit GetStageEdit(DiffHunk hunk)
	{
		ArgumentNullException.ThrowIfNull(hunk);

		CharacterSpan target = GetSpan(_originalLineStarts, hunk.Original, nameof(hunk));
		_ = GetSpan(_modifiedLineStarts, hunk.Modified, nameof(hunk));

		return new DiffEdit(target.Start, target.Length, Join(_modifiedLines, hunk.Modified));
	}

	/// <summary>
	/// Returns the index of the first hunk that starts after <paramref name="modifiedLineIndex"/>, or -1 when none
	/// does.
	/// </summary>
	/// <param name="modifiedLineIndex">The zero-based line of the modified text.</param>
	public int FindNextHunkIndex(int modifiedLineIndex)
	{
		for (int index = 0; index < Hunks.Count; index++)
		{
			if (Hunks[index].Modified.Start > modifiedLineIndex)
				return index;
		}

		return -1;
	}

	/// <summary>
	/// Returns the index of the last hunk that starts before <paramref name="modifiedLineIndex"/>, or -1 when none
	/// does.
	/// </summary>
	/// <param name="modifiedLineIndex">The zero-based line of the modified text.</param>
	public int FindPreviousHunkIndex(int modifiedLineIndex)
	{
		for (int index = Hunks.Count - 1; index >= 0; index--)
		{
			if (Hunks[index].Modified.Start < modifiedLineIndex)
				return index;
		}

		return -1;
	}

	/// <summary>
	/// Returns the index of the hunk that covers <paramref name="modifiedLineIndex"/>, or -1 when the line is
	/// unchanged.
	/// </summary>
	/// <param name="modifiedLineIndex">The zero-based line of the modified text.</param>
	/// <remarks>
	/// A deletion covers the modified line it precedes, because it has no line of its own.
	/// </remarks>
	public int FindHunkIndexAtModifiedLine(int modifiedLineIndex)
	{
		for (int index = 0; index < Hunks.Count; index++)
		{
			LineSpan lines = Hunks[index].Modified;

			if (modifiedLineIndex < lines.Start)
				return -1;

			if (modifiedLineIndex < lines.End || (lines.IsEmpty && modifiedLineIndex == lines.Start))
				return index;
		}

		return -1;
	}

	/// <summary>
	/// Returns the line of the modified text that faces <paramref name="originalLineIndex"/>, for scrolling two
	/// views together.
	/// </summary>
	/// <param name="originalLineIndex">The zero-based line of the original text.</param>
	/// <remarks>
	/// A line inside a hunk maps to the same offset into the replacing lines, held at their last line.
	/// </remarks>
	public int MapOriginalLineToModified(int originalLineIndex) => MapLine(originalLineIndex, static hunk => hunk.Original, static hunk => hunk.Modified);

	/// <summary>
	/// Returns the line of the original text that faces <paramref name="modifiedLineIndex"/>, for scrolling two
	/// views together.
	/// </summary>
	/// <param name="modifiedLineIndex">The zero-based line of the modified text.</param>
	/// <remarks>
	/// A line inside a hunk maps to the same offset into the replaced lines, held at their last line.
	/// </remarks>
	public int MapModifiedLineToOriginal(int modifiedLineIndex) => MapLine(modifiedLineIndex, static hunk => hunk.Modified, static hunk => hunk.Original);

	private int MapLine(int lineIndex, Func<DiffHunk, LineSpan> from, Func<DiffHunk, LineSpan> to)
	{
		int delta = 0;

		foreach (DiffHunk hunk in Hunks)
		{
			LineSpan source = from(hunk);
			LineSpan target = to(hunk);

			if (lineIndex < source.Start)
				break;

			if (lineIndex < source.End)
				return target.Start + Math.Min(lineIndex - source.Start, Math.Max(target.Count - 1, 0));

			delta = target.End - source.End;
		}

		return Math.Max(lineIndex + delta, 0);
	}

	private static CharacterSpan GetSpan(int[] starts, LineSpan span, string parameterName)
	{
		if (span.Start < 0 || span.Count < 0 || span.End >= starts.Length)
			throw new ArgumentOutOfRangeException(parameterName, span, "The lines lie inside the compared text.");

		return new CharacterSpan(starts[span.Start], starts[span.End] - starts[span.Start]);
	}

	private static string Join(string[] lines, LineSpan span)
	{
		var builder = new StringBuilder();

		for (int index = span.Start; index < span.End; index++)
			builder.Append(lines[index]);

		return builder.ToString();
	}
}
