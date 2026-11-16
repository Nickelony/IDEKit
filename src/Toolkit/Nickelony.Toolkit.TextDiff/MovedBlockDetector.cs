namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// Finds the blocks of lines that a diff removes in one hunk and adds in another, so a view can show a move
/// and not a deletion and an insertion.
/// </summary>
/// <remarks>
/// A block is a run of at least <see cref="MinLineCount"/>
/// equal lines whose text holds at least <see cref="MinCharacterCount"/> characters that are no whitespace, so a run
/// of closing braces is no move. The search looks up each added line among the removed lines of its key, skips a key
/// that more than <see cref="MaxCandidateCount"/> removed lines share, and takes the longest blocks first.
/// </remarks>
internal static class MovedBlockDetector
{
	private const int MinLineCount = 3;
	private const int MinCharacterCount = 15;
	private const int MaxCandidateCount = 16;

	private readonly record struct Candidate(int Length, int Original, int Modified);

	internal static List<MovedBlock> Find(
		int[] originalKeys,
		string[] originalLines,
		int[] modifiedKeys,
		string[] modifiedLines,
		IReadOnlyList<DiffHunk> hunks
	)
	{
		int[] originalRunStart = new int[originalKeys.Length];
		int[] originalRunEnd = new int[originalKeys.Length];
		int[] modifiedRunStart = new int[modifiedKeys.Length];
		int[] modifiedRunEnd = new int[modifiedKeys.Length];

		var removedByKey = new Dictionary<int, List<int>>();

		foreach (DiffHunk hunk in hunks)
		{
			for (int index = hunk.Original.Start; index < hunk.Original.End; index++)
			{
				originalRunStart[index] = hunk.Original.Start;
				originalRunEnd[index] = hunk.Original.End;

				if (!removedByKey.TryGetValue(originalKeys[index], out List<int>? positions))
					removedByKey.Add(originalKeys[index], positions = []);

				positions.Add(index);
			}

			for (int index = hunk.Modified.Start; index < hunk.Modified.End; index++)
			{
				modifiedRunStart[index] = hunk.Modified.Start;
				modifiedRunEnd[index] = hunk.Modified.End;
			}
		}

		var candidates = new List<Candidate>();

		foreach (DiffHunk hunk in hunks)
		{
			for (int modified = hunk.Modified.Start; modified < hunk.Modified.End; modified++)
			{
				if (!removedByKey.TryGetValue(modifiedKeys[modified], out List<int>? positions) || positions.Count > MaxCandidateCount)
					continue;

				foreach (int original in positions)
				{
					// Only a block that cannot grow to the left is a candidate, so a block is found once and not at each of its lines.
					bool growsLeft =
						original > originalRunStart[original]
						&& modified > modifiedRunStart[modified]
						&& originalKeys[original - 1] == modifiedKeys[modified - 1];

					if (growsLeft)
						continue;

					int length = 0;

					while (
						original + length < originalRunEnd[original]
						&& modified + length < modifiedRunEnd[modified]
						&& originalKeys[original + length] == modifiedKeys[modified + length]
					)
					{
						length++;
					}

					if (length >= MinLineCount && CountSignificantCharacters(originalLines, original, length) >= MinCharacterCount)
						candidates.Add(new Candidate(length, original, modified));
				}
			}
		}

		candidates.Sort(
			static (left, right) => left.Length != right.Length ? right.Length.CompareTo(left.Length) : left.Original.CompareTo(right.Original)
		);

		var blocks = new List<MovedBlock>();

		bool[] originalTaken = new bool[originalKeys.Length];
		bool[] modifiedTaken = new bool[modifiedKeys.Length];

		foreach (Candidate candidate in candidates)
		{
			if (IsTaken(originalTaken, candidate.Original, candidate.Length) || IsTaken(modifiedTaken, candidate.Modified, candidate.Length))
				continue;

			Array.Fill(array: originalTaken, value: true, startIndex: candidate.Original, count: candidate.Length);
			Array.Fill(array: modifiedTaken, value: true, startIndex: candidate.Modified, count: candidate.Length);

			blocks.Add(new MovedBlock(new LineSpan(candidate.Original, candidate.Length), new LineSpan(candidate.Modified, candidate.Length)));
		}

		blocks.Sort(static (left, right) => left.Modified.Start.CompareTo(right.Modified.Start));

		return blocks;
	}

	private static bool IsTaken(bool[] taken, int start, int length)
	{
		for (int index = start; index < start + length; index++)
		{
			if (taken[index])
				return true;
		}

		return false;
	}

	private static int CountSignificantCharacters(string[] lines, int start, int length)
	{
		int count = 0;

		for (int index = start; index < start + length; index++)
		{
			foreach (char character in lines[index])
			{
				if (!char.IsWhiteSpace(character))
					count++;
			}
		}

		return count;
	}
}
