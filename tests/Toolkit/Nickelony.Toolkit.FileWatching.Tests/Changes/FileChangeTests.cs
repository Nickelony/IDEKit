namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileChangeTests
{
	[TestMethod]
	public void Constructor_WithAPathAndAKind_HasNoOldPath()
	{
		var change = new FileChange(TestPaths.Script("a.ext"), FileChangeKind.Created);
		Assert.IsNull(change.OldFilePath);
	}

	[TestMethod]
	public void Constructor_WithAnOldPath_KeepsIt()
	{
		var change = new FileChange(TestPaths.Script("b.ext"), FileChangeKind.Renamed, TestPaths.Script("a.ext"));

		Assert.AreEqual(TestPaths.Script("b.ext"), change.FilePath);
		Assert.AreEqual(FileChangeKind.Renamed, change.Kind);
		Assert.AreEqual(TestPaths.Script("a.ext"), change.OldFilePath);
	}

	[TestMethod]
	public void Deconstruct_StillYieldsThePathAndTheKind()
	{
		(string path, FileChangeKind kind) = new FileChange(TestPaths.Script("b.ext"), FileChangeKind.Renamed, TestPaths.Script("a.ext"));

		Assert.AreEqual(TestPaths.Script("b.ext"), path);
		Assert.AreEqual(FileChangeKind.Renamed, kind);
	}

	[TestMethod]
	public void Equals_ComparesTheOldPathToo()
	{
		var fromA = new FileChange(TestPaths.Script("c.ext"), FileChangeKind.Renamed, TestPaths.Script("a.ext"));
		var fromB = new FileChange(TestPaths.Script("c.ext"), FileChangeKind.Renamed, TestPaths.Script("b.ext"));

		Assert.AreNotEqual(fromA, fromB);
		Assert.AreEqual(fromA, new FileChange(TestPaths.Script("c.ext"), FileChangeKind.Renamed) { OldFilePath = TestPaths.Script("a.ext") });
	}

	[TestMethod]
	public void Constructor_WithTheRenamedKindAndNoOldPath_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => new FileChange(TestPaths.Script("b.ext"), FileChangeKind.Renamed, null));

	[TestMethod]
	public void Constructor_WithAnOldPathAndAnotherKind_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => new FileChange(TestPaths.Script("b.ext"), FileChangeKind.Changed, TestPaths.Script("a.ext")));

	[TestMethod]
	public void Constructor_WithAnotherKindAndNoOldPath_IsTheSameChangeAsTheTwoArgumentConstructor()
	{
		Assert.AreEqual(
			new FileChange(TestPaths.Script("a.ext"), FileChangeKind.Created),
			new FileChange(TestPaths.Script("a.ext"), FileChangeKind.Created, null)
		);
	}

	[TestMethod]
	public void With_CanStillBuildAChangeOfAnotherKindThatKeepsTheOldPath()
	{
		// Only the constructor validates the pair, so a reader ignores the old path unless the kind is Renamed.
		FileChange changed = new FileChange(TestPaths.Script("b.ext"), FileChangeKind.Renamed, TestPaths.Script("a.ext")) with { Kind = FileChangeKind.Changed };
		Assert.AreEqual(TestPaths.Script("a.ext"), changed.OldFilePath);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Constructor_WithTheRenamedKindAndABlankOldPath_Throws(string oldPath) =>
		Assert.ThrowsExactly<ArgumentException>(() => new FileChange(TestPaths.Script("b.ext"), FileChangeKind.Renamed, oldPath));
}
