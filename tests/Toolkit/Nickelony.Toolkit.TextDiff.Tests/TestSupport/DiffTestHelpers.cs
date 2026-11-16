namespace Nickelony.Toolkit.TextDiff.Tests;

/// <summary>
/// Helpers that the diff tests share: line lists, the reference subsequence length and the replay of a diff
/// on its texts.
/// </summary>
internal static class DiffTestHelpers
{
	/// <summary>
	/// Returns the one-based modified line numbers that the hunks of <paramref name="result"/> cover.
	/// </summary>
	internal static int[] ChangedModifiedLines(DiffResult result) =>
		[.. result.Hunks.SelectMany(hunk => Enumerable.Range(hunk.Modified.Start + 1, hunk.Modified.Count))];

	/// <summary>Counts the longest common subsequence of two line lists with a textbook dynamic program.</summary>
	internal static int CountLongestCommonSubsequence(IReadOnlyList<string> original, IReadOnlyList<string> modified)
	{
		int[,] lengths = new int[original.Count + 1, modified.Count + 1];

		for (int first = 1; first <= original.Count; first++)
		{
			for (int second = 1; second <= modified.Count; second++)
			{
				lengths[first, second] = string.Equals(original[first - 1], modified[second - 1], StringComparison.Ordinal)
					? lengths[first - 1, second - 1] + 1
					: Math.Max(lengths[first - 1, second], lengths[first, second - 1]);
			}
		}

		return lengths[original.Count, modified.Count];
	}

	/// <summary>
	/// Reverts every hunk of <paramref name="result"/> on <paramref name="modified"/>, from the last hunk to the first.
	/// </summary>
	internal static string RevertAll(DiffResult result, string modified)
	{
		string text = modified;

		foreach (DiffHunk hunk in result.Hunks.Reverse())
			text = result.GetRevertEdit(hunk).ApplyTo(text);

		return text;
	}

	/// <summary>
	/// Stages every hunk of <paramref name="result"/> on <paramref name="original"/>, from the last hunk to the first.
	/// </summary>
	internal static string StageAll(DiffResult result, string original)
	{
		string text = original;

		foreach (DiffHunk hunk in result.Hunks.Reverse())
			text = result.GetStageEdit(hunk).ApplyTo(text);

		return text;
	}

	/// <summary>
	/// Spells the line terminators of <paramref name="text"/> as escapes, so a failure message shows them.
	/// </summary>
	internal static string Escape(string text) => text.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

	/// <summary>Returns <paramref name="count"/> distinct generated lines.</summary>
	internal static string[] Lines(int count, string prefix = "line") => [.. Enumerable.Range(0, count).Select(index => $"{prefix} {index}\n")];
}
