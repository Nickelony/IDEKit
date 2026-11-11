using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration.Tests;

/// <summary>Covers the walk over an <see cref="IFileTreeFileSystem"/>: what it reads, what the <c>.gitignore</c> files keep out, and how it treats a folder that fails.</summary>
[TestClass]
public sealed class FileTreeWalkerFileSystemTests
{
	private static readonly string s_root = LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "walker-root"));

	private static string[] Walk(IFileTreeFileSystem tree, bool honorsGitIgnore, params string[] excludeGlobs)
	{
		var comparison = LocalPathComparisonPolicy.CaseSensitive;

		return
		[
			.. FileTreeWalker
				.List(
					directory: s_root,
					root: s_root,
					filter: new PathGlobFilter(excludeGlobs, comparison),
					fileSystem: tree,
					gitIgnore: honorsGitIgnore ? new GitIgnoreFilter(s_root, tree, comparison) : null,
					cancellationToken: CancellationToken.None
				)
				.Select(path => Path.GetRelativePath(s_root, path).Replace('\\', '/'))
				.Order(StringComparer.Ordinal),
		];
	}

	[TestMethod]
	public void List_ATreeInMemory_ListsItsFilesAndLeavesOutALink()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile("a.txt");
		tree.AddFile("sub/b.txt");

		tree.AddLink("sub/link");

		Assert.AreSequenceEqual(["a.txt", "sub/b.txt"], Walk(tree, honorsGitIgnore: false));
	}

	[TestMethod]
	public void List_WithGitIgnore_LeavesOutWhatTheFilesNameAndNeverReadsAnIgnoredFolder()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile(".gitignore", "node_modules/\n*.log\n!keep.log\n");
		tree.AddFile("node_modules/pkg/index.js");
		tree.AddFile("src/a.cs");
		tree.AddFile("src/debug.log");
		tree.AddFile("src/keep.log");
		tree.AddFile("src/.gitignore", "generated/\n");
		tree.AddFile("src/generated/g.cs");

		Assert.AreSequenceEqual([".gitignore", "src/.gitignore", "src/a.cs", "src/keep.log"], Walk(tree, honorsGitIgnore: true));
		Assert.DoesNotContain(tree.PathOf("node_modules"), tree.ReadFolders);
		Assert.DoesNotContain(tree.PathOf("src/generated"), tree.ReadFolders);
	}

	[TestMethod]
	public void List_WithoutGitIgnore_ListsTheIgnoredFilesToo()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile(".gitignore", "node_modules/\n");
		tree.AddFile("node_modules/index.js");

		Assert.AreSequenceEqual([".gitignore", "node_modules/index.js"], Walk(tree, honorsGitIgnore: false));
	}

	[TestMethod]
	public void List_TheGlobsAndTheGitIgnore_BothExclude()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile(".gitignore", "*.log\n");
		tree.AddFile("a.log");
		tree.AddFile("b.tmp");
		tree.AddFile("c.cs");

		Assert.AreSequenceEqual([".gitignore", "c.cs"], Walk(tree, honorsGitIgnore: true, "*.tmp"));
	}

	[TestMethod]
	public void List_AFolderThatThrowsWhileItIsRead_ContributesNoFiles()
	{
		var tree = new FailingTree(s_root);

		tree.AddFile("a.txt");
		tree.AddFile("bad/b.txt");
		tree.AddFile("good/c.txt");

		Assert.AreSequenceEqual(["a.txt", "good/c.txt"], Walk(tree, honorsGitIgnore: false));
	}

	[TestMethod]
	public void List_ANullFileSystem_ThrowsBeforeTheEnumerationStarts()
	{
		var filter = new PathGlobFilter([], LocalPathComparisonPolicy.CaseSensitive);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			FileTreeWalker.List(directory: s_root, root: s_root, filter, fileSystem: null!, gitIgnore: null, cancellationToken: CancellationToken.None)
		);
	}

	private sealed class FailingTree(string root) : IFileTreeFileSystem
	{
		private readonly FakeFileTree _inner = new(root);

		public string AddFile(string relativePath) => _inner.AddFile(relativePath);

		public IReadOnlyList<FileTreeEntry> ReadFolder(string folderPath) =>
			Path.GetFileName(folderPath) == "bad" ? throw new UnauthorizedAccessException(folderPath) : _inner.ReadFolder(folderPath);

		public FileAttributes GetAttributes(string path) => _inner.GetAttributes(path);

		public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

		public string GetPathOnDisk(string folderPath, string name) => _inner.GetPathOnDisk(folderPath, name);

		public string? ReadText(string filePath) => _inner.ReadText(filePath);
	}
}
