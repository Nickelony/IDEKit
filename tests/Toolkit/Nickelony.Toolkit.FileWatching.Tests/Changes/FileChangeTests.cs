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
}
