namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileChangeCoalescerTests
{
	[TestMethod]
	public void Add_DeleteThenCreateForSamePath_PreservesDeleteThenCreatePair()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Deleted);
		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Created);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.HasCount(2, drainedChanges);
		Assert.AreEqual(TestPaths.Script("test.ext"), drainedChanges[0].FilePath);
		Assert.AreEqual(FileChangeKind.Deleted, drainedChanges[0].Kind);
		Assert.AreEqual(TestPaths.Script("test.ext"), drainedChanges[1].FilePath);
		Assert.AreEqual(FileChangeKind.Created, drainedChanges[1].Kind);
		Assert.IsTrue(coalescer.IsEmpty);
	}

	[TestMethod]
	public void Add_CreatedThenChangedForSamePath_PreservesCreated()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Created);
		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Changed);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.HasCount(1, drainedChanges);
		Assert.AreEqual(FileChangeKind.Created, drainedChanges[0].Kind);
	}

	[TestMethod]
	public void Add_CreatedThenDeletedForSamePath_RemovesBufferedEntry()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Created);
		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Deleted);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.IsEmpty(drainedChanges);
		Assert.IsTrue(coalescer.IsEmpty);
	}

	[TestMethod]
	public void Add_CreatedChangedThenDeletedForSamePath_RemovesBufferedEntry()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Created);
		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Changed);
		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Deleted);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.IsEmpty(drainedChanges);
		Assert.IsTrue(coalescer.IsEmpty);
	}

	[TestMethod]
	public void Add_CasingVariants_PreservesBothChanges()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(TestPaths.Script("Test.ext"), FileChangeKind.Deleted);
		coalescer.Add(TestPaths.Script("test.ext").ToLowerInvariant(), FileChangeKind.Created);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.HasCount(2, drainedChanges);
		Assert.AreEqual(TestPaths.Script("Test.ext"), drainedChanges[0].FilePath);
		Assert.AreEqual(FileChangeKind.Deleted, drainedChanges[0].Kind);
		Assert.AreEqual(TestPaths.Script("test.ext").ToLowerInvariant(), drainedChanges[1].FilePath);
		Assert.AreEqual(FileChangeKind.Created, drainedChanges[1].Kind);
	}

	[TestMethod]
	public void Add_UnderACaseInsensitiveComparison_CoalescesCaseVariantsIntoOneChange()
	{
		var coalescer = new FileChangeCoalescer(LocalPathComparisonPolicy.CaseInsensitive);

		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Created);
		coalescer.Add(TestPaths.Script("Test.ext"), FileChangeKind.Changed);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.HasCount(1, drainedChanges);
		Assert.AreEqual(TestPaths.Script("Test.ext"), drainedChanges[0].FilePath);
		Assert.AreEqual(FileChangeKind.Created, drainedChanges[0].Kind);
	}

	[TestMethod]
	public void Add_UnderACaseSensitiveComparison_KeepsCaseVariantsAsSeparateChanges()
	{
		var coalescer = new FileChangeCoalescer(LocalPathComparisonPolicy.CaseSensitive);

		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Created);
		coalescer.Add(TestPaths.Script("Test.ext"), FileChangeKind.Changed);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.HasCount(2, drainedChanges);
		Assert.AreEqual(TestPaths.Script("test.ext"), drainedChanges[0].FilePath);
		Assert.AreEqual(FileChangeKind.Created, drainedChanges[0].Kind);
		Assert.AreEqual(TestPaths.Script("Test.ext"), drainedChanges[1].FilePath);
		Assert.AreEqual(FileChangeKind.Changed, drainedChanges[1].Kind);
	}

	[TestMethod]
	public void Add_CreatedThenDeletedForDifferentCasing_PreservesBothOccurrences()
	{
		// A case-only replacement must stay observable: the earlier create and the later delete belong to different
		// casings and must not cancel each other out on case-insensitive hosts.
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Created);
		coalescer.Add(TestPaths.Script("Test.ext"), FileChangeKind.Deleted);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.HasCount(2, drainedChanges);
		Assert.AreEqual(TestPaths.Script("test.ext"), drainedChanges[0].FilePath);
		Assert.AreEqual(FileChangeKind.Created, drainedChanges[0].Kind);
		Assert.AreEqual(TestPaths.Script("Test.ext"), drainedChanges[1].FilePath);
		Assert.AreEqual(FileChangeKind.Deleted, drainedChanges[1].Kind);
	}

	[TestMethod]
	public void Add_CreatedThenDeletedForDifferentCasingThenCreated_DropsSupersededDelete()
	{
		// The third event recreates the path, so forwarding the pending delete of the previous casing would report a
		// removal the server must not apply.
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(TestPaths.Script("test.ext"), FileChangeKind.Created);
		coalescer.Add(TestPaths.Script("Test.ext"), FileChangeKind.Deleted);
		coalescer.Add(TestPaths.Script("Test.ext"), FileChangeKind.Created);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.HasCount(1, drainedChanges);
		Assert.AreEqual(TestPaths.Script("Test.ext"), drainedChanges[0].FilePath);
		Assert.AreEqual(FileChangeKind.Created, drainedChanges[0].Kind);
	}

	[TestMethod]
	public void DrainBatch_ClearsBufferedEntries()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(TestPaths.Script("first.ext"), FileChangeKind.Changed);
		coalescer.Add(TestPaths.Script("second.ext"), FileChangeKind.Deleted);

		FileChangeBatch drainedBatch = coalescer.DrainBatch();
		FileChangeBatch drainedAgain = coalescer.DrainBatch();

		Assert.AreEqual(2, drainedBatch.Count);
		Assert.AreEqual(0, drainedAgain.Count);
		Assert.IsTrue(coalescer.IsEmpty);
	}

	[TestMethod]
	public void DrainBatch_EntriesAreExposedAsReadOnlyView()
	{
		var coalescer = new FileChangeCoalescer();
		coalescer.Add(TestPaths.Script("first.ext"), FileChangeKind.Changed);

		FileChangeBatch drainedBatch = coalescer.DrainBatch();

		Assert.ThrowsExactly<NotSupportedException>(() =>
			((IList<FileChange>)drainedBatch.Changes)[0] = new FileChange(TestPaths.Script("second.ext"), FileChangeKind.Deleted)
		);
	}

	[TestMethod]
	public void DrainBatch_MultiplePaths_PreservesFirstPendingOccurrenceOrder()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(TestPaths.Script("first.ext"), FileChangeKind.Created);
		coalescer.Add(TestPaths.Script("second.ext"), FileChangeKind.Changed);
		coalescer.Add(TestPaths.Script("first.ext"), FileChangeKind.Changed);
		coalescer.Add(TestPaths.Script("third.ext"), FileChangeKind.Deleted);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.AreSequenceEqual(
			[TestPaths.Script("first.ext"), TestPaths.Script("second.ext"), TestPaths.Script("third.ext")],
			[.. drainedChanges.Select(change => change.FilePath)]
		);

		Assert.AreSequenceEqual(
			[FileChangeKind.Created, FileChangeKind.Changed, FileChangeKind.Deleted],
			[.. drainedChanges.Select(change => change.Kind)]
		);
	}

	[TestMethod]
	public void DrainBatch_PathRemovedAndReadded_GetsNewPendingOrder()
	{
		var coalescer = new FileChangeCoalescer();

		coalescer.Add(TestPaths.Script("first.ext"), FileChangeKind.Created);
		coalescer.Add(TestPaths.Script("first.ext"), FileChangeKind.Deleted);
		coalescer.Add(TestPaths.Script("second.ext"), FileChangeKind.Changed);
		coalescer.Add(TestPaths.Script("first.ext"), FileChangeKind.Created);

		IReadOnlyList<FileChange> drainedChanges = coalescer.DrainBatch().Changes;

		Assert.AreSequenceEqual(
			[TestPaths.Script("second.ext"), TestPaths.Script("first.ext")],
			[.. drainedChanges.Select(change => change.FilePath)]
		);
	}
}
