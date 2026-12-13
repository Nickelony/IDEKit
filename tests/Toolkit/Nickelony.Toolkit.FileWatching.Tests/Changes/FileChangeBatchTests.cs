namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileChangeBatchTests
{
	private static FileChange Change(string fileName, FileChangeKind kind) => new(TestPaths.Script(fileName), kind);

	[TestMethod]
	public void Constructor_WithChangesOnly_HasNoLockedChanges()
	{
		var batch = new FileChangeBatch([Change("a.test", FileChangeKind.Created)]);

		Assert.AreEqual(1, batch.Count);
		Assert.IsEmpty(batch.LockedChanges);
	}

	[TestMethod]
	public void Constructor_WithLockedChanges_KeepsThemApartFromTheChanges()
	{
		var batch = new FileChangeBatch([Change("a.test", FileChangeKind.Created)], [Change("b.test", FileChangeKind.Changed)]);

		Assert.AreEqual(Change("a.test", FileChangeKind.Created), Assert.ContainsSingle(batch.Changes));
		Assert.AreEqual(Change("b.test", FileChangeKind.Changed), Assert.ContainsSingle(batch.LockedChanges));
		Assert.AreEqual(1, batch.Count);
	}

	[TestMethod]
	public void FoldReplacements_OfALockedCreationThatFollowsADeletion_NamesTheFoldedChangeAsLocked()
	{
		string path = TestPaths.Script("replaced.test");

		var batch = new FileChangeBatch(
			[new FileChange(path, FileChangeKind.Deleted), new FileChange(path, FileChangeKind.Created), Change("other.test", FileChangeKind.Changed)],
			[new FileChange(path, FileChangeKind.Created)]
		);

		FileChangeBatch folded = batch.FoldReplacements();

		Assert.AreEqual(2, folded.Count);
		Assert.AreEqual(new FileChange(path, FileChangeKind.Changed), Assert.ContainsSingle(folded.LockedChanges));
		Assert.IsTrue(folded.LockedChanges.All(folded.Changes.Contains), "The locked changes stay a subset of the changes.");
	}

	[TestMethod]
	public void Constructor_CopiesTheSequencesItIsGiven()
	{
		List<FileChange> changes = [Change("a.test", FileChangeKind.Created)];
		List<FileChange> lockedChanges = [Change("b.test", FileChangeKind.Changed)];

		var batch = new FileChangeBatch(changes, lockedChanges);

		changes.Clear();
		lockedChanges.Clear();

		Assert.ContainsSingle(batch.Changes);
		Assert.ContainsSingle(batch.LockedChanges);
	}

	[TestMethod]
	public void Constructor_WithANullSequence_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileChangeBatch(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileChangeBatch(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileChangeBatch([], null!));
	}

	[TestMethod]
	public void FoldReplacements_OfARenamedChange_LeavesTheBatchAsItIs()
	{
		string path = TestPaths.Script("target.test");

		var batch = new FileChangeBatch([new FileChange(path, FileChangeKind.Deleted), new FileChange(path, FileChangeKind.Renamed, TestPaths.Script("source.test"))]);

		Assert.AreSame(batch, batch.FoldReplacements());
	}
}
