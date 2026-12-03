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
}
