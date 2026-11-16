namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// Compares two texts line by line and reports the changed lines as hunks, with the changed words inside each hunk.
/// </summary>
/// <remarks>
/// <para>
/// The search is the linear-space refinement of the Myers diff algorithm
/// over interned lines, so memory stays proportional to the changed middle of the texts, and equal lines at the start
/// and end cost one comparison each. The search stops at <see cref="DiffOptions.MaxComputationTime"/>, keeps the lines
/// it matched and reports the rest as changed, so a pathological comparison returns a correct but coarser diff
/// and <see cref="DiffResult.HitTimeout"/> says so.
/// </para>
/// <para>
/// The hunks follow one longest common subsequence of the lines, but many exist, and the one the search selects
/// can place a hunk at either end of a run of repeated lines. A deletion-only hunk covers no modified line.
/// </para>
/// </remarks>
public static class LineDiffer
{
	/// <summary>
	/// Compares two texts with <see cref="DiffOptions.Default"/>, splitting each at LF, CRLF and lone CR and keeping
	/// the terminators.
	/// </summary>
	/// <param name="original">The text the changes are measured from.</param>
	/// <param name="modified">The text that holds the changes.</param>
	/// <returns>The difference. Empty text is one empty line, as an editor counts it.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="original"/> or <paramref name="modified"/> is <see langword="null"/>.
	/// </exception>
	public static DiffResult Compare(string original, string modified) => Compare(original, modified, DiffOptions.Default);

	/// <summary>
	/// Compares two texts, splitting each at LF, CRLF and lone CR and keeping the terminators on the lines.
	/// </summary>
	/// <param name="original">The text the changes are measured from.</param>
	/// <param name="modified">The text that holds the changes.</param>
	/// <param name="options">The options.</param>
	/// <returns>The difference. Empty text is one empty line, as an editor counts it.</returns>
	/// <exception cref="ArgumentNullException">A parameter is <see langword="null"/>.</exception>
	public static DiffResult Compare(string original, string modified, DiffOptions options)
	{
		ArgumentNullException.ThrowIfNull(original);
		ArgumentNullException.ThrowIfNull(modified);

		return Compare(LineSplitter.Split(original), LineSplitter.Split(modified), options);
	}

	/// <summary>Compares two line lists with <see cref="DiffOptions.Default"/>.</summary>
	/// <param name="originalLines">The lines the changes are measured from.</param>
	/// <param name="modifiedLines">The lines that hold the changes.</param>
	/// <returns>The difference.</returns>
	/// <exception cref="ArgumentNullException">A list, or a line in a list, is <see langword="null"/>.</exception>
	public static DiffResult Compare(IReadOnlyList<string> originalLines, IReadOnlyList<string> modifiedLines) =>
		Compare(originalLines, modifiedLines, DiffOptions.Default);

	/// <summary>Compares two line lists.</summary>
	/// <param name="originalLines">The lines the changes are measured from.</param>
	/// <param name="modifiedLines">The lines that hold the changes.</param>
	/// <param name="options">The options.</param>
	/// <returns>The difference.</returns>
	/// <exception cref="ArgumentNullException">
	/// A parameter, a list or a line in a list is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// Lines are compared as the options say, and a line terminator takes part only when the caller's splitter leaves
	/// it on the line. A host that wants a revert or a stage to reproduce its text keeps the terminators on the lines.
	/// </remarks>
	public static DiffResult Compare(IReadOnlyList<string> originalLines, IReadOnlyList<string> modifiedLines, DiffOptions options)
	{
		ArgumentNullException.ThrowIfNull(originalLines);
		ArgumentNullException.ThrowIfNull(modifiedLines);
		ArgumentNullException.ThrowIfNull(options);

		string[] original = CopyLines(originalLines, nameof(originalLines));
		string[] modified = CopyLines(modifiedLines, nameof(modifiedLines));

		var interner = new LineKeyTable(options.Comparison);

		int[] originalKeys = interner.Intern(original);
		int[] modifiedKeys = interner.Intern(modified);

		long deadline = SequenceMatcher.GetDeadline(options.MaxComputationTime);
		var matches = new List<(int First, int Second)>();

		bool hitTimeout = !SequenceMatcher.TryMatch(first: originalKeys, second: modifiedKeys, deadline, matches);

		int[] originalStarts = ComputeLineStarts(original);
		int[] modifiedStarts = ComputeLineStarts(modified);

		var texts = new SidePair(original, originalStarts, modified, modifiedStarts);
		List<DiffHunk> hunks = BuildHunks(matches, texts, options, deadline, ref hitTimeout);

		IReadOnlyList<MovedBlock> movedBlocks = options.DetectMovedBlocks
			? MovedBlockDetector.Find(originalKeys, originalLines: original, modifiedKeys, modifiedLines: modified, hunks)
			: [];

		return new DiffResult(
			originalLines: original,
			originalLineStarts: originalStarts,
			modifiedLines: modified,
			modifiedLineStarts: modifiedStarts,
			hunks,
			movedBlocks,
			hitTimeout
		);
	}

	// The lines of both sides with the offset of each line and one more entry for the end of the text, so a run of lines ends where the
	// line after it starts.
	private readonly record struct SidePair(string[] Original, int[] OriginalStarts, string[] Modified, int[] ModifiedStarts);

	private static int[] ComputeLineStarts(string[] lines)
	{
		int[] starts = new int[lines.Length + 1];

		for (int index = 0; index < lines.Length; index++)
			starts[index + 1] = starts[index] + lines[index].Length;

		return starts;
	}

	private static string[] CopyLines(IReadOnlyList<string> lines, string parameterName)
	{
		string[] copy = new string[lines.Count];

		for (int index = 0; index < copy.Length; index++)
			copy[index] = lines[index] ?? throw new ArgumentNullException(parameterName, "A line is not null.");

		return copy;
	}

	// The hunks are the runs between two matched pairs.
	private static List<DiffHunk> BuildHunks(
		List<(int First, int Second)> matches,
		SidePair texts,
		DiffOptions options,
		long deadline,
		ref bool hitTimeout
	)
	{
		var hunks = new List<DiffHunk>();

		int originalIndex = 0;
		int modifiedIndex = 0;

		foreach ((int matchedOriginal, int matchedModified) in matches)
		{
			if (matchedOriginal > originalIndex || matchedModified > modifiedIndex)
			{
				hunks.Add(
					CreateHunk(
						original: new LineSpan(originalIndex, matchedOriginal - originalIndex),
						modified: new LineSpan(modifiedIndex, matchedModified - modifiedIndex),
						texts,
						options,
						deadline,
						ref hitTimeout
					)
				);
			}

			originalIndex = matchedOriginal + 1;
			modifiedIndex = matchedModified + 1;
		}

		if (originalIndex < texts.Original.Length || modifiedIndex < texts.Modified.Length)
		{
			hunks.Add(
				CreateHunk(
					original: new LineSpan(originalIndex, texts.Original.Length - originalIndex),
					modified: new LineSpan(modifiedIndex, texts.Modified.Length - modifiedIndex),
					texts,
					options,
					deadline,
					ref hitTimeout
				)
			);
		}

		return hunks;
	}

	// The changed runs are found in the text of the hunk alone and then moved to offsets of the whole text, which is where the lines before the
	// hunk put them.
	private static DiffHunk CreateHunk(LineSpan original, LineSpan modified, SidePair texts, DiffOptions options, long deadline, ref bool hitTimeout)
	{
		if (!options.ComputeInlineChanges || original.IsEmpty || modified.IsEmpty)
			return new DiffHunk(original, modified, []);

		int originalOffset = texts.OriginalStarts[original.Start];
		int modifiedOffset = texts.ModifiedStarts[modified.Start];

		List<InlineChange> changes = InlineChangeScanner.Find(
			original: string.Concat(new ArraySegment<string>(texts.Original, original.Start, original.Count)),
			modified: string.Concat(new ArraySegment<string>(texts.Modified, modified.Start, modified.Count)),
			mode: options.InlineMode,
			comparison: options.Comparison,
			deadline,
			out bool completed
		);

		hitTimeout |= !completed;

		for (int index = 0; index < changes.Count; index++)
		{
			InlineChange change = changes[index];

			changes[index] = new InlineChange(
				new CharacterSpan(change.Original.Start + originalOffset, change.Original.Length),
				new CharacterSpan(change.Modified.Start + modifiedOffset, change.Modified.Length)
			);
		}

		return new DiffHunk(original, modified, changes);
	}
}
