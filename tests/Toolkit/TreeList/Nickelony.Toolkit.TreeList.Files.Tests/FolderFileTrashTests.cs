namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FolderFileTrashTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private FolderFileTrash CreateTrash() => new(_tree, _tree.PathOf(".trash"));

	private string[] Remaining() => [.. _tree.Paths().Where(path => !path.StartsWith(".trash", StringComparison.Ordinal))];

	[TestMethod]
	public void MoveToTrash_MovesAFileIntoAFolderOfItsOwn()
	{
		FolderFileTrash trash = CreateTrash();
		string file = _tree.AddFile("a.txt", length: 5);

		string token = trash.MoveToTrash(file);

		Assert.AreEqual(0, Remaining().Length);
		Assert.IsTrue(_tree.FileExists(token));
		Assert.AreEqual("a.txt", Path.GetFileName(token));
		Assert.AreEqual(5, _tree.GetFileLength(token));
	}

	[TestMethod]
	public void MoveToTrash_OfAFolder_KeepsItsContent()
	{
		FolderFileTrash trash = CreateTrash();
		string folder = _tree.AddFolder("src");

		_ = _tree.AddFile("src/a.txt");
		_ = _tree.AddFile("src/inner/b.txt");

		string token = trash.MoveToTrash(folder);

		Assert.AreEqual(0, Remaining().Length);
		Assert.IsTrue(_tree.FileExists(Path.Combine(token, "a.txt")));
		Assert.IsTrue(_tree.FileExists(Path.Combine(token, "inner", "b.txt")));
	}

	[TestMethod]
	public void MoveToTrash_OfTwoItemsOfOneName_KeepsBoth()
	{
		FolderFileTrash trash = CreateTrash();

		string first = _tree.AddFile("a.txt", length: 1);
		string firstToken = trash.MoveToTrash(first);
		string second = _tree.AddFile("a.txt", length: 2);
		string secondToken = trash.MoveToTrash(second);

		Assert.AreNotEqual(firstToken, secondToken);
		Assert.AreEqual(1, _tree.GetFileLength(firstToken));
		Assert.AreEqual(2, _tree.GetFileLength(secondToken));
	}

	[TestMethod]
	public void MoveToTrash_ThatFails_LeavesTheItemAndNoEmptyFolderBehind()
	{
		FolderFileTrash trash = CreateTrash();
		string file = _tree.AddFile("a.txt");

		_tree.FailWhen = (verb, path) => verb == "move";

		_ = Assert.ThrowsExactly<IOException>(() => trash.MoveToTrash(file));

		_tree.FailWhen = null;

		CollectionAssert.AreEqual(new[] { ".trash", "a.txt" }, _tree.Paths().ToArray());
	}

	[TestMethod]
	public void CanRestore_TellsWhetherTheItemIsStillInTheTrash()
	{
		FolderFileTrash trash = CreateTrash();
		string token = trash.MoveToTrash(_tree.AddFile("a.txt"));

		Assert.IsTrue(trash.CanRestore(token));

		_tree.Delete(token, onlyIfEmpty: false);

		Assert.IsFalse(trash.CanRestore(token));
	}

	[TestMethod]
	public void Restore_PutsTheItemBackAndRemovesTheFolderOfItsDelete()
	{
		FolderFileTrash trash = CreateTrash();
		string folder = _tree.AddFolder("src");

		_ = _tree.AddFile("src/a.txt", length: 3);
		string token = trash.MoveToTrash(folder);

		trash.Restore(token, folder);

		CollectionAssert.AreEqual(new[] { ".trash", "src", "src/a.txt" }, _tree.Paths().ToArray());
		Assert.AreEqual(3, _tree.GetFileLength(_tree.PathOf("src/a.txt")));
	}

	[TestMethod]
	public void Restore_ToAPathThatIsTakenNow_FailsAndKeepsTheItemInTheTrash()
	{
		FolderFileTrash trash = CreateTrash();

		string file = _tree.AddFile("a.txt");
		string token = trash.MoveToTrash(file);

		_ = _tree.AddFile("a.txt");

		_ = Assert.ThrowsExactly<IOException>(() => trash.Restore(token, file));

		Assert.IsTrue(trash.CanRestore(token));
	}

	[TestMethod]
	public void Constructor_RejectsAnEmptyFolder() => _ = Assert.ThrowsExactly<ArgumentException>(() => new FolderFileTrash(_tree, string.Empty));
}
