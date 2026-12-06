namespace Nickelony.Toolkit.TextDiff.Tests;

[TestClass]
public sealed class ThreeWayMergerTests
{
	[TestMethod]
	[DataRow("a\nb\nc\n", "A\nb\nC\n", "a\nB\nc\n", "A\nB\nC\n", DisplayName = "Typing at the top and the bottom around a change in the middle")]
	[DataRow("x\na\nb\nc\ny\n", "x\nA\nb\nC\ny\n", "X\na\nb\nc\ny\n", "X\nA\nb\nC\ny\n", DisplayName = "A change outside the typed span")]
	[DataRow("1\n2\n3\n", "X\n2\nV\n", "X\n2\n3\n", "X\n2\nV\n", DisplayName = "An identical change counts once")]
	[DataRow("one\ntwo\n", "one\nNEW\ntwo\n", "ONE\ntwo\n", "ONE\nNEW\ntwo\n", DisplayName = "An insertion after the changed line")]
	[DataRow("a\nb\nc\nd\n", "a\nd\n", "a\nb\nc\nD\n", "a\nD\n", DisplayName = "A deletion next to the changed line")]
	[DataRow("a\r\nb\r\nc\r\n", "a\r\nb\r\nC\r\n", "A\r\nb\r\nc\r\n", "A\r\nb\r\nC\r\n", DisplayName = "CRLF lines")]
	[DataRow("a\r\nb\r\nc\r\n", "a\nb\r\nc\r\n", "a\r\nb\r\nC\r\n", "a\nb\r\nC\r\n", DisplayName = "A changed line terminator is a changed line")]
	[DataRow(
		"L\nL\nz\n",
		"L\nL\nL\nz\n",
		"M\nL\nz\n",
		"M\nL\nL\nz\n",
		DisplayName = "A duplicated line keeps the other change on the line it changed"
	)]
	[DataRow("", "x", "", "x", DisplayName = "A change on one side only")]
	public void Merge_ChangesThatShareNoLine_MergeWithoutAConflict(string baseText, string currentText, string incomingText, string expected)
	{
		MergeResult result = ThreeWayMerger.Merge(baseText, currentText, incomingText);

		Assert.IsFalse(result.HasConflicts);
		Assert.IsTrue(result.IsResolved);
		Assert.AreEqual(expected, result.GetText());
	}

	[TestMethod]
	[DataRow("one\ntwo\n", "one!\ntwo\n", "ONE\ntwo\n", DisplayName = "Both change one line")]
	[DataRow("a\nb\nc\n", "a\n", "a\nB\nc\n", DisplayName = "A deletion over the changed line")]
	[DataRow("base\n", "base\nA\n", "base\nB\n", DisplayName = "Two insertions at one point")]
	[DataRow("abab", "ababab", "XYab", DisplayName = "Repeated text on one line")]
	[DataRow("", "x", "y", DisplayName = "Two insertions into an empty text")]
	public void Merge_ChangesThatDifferOnALine_ReportAConflict(string baseText, string currentText, string incomingText)
	{
		MergeResult result = ThreeWayMerger.Merge(baseText, currentText, incomingText);

		Assert.IsTrue(result.HasConflicts);
		Assert.IsFalse(result.IsResolved);
	}

	[TestMethod]
	[DataRow(true, "V1\n2\nV3\n4\nS5\n")]
	[DataRow(false, "V1\n2\nS3\n4\nS5\n")]
	public void DecideAll_TakesOneSideOfTheConflictingRegion_AndKeepsTheOtherHunksOfBothSides(bool takesCurrent, string expected)
	{
		MergeResult result = ThreeWayMerger.Merge("1\n2\n3\n4\n5\n", "V1\n2\nV3\n4\n5\n", "1\n2\nS3\n4\nS5\n");

		string resolved = result.DecideAll(takesCurrent ? MergeDecision.Current : MergeDecision.Incoming).GetText();

		Assert.AreEqual(expected, resolved);
	}

	[TestMethod]
	public void Merge_ReportsTheKindOfEverySegment()
	{
		MergeResult result = ThreeWayMerger.Merge("a\nb\nc\nd\ne\nf\ng\n", "a\nB\nc\nd\ne\nF\ng\n", "a\nb\nc\nD\ne\nF\ng\n");

		Assert.AreSequenceEqual(
			[
				MergeSegmentKind.Unchanged,
				MergeSegmentKind.ChangedByCurrent,
				MergeSegmentKind.Unchanged,
				MergeSegmentKind.ChangedByIncoming,
				MergeSegmentKind.Unchanged,
				MergeSegmentKind.ChangedByBoth,
				MergeSegmentKind.Unchanged,
			],

			[.. result.Segments.Select(segment => segment.Kind)]
		);

		Assert.AreSequenceEqual([0, 1, 2, 3, 4, 5, 6], [.. result.Segments.Select(segment => segment.Index)]);
		Assert.AreEqual("a\nB\nc\nD\ne\nF\ng\n", result.GetText());
	}

	[TestMethod]
	public void Merge_AConflict_CarriesTheLinesOfEveryParty()
	{
		MergeResult result = ThreeWayMerger.Merge("a\nb\nc\n", "a\nours\nc\n", "a\ntheirs\nc\n");

		MergeSegment conflict = Assert.ContainsSingle(result.Conflicts);

		Assert.IsTrue(conflict.IsConflict);
		Assert.AreSequenceEqual(["b\n"], conflict.BaseLines);
		Assert.AreSequenceEqual(["ours\n"], conflict.CurrentLines);
		Assert.AreSequenceEqual(["theirs\n"], conflict.IncomingLines);
	}

	[TestMethod]
	public void GetText_AnUndecidedConflict_WritesConflictMarkersWithTheTerminatorOfTheText()
	{
		MergeResult result = ThreeWayMerger.Merge("a\r\nb\r\nc\r\n", "a\r\nours\r\nc\r\n", "a\r\ntheirs\r\nc\r\n");
		Assert.AreEqual("a\r\n<<<<<<< ours\r\nours\r\n=======\r\ntheirs\r\n>>>>>>> theirs\r\nc\r\n", result.GetText());
	}

	[TestMethod]
	public void GetText_AnUndecidedConflictAtTheEndOfTheText_StillPutsEachMarkerOnItsOwnLine()
	{
		MergeResult result = ThreeWayMerger.Merge("a\nb", "a\nours", "a\ntheirs");
		Assert.AreEqual("a\n<<<<<<< ours\nours\n=======\ntheirs\n>>>>>>> theirs\n", result.GetText());
	}

	[TestMethod]
	public void GetText_ASideThatEndsWithTheEmptyLineAfterAFinalTerminator_AddsNoBlankLine()
	{
		MergeResult incomingLast = ThreeWayMerger.Merge("a\nb", "a\nB", "a\nb\n");
		MergeResult currentLast = ThreeWayMerger.Merge("a\nb", "a\nb\n", "a\nB");

		Assert.AreEqual("a\n<<<<<<< ours\nB\n=======\nb\n>>>>>>> theirs\n", incomingLast.GetText());
		Assert.AreEqual("a\n<<<<<<< ours\nb\n=======\nB\n>>>>>>> theirs\n", currentLast.GetText());
		Assert.AreEqual("a\nB\nb\n", incomingLast.DecideAll(MergeDecision.Both).GetText());
	}

	[TestMethod]
	public void Decide_OneConflictAtATime_LeavesTheOthersUndecided()
	{
		MergeResult merged = ThreeWayMerger.Merge("a\nb\nc\nd\ne\n", "a\nX\nc\nY\ne\n", "a\nP\nc\nQ\ne\n");

		Assert.HasCount(2, merged.Conflicts);

		MergeResult first = merged.Decide(merged.Conflicts[0].Index, MergeDecision.Incoming);

		Assert.IsFalse(first.IsResolved);
		Assert.AreEqual(2, merged.UnresolvedCount);
		Assert.AreEqual(1, first.UnresolvedCount);
		Assert.HasCount(1, first.Decisions);
		Assert.IsEmpty(merged.Decisions);
		Assert.StartsWith("a\nP\nc\n<<<<<<< ours\nY\n", first.GetText());

		MergeResult second = first.Decide(merged.Conflicts[1].Index, MergeDecision.Current);

		Assert.IsTrue(second.IsResolved);
		Assert.AreEqual(0, second.UnresolvedCount);
		Assert.AreEqual("a\nP\nc\nY\ne\n", second.GetText());
	}

	[TestMethod]
	public void Decide_BothAndEdited_TakeTheirLinesInOrderOrTheLinesOfTheUser()
	{
		MergeResult merged = ThreeWayMerger.Merge("a\nb\nc\n", "a\nours\nc\n", "a\ntheirs\nc\n");
		int index = merged.Conflicts[0].Index;

		Assert.AreEqual("a\nours\ntheirs\nc\n", merged.Decide(index, MergeDecision.Both).GetText());
		Assert.AreEqual("a\nboth\nways\nc\n", merged.Decide(index, MergeDecision.Edit(["both\n", "ways\n"])).GetText());
		Assert.AreEqual("a\nc\n", merged.Decide(index, MergeDecision.Edit([])).GetText());
	}

	[TestMethod]
	public void Decide_BothOverALastLineWithoutATerminator_KeepsTheLinesApart()
	{
		MergeResult merged = ThreeWayMerger.Merge("a\nb", "a\nours", "a\ntheirs");
		Assert.AreEqual("a\nours\ntheirs", merged.DecideAll(MergeDecision.Both).GetText());
	}

	[TestMethod]
	public void MergeDecision_NamesTheKindOfItsLines()
	{
		Assert.AreEqual(MergeDecisionKind.Current, MergeDecision.Current.Kind);
		Assert.AreEqual(MergeDecisionKind.Incoming, MergeDecision.Incoming.Kind);
		Assert.AreEqual(MergeDecisionKind.Both, MergeDecision.Both.Kind);
		Assert.AreEqual(MergeDecisionKind.Edited, MergeDecision.Edit(["x\n"]).Kind);
		Assert.Throws<ArgumentNullException>(() => MergeDecision.Edit(null!));
	}

	[TestMethod]
	public void Decide_ASegmentThatIsNoConflict_Throws()
	{
		MergeResult merged = ThreeWayMerger.Merge("a\nb\nc\n", "a\nours\nc\n", "a\ntheirs\nc\n");

		Assert.Throws<ArgumentOutOfRangeException>(() => merged.Decide(0, MergeDecision.Current));
		Assert.Throws<ArgumentOutOfRangeException>(() => merged.Decide(99, MergeDecision.Current));
		Assert.Throws<ArgumentNullException>(() => merged.Decide(1, null!));
	}

	[TestMethod]
	public void Undecide_AfterADecision_ReopensTheConflict_AndLeavesTheOthersDecided()
	{
		MergeResult merged = ThreeWayMerger.Merge("a\nb\nc\nd\ne\n", "a\nX\nc\nY\ne\n", "a\nP\nc\nQ\ne\n");
		MergeResult decided = merged.DecideAll(MergeDecision.Current);

		MergeResult reopened = decided.Undecide(merged.Conflicts[0].Index);

		Assert.IsFalse(reopened.IsResolved);
		Assert.HasCount(1, reopened.Decisions);
		Assert.IsTrue(decided.IsResolved);
		Assert.StartsWith("a\n<<<<<<< ours\nX\n=======\nP\n>>>>>>> theirs\nc\nY\n", reopened.GetText());

		Assert.AreSame(merged, merged.Undecide(merged.Conflicts[0].Index));
		Assert.Throws<ArgumentOutOfRangeException>(() => merged.Undecide(0));
	}

	[TestMethod]
	public void GetSegmentLines_RendersOneSegmentTheWayGetLinesDoes()
	{
		MergeResult merged = ThreeWayMerger.Merge("a\nb\nc\n", "a\nours\nc\n", "a\ntheirs\nc\n");

		Assert.AreSequenceEqual(["a\n"], [.. merged.GetSegmentLines(0)]);
		Assert.AreSequenceEqual(["<<<<<<< ours\n", "ours\n", "=======\n", "theirs\n", ">>>>>>> theirs\n"], [.. merged.GetSegmentLines(1)]);

		MergeResult decided = merged.Decide(1, MergeDecision.Incoming);

		Assert.AreSequenceEqual(["theirs\n"], [.. decided.GetSegmentLines(1)]);
		Assert.AreEqual(string.Concat(Enumerable.Range(0, decided.Segments.Count).SelectMany(decided.GetSegmentLines)), decided.GetText());

		Assert.Throws<ArgumentOutOfRangeException>(() => merged.GetSegmentLines(-1));
		Assert.Throws<ArgumentOutOfRangeException>(() => merged.GetSegmentLines(merged.Segments.Count));
	}

	[TestMethod]
	public void Merge_IdenticalSides_ReturnTheSameText()
	{
		MergeResult result = ThreeWayMerger.Merge("a\nb\n", "a\nb\n", "a\nb\n");

		Assert.IsFalse(result.HasConflicts);
		Assert.AreEqual("a\nb\n", result.GetText());
	}

	[TestMethod]
	public void MergeOptions_AreFiveSecondsByDefault_AndRefuseABudgetThatIsNotPositive()
	{
		Assert.AreEqual(TimeSpan.FromSeconds(5), MergeOptions.Default.MaxComputationTime);
		Assert.AreEqual(TimeSpan.FromSeconds(5), new MergeOptions().MaxComputationTime);
		Assert.AreEqual(TimeSpan.FromMilliseconds(200), new MergeOptions { MaxComputationTime = TimeSpan.FromMilliseconds(200) }.MaxComputationTime);

		Assert.Throws<ArgumentOutOfRangeException>(() => new MergeOptions { MaxComputationTime = TimeSpan.Zero });
		Assert.Throws<ArgumentOutOfRangeException>(() => new MergeOptions { MaxComputationTime = TimeSpan.FromSeconds(-1) });
		Assert.Throws<ArgumentOutOfRangeException>(() => new MergeOptions { MaxComputationTime = TimeSpan.FromMilliseconds(-2) });
		Assert.AreEqual(Timeout.InfiniteTimeSpan, new MergeOptions { MaxComputationTime = Timeout.InfiniteTimeSpan }.MaxComputationTime);
	}

	[TestMethod]
	public void Merge_WithOptions_ASideThatRunsOutOfTheBudget_ReportsHitTimeoutAndStillMerges()
	{
		string[] prefix = DiffTestHelpers.Lines(100, "prefix");
		string[] suffix = DiffTestHelpers.Lines(100, "suffix");

		string[] baseLines = [.. prefix, .. DiffTestHelpers.Lines(20_000, "old"), .. suffix];
		string[] current = [.. prefix, .. DiffTestHelpers.Lines(20_000, "ours"), .. suffix];
		string[] incoming = [.. prefix, .. DiffTestHelpers.Lines(20_000, "theirs"), .. suffix];

		var options = new MergeOptions { MaxComputationTime = TimeSpan.FromTicks(1) };

		MergeResult fromLines = ThreeWayMerger.Merge(baseLines, current, incoming, options);
		MergeResult fromText = ThreeWayMerger.Merge(string.Concat(baseLines), string.Concat(current), string.Concat(incoming), options);

		Assert.IsTrue(fromLines.HitTimeout);
		Assert.IsTrue(fromText.HitTimeout);
		Assert.IsTrue(fromLines.HasConflicts);
		Assert.AreEqual(string.Concat(prefix), string.Concat(fromLines.Segments[0].CurrentLines));
	}

	[TestMethod]
	public void Merge_WithABudgetPastTheRangeOfTheClock_MeansNoLimit()
	{
		string[] prefix = DiffTestHelpers.Lines(100, "prefix");
		string[] suffix = DiffTestHelpers.Lines(100, "suffix");

		string[] baseLines = [.. prefix, .. DiffTestHelpers.Lines(2_000, "old"), .. suffix];
		string[] current = [.. prefix, .. DiffTestHelpers.Lines(2_000, "ours"), .. suffix];
		string[] incoming = [.. prefix, .. DiffTestHelpers.Lines(2_000, "theirs"), .. suffix];

		foreach (TimeSpan budget in new[] { TimeSpan.MaxValue, Timeout.InfiniteTimeSpan })
		{
			MergeResult result = ThreeWayMerger.Merge(baseLines, current, incoming, new MergeOptions { MaxComputationTime = budget });

			Assert.IsFalse(result.HitTimeout, budget.ToString());
			Assert.HasCount(1, result.Conflicts);
		}
	}

	[TestMethod]
	public void Merge_WithoutOptions_UsesTheDefaultBudgetAndReportsNoTimeoutForASmallMerge()
	{
		Assert.IsFalse(ThreeWayMerger.Merge("a\nb\n", "A\nb\n", "a\nB\n").HitTimeout);
		Assert.IsFalse(ThreeWayMerger.Merge("a\nb\n", "A\nb\n", "a\nB\n", MergeOptions.Default).HitTimeout);
	}

	[TestMethod]
	public void Merge_WithOptions_ANullArgument_Throws()
	{
		string[] lines = ["a\n"];

		Assert.Throws<ArgumentNullException>(() => ThreeWayMerger.Merge("a", "b", "c", null!));
		Assert.Throws<ArgumentNullException>(() => ThreeWayMerger.Merge(lines, lines, lines, null!));
		Assert.Throws<ArgumentNullException>(() => ThreeWayMerger.Merge(null!, "b", "c", MergeOptions.Default));
	}

	[TestMethod]
	public void Merge_RandomEditsOfOneBase_AlwaysReplayToATextThatKeepsEverySideChangeOrConflicts()
	{
		var random = new Random(11);

		for (int iteration = 0; iteration < 500; iteration++)
		{
			string[] baseLines = [.. Enumerable.Range(0, random.Next(0, 12)).Select(index => $"line {index}\n")];
			string[] current = Edit(baseLines, random, "ours");
			string[] incoming = Edit(baseLines, random, "theirs");

			MergeResult result = ThreeWayMerger.Merge(baseLines, current, incoming);

			// A side that did not change the base leaves the other side as the whole result.
			if (current.SequenceEqual(baseLines))
				Assert.AreEqual(string.Concat(incoming), result.GetText());

			if (incoming.SequenceEqual(baseLines))
				Assert.AreEqual(string.Concat(current), result.GetText());

			if (!result.HasConflicts)
			{
				// Without a conflict the choice of a side changes nothing.
				Assert.AreEqual(result.GetText(), result.DecideAll(MergeDecision.Current).GetText());
				Assert.AreEqual(result.GetText(), result.DecideAll(MergeDecision.Incoming).GetText());
			}
		}
	}

	private static string[] Edit(string[] lines, Random random, string tag)
	{
		List<string> edited = [.. lines];

		for (int edit = random.Next(0, 3); edit > 0; edit--)
		{
			int position = edited.Count == 0 ? 0 : random.Next(edited.Count);

			switch (random.Next(3))
			{
				case 0 when edited.Count > 0:
					edited[position] = $"{tag} {position}\n";
					break;

				case 1 when edited.Count > 0:
					edited.RemoveAt(position);
					break;

				default:
					edited.Insert(position, $"{tag} inserted {position}\n");
					break;
			}
		}

		return [.. edited];
	}
}
