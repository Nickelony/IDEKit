namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileChangeCoalescerRenameTests
{
	private static readonly string s_a = TestPaths.Script("a.ext");
	private static readonly string s_b = TestPaths.Script("b.ext");
	private static readonly string s_c = TestPaths.Script("c.ext");

	[TestMethod]
	public void AddRename_OfAFileTheHostKnows_DrainsOneRenamedChangeWithTheOldPath()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);

		Assert.AreSequenceEqual([Renamed(s_a, s_b)], Drain(coalescer));
		Assert.IsTrue(coalescer.IsEmpty);
	}

	[TestMethod]
	public void AddRename_ThenAChangeOfTheNewPath_KeepsTheRenameAndAddsTheChange()
	{
		// The rename does not say the content stayed the same, so a host that moves its document also reloads it.
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);
		coalescer.Add(s_b, FileChangeKind.Changed);

		Assert.AreSequenceEqual([Renamed(s_a, s_b), new FileChange(s_b, FileChangeKind.Changed)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ThenSeveralChangesOfTheNewPath_AddsOneChange()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);

		coalescer.Add(s_b, FileChangeKind.Changed);
		coalescer.Add(s_b, FileChangeKind.Changed);

		Assert.HasCount(2, Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_OfAChangedFile_ReportsTheRenameAndTheChangeOfTheNewPath()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(s_a, FileChangeKind.Changed);
		coalescer.AddRename(s_a, s_b);

		Assert.AreSequenceEqual([Renamed(s_a, s_b), new FileChange(s_b, FileChangeKind.Changed)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ThenARenameOfTheNewPath_ReportsOneRenameFromTheFirstOldPath()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);
		coalescer.AddRename(s_b, s_c);

		Assert.AreSequenceEqual([Renamed(s_a, s_c)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ThenARenameOfTheNewPathAfterAChange_KeepsTheChangeOfTheLastPath()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);
		coalescer.Add(s_b, FileChangeKind.Changed);
		coalescer.AddRename(s_b, s_c);

		Assert.AreSequenceEqual([Renamed(s_a, s_c), new FileChange(s_c, FileChangeKind.Changed)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ThenADeleteOfTheNewPath_ReportsTheDeleteOfTheOldPath()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);
		coalescer.Add(s_b, FileChangeKind.Deleted);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Deleted)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ThenADeleteOfTheNewPathAfterAChange_ReportsTheDeleteOfTheOldPath()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);

		coalescer.Add(s_b, FileChangeKind.Changed);
		coalescer.Add(s_b, FileChangeKind.Deleted);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Deleted)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ThenADeleteAndACreateOfTheOldPath_KeepsTheReplacementOfTheOldPathObservable()
	{
		// The old path was deleted before the new file took its name, so the creation must not cancel the deletion.
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);

		coalescer.Add(s_a, FileChangeKind.Created);
		coalescer.Add(s_b, FileChangeKind.Deleted);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Deleted), new FileChange(s_a, FileChangeKind.Created)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_OfACreatedFile_ReportsTheCreationOfTheNewPath()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(s_a, FileChangeKind.Created);
		coalescer.AddRename(s_a, s_b);

		Assert.AreSequenceEqual([new FileChange(s_b, FileChangeKind.Created)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_OfACreatedFileThenADeleteOfTheNewPath_ReportsNothing()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(s_a, FileChangeKind.Created);
		coalescer.AddRename(s_a, s_b);
		coalescer.Add(s_b, FileChangeKind.Deleted);

		Assert.IsEmpty(Drain(coalescer));
		Assert.IsTrue(coalescer.IsEmpty);
	}

	[TestMethod]
	public void AddRename_BackToTheOldPath_ReportsTheChangeOfTheOldPath()
	{
		// The host can have read the start while the file was away, so the start is reported as changed.
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);
		coalescer.AddRename(s_b, s_a);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Changed)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_BackToTheOldPathAfterAChange_ReportsTheChangeOfTheOldPath()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);
		coalescer.Add(s_b, FileChangeKind.Changed);
		coalescer.AddRename(s_b, s_a);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Changed)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_OntoADeletedPath_ReportsTheDeleteOfTheOldPathAndTheChangeOfTheNewPath()
	{
		// The new path was a file the host knows, and the rename replaced it.
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(s_b, FileChangeKind.Deleted);
		coalescer.AddRename(s_a, s_b);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Deleted), new FileChange(s_b, FileChangeKind.Changed)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_OntoAChangedPath_ReportsTheDeleteOfTheOldPathAndTheChangeOfTheNewPath()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(s_b, FileChangeKind.Changed);
		coalescer.AddRename(s_a, s_b);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Deleted), new FileChange(s_b, FileChangeKind.Changed)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_OntoACreatedPath_ReportsTheRenameOnly()
	{
		// The window created the new path, so the host knows no file there that the rename replaces.
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(s_b, FileChangeKind.Created);
		coalescer.AddRename(s_a, s_b);

		Assert.AreSequenceEqual([Renamed(s_a, s_b)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_OntoTheNewPathOfAnotherRename_DeletesTheFirstOldPath()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);
		coalescer.AddRename(s_c, s_b);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Deleted), Renamed(s_c, s_b)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_OfTheOldPathOfAnotherRename_KeepsBothRenamesInOrder()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);
		coalescer.AddRename(s_c, s_a);

		Assert.AreSequenceEqual([Renamed(s_a, s_b), Renamed(s_c, s_a)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ThatOnlyChangesTheCase_IsADeleteAndACreate()
	{
		// Both names are one key when case is ignored, and the case-only replacement stays observable.
		var coalescer = new FileChangeCoalescer(LocalPathComparisonPolicy.CaseInsensitive);

		coalescer.AddRename(TestPaths.Script("a.ext"), TestPaths.Script("A.ext"));

		Assert.AreSequenceEqual(
			[new FileChange(TestPaths.Script("a.ext"), FileChangeKind.Deleted), new FileChange(TestPaths.Script("A.ext"), FileChangeKind.Created)],
			Drain(coalescer)
		);
	}

	[TestMethod]
	public void AddRename_WhoseOldPathHasAnUnexpectedPendingState_IsADeleteAndACreate()
	{
		// A deleted file cannot be renamed, so the buffered state is not the one that the rename rules describe.
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(s_a, FileChangeKind.Deleted);
		coalescer.AddRename(s_a, s_b);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Deleted), new FileChange(s_b, FileChangeKind.Created)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_WithABlankOldPath_IsACreate()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(" ", s_b);

		Assert.AreSequenceEqual([new FileChange(s_b, FileChangeKind.Created)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_WithABlankNewPath_IsADelete()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, "");

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Deleted)], Drain(coalescer));
	}

	[TestMethod]
	public void Add_WithARenamedKindAndNoOldPath_IsACreate()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(s_b, FileChangeKind.Renamed);

		Assert.AreSequenceEqual([new FileChange(s_b, FileChangeKind.Created)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRange_WithARenamedChange_AddsTheRename()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRange([Renamed(s_a, s_b), new FileChange(s_b, FileChangeKind.Changed)]);

		Assert.AreSequenceEqual([Renamed(s_a, s_b), new FileChange(s_b, FileChangeKind.Changed)], Drain(coalescer));
	}

	[TestMethod]
	public void Add_WithARenamedChangeThatNamesNoOldPath_IsACreate()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(new FileChange(s_b, FileChangeKind.Renamed));

		Assert.AreSequenceEqual([new FileChange(s_b, FileChangeKind.Created)], Drain(coalescer));
	}

	[TestMethod]
	public void DrainBatch_OfARenameAndOtherChanges_KeepsFirstPendingOrder()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(s_c, FileChangeKind.Changed);
		coalescer.AddRename(s_a, s_b);

		Assert.AreSequenceEqual([new FileChange(s_c, FileChangeKind.Changed), Renamed(s_a, s_b)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_FromManyThreadsWithOtherChanges_NeverLosesAFile()
	{
		var coalescer = new FileChangeCoalescer();
		const int Count = 200;

		Parallel.For(
			0,
			Count,

			index =>
			{
				coalescer.AddRename(TestPaths.Script($"old{index}.ext"), TestPaths.Script($"new{index}.ext"));
				coalescer.Add(TestPaths.Script($"other{index}.ext"), FileChangeKind.Changed);
			}
		);

		IReadOnlyList<FileChange> changes = Drain(coalescer);

		Assert.HasCount(Count * 2, changes);
		Assert.AreEqual(Count, changes.Count(change => change.Kind == FileChangeKind.Renamed));
	}

	private static FileChange Renamed(string oldPath, string newPath) => new(newPath, FileChangeKind.Renamed, oldPath);
	private static IReadOnlyList<FileChange> Drain(FileChangeCoalescer coalescer) => coalescer.DrainBatch().Changes;

	[TestMethod]
	public void AddRename_ThenACreateOfTheOldPathAndARenameOfTheNewPath_KeepsTheRenameAheadOfTheCreate()
	{
		// Applied from front to back, a rename that came later must not land on a file that was created at its start.
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);

		coalescer.Add(s_a, FileChangeKind.Created);

		coalescer.AddRename(s_b, s_c);

		Assert.AreSequenceEqual([Renamed(s_a, s_c), new FileChange(s_a, FileChangeKind.Created)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ThenARenameOntoTheOldPathAndARenameOfTheNewPath_KeepsTheRenamesInOrder()
	{
		var coalescer = new FileChangeCoalescer();
		string d = TestPaths.Script("d.ext");

		coalescer.AddRename(s_a, s_b);
		coalescer.AddRename(s_c, s_a);
		coalescer.AddRename(s_b, d);

		Assert.AreSequenceEqual([Renamed(s_a, d), Renamed(s_c, s_a)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ForASwapThroughATemporaryName_ReportsTheChangeOfBothFiles()
	{
		var coalescer = new FileChangeCoalescer();
		string temporary = TestPaths.Script("temporary.ext");

		coalescer.AddRename(s_a, temporary);
		coalescer.AddRename(s_b, s_a);
		coalescer.AddRename(temporary, s_b);

		FileChangeBatch batch = coalescer.DrainBatch();

		Assert.DoesNotContain(change => change.Kind == FileChangeKind.Renamed, batch.Changes);

		// The dispatcher folds each deleted and created pair, as it does for the engine without renames.
		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Changed), new FileChange(s_b, FileChangeKind.Changed)], [.. batch.FoldReplacements().Changes]);
	}

	[TestMethod]
	public void AddRename_ForARotationThroughATemporaryName_ReportsTheChangeOfEveryFile()
	{
		var coalescer = new FileChangeCoalescer();
		string temporary = TestPaths.Script("temporary.ext");

		coalescer.AddRename(s_a, temporary);
		coalescer.AddRename(s_b, s_a);
		coalescer.AddRename(s_c, s_b);
		coalescer.AddRename(temporary, s_c);

		FileChangeBatch batch = coalescer.DrainBatch().FoldReplacements();

		Assert.AreEqual(3, batch.Count);
		Assert.IsTrue(batch.Changes.All(change => change.Kind == FileChangeKind.Changed));
		Assert.AreSequenceEqual([s_a, s_b, s_c], [.. batch.Changes.Select(change => change.FilePath).Order(StringComparer.Ordinal)]);
	}

	[TestMethod]
	public void AddReplayed_ForASwapThatFailedItsDispatch_KeepsTheChangedFiles()
	{
		// The swap batch that the first coalescer drained goes back into the replay buffer when its dispatch fails.
		var first = new FileChangeBuffer();
		string temporary = TestPaths.Script("temporary.ext");

		first.AddPendingRange([Renamed(s_a, temporary), Renamed(s_b, s_a), Renamed(temporary, s_b)]);

		FileChangeBatch drained = first.DrainBatch();
		var replay = new FileChangeBuffer();

		replay.AddReplayed(drained);

		FileChangeBatch retried = replay.DrainBatch().FoldReplacements();

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Changed), new FileChange(s_b, FileChangeKind.Changed)], [.. retried.Changes]);
	}

	[TestMethod]
	public void AddRange_OfADrainedBatchThatRenamesBackToTheStart_ReportsAChangeInsteadOfNothing()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRange([Renamed(s_a, s_b), Renamed(s_b, s_a)], isReplay: true);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Deleted), new FileChange(s_a, FileChangeKind.Created)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ReportedTwice_IsOneRename()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);
		coalescer.AddRename(s_a, s_b);

		Assert.AreSequenceEqual([Renamed(s_a, s_b)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ReportedTwiceAfterAChange_KeepsTheRenameAndTheChange()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);
		coalescer.Add(s_b, FileChangeKind.Changed);
		coalescer.AddRename(s_a, s_b);

		Assert.AreSequenceEqual([Renamed(s_a, s_b), new FileChange(s_b, FileChangeKind.Changed)], Drain(coalescer));
	}

	[TestMethod]
	public void AddRename_ThenAStrayChangeOfTheOldPathAndADeleteOfTheNewPath_PairsTheDeleteWithTheChange()
	{
		// A stray change of the vacated name means that a file exists there again, which replaces the one that moved.
		var coalescer = new FileChangeCoalescer();

		coalescer.AddRename(s_a, s_b);

		coalescer.Add(s_a, FileChangeKind.Changed);
		coalescer.Add(s_b, FileChangeKind.Deleted);

		Assert.AreSequenceEqual([new FileChange(s_a, FileChangeKind.Deleted), new FileChange(s_a, FileChangeKind.Created)], Drain(coalescer));
	}
}
