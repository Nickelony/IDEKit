using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration.Tests;

/// <summary>
/// Covers the walk over an <see cref="IFileTreeFileSystem"/>: what it reads, what the <c>.gitignore</c>
/// files keep out, and how it treats a folder that fails.
/// </summary>
[TestClass]
public sealed class FileTreeWalkerFileSystemTests
{
	private static readonly string s_root = LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "walker-root"));

	private static string[] Walk(IFileTreeFileSystem tree, bool honorsGitIgnore, params string[] excludeGlobs) =>
		Walk(tree, honorsGitIgnore, entryFilter: null, excludeGlobs);

	private static string[] Walk(IFileTreeFileSystem tree, bool honorsGitIgnore, FileTreeEntryFilter? entryFilter, params string[] excludeGlobs)
	{
		LocalPathComparisonPolicy pathComparison = LocalPathComparisonPolicy.CaseSensitive;

		return
		[
			.. FileTreeWalker
				.EnumerateFiles(
					folderPath: s_root,
					rootFolderPath: s_root,
					pathFilter: new PathGlobFilter(excludeGlobs, pathComparison),
					fileSystem: tree,
					gitIgnore: honorsGitIgnore ? new GitIgnoreFilter(s_root, tree, pathComparison) : null,
					entryFilter,
					cancellationToken: CancellationToken.None
				)
				.Select(path => Path.GetRelativePath(s_root, path).Replace('\\', '/'))
				.Order(StringComparer.Ordinal),
		];
	}

	[TestMethod]
	public void EnumerateFiles_ATreeInMemory_ListsItsFilesAndLeavesOutALink()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile("a.txt");
		tree.AddFile("sub/b.txt");

		tree.AddLink("sub/link");

		Assert.AreSequenceEqual(["a.txt", "sub/b.txt"], Walk(tree, honorsGitIgnore: false));
	}

	[TestMethod]
	public void EnumerateFiles_WithAnEntryFilter_LeavesOutWhatItHidesAndNeverEntersAHiddenFolder()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile("a.cs");
		tree.AddFile("notes.md");
		tree.AddFile("Scripts/Engine/core.lua");
		tree.AddFile("Scripts/main.lua");

		// The include-only filter of a script explorer: the files of one language, and no folder that ends in Scripts/Engine.
		var scripts = new PathGlobFilter(["*.lua"], LocalPathComparisonPolicy.CaseSensitive);

		var filter = new FileTreeEntryFilter(
			(entry, relativePath) =>
			{
				bool isShown = entry.IsDirectory ? !relativePath.EndsWith("Scripts/Engine", StringComparison.Ordinal) : scripts.Matches(relativePath);
				return isShown ? FileTreeEntryVisibility.Shown : FileTreeEntryVisibility.Hidden;
			}
		);

		Assert.AreSequenceEqual(["Scripts/main.lua"], Walk(tree, honorsGitIgnore: false, filter));
		Assert.DoesNotContain(tree.PathOf("Scripts/Engine"), tree.ReadDirectories);
	}

	[TestMethod]
	public void EnumerateFiles_WithAnEntryFilter_ReadsTheAttributesOfTheListing()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile("shown.txt");
		tree.AddFile("secret.txt");
		tree.AddFile("system.sys");

		tree.SetAttributes("secret.txt", FileAttributes.Hidden);
		tree.SetAttributes("system.sys", FileAttributes.System);

		var filter = new FileTreeEntryFilter(
			(entry, _) =>
				(entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0
					? FileTreeEntryVisibility.Hidden
					: FileTreeEntryVisibility.Shown
		);

		Assert.AreSequenceEqual(["shown.txt"], Walk(tree, honorsGitIgnore: false, filter));
	}

	[TestMethod]
	public void EnumerateFiles_WithAnEntryFilter_LeavesOutDimmedEntriesAndEverythingBelowADimmedFolder()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile("a.cs");
		tree.AddFile("a.bak");
		tree.AddFile("ignored/b.cs");

		var filter = new FileTreeEntryFilter(
			(entry, _) => entry.Name is "a.bak" or "ignored" ? FileTreeEntryVisibility.Dimmed : FileTreeEntryVisibility.Shown
		);

		Assert.AreSequenceEqual(["a.cs"], Walk(tree, honorsGitIgnore: false, filter));
		Assert.DoesNotContain(tree.PathOf("ignored"), tree.ReadDirectories);
	}

	[TestMethod]
	public void EnumerateFiles_WithAnEntryFilter_JudgesAnEntryAfterTheGlobsAndTheIgnoreRules()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile(".gitignore", "*.log\n");
		tree.AddFile("a.cs");
		tree.AddFile("b.log");
		tree.AddFile("c.tmp");

		List<string> judged = [];

		var filter = new FileTreeEntryFilter(
			(entry, _) =>
			{
				judged.Add(entry.Name);
				return FileTreeEntryVisibility.Shown;
			}
		);

		Assert.AreSequenceEqual([".gitignore", "a.cs"], Walk(tree, honorsGitIgnore: true, filter, "*.tmp"));
		Assert.DoesNotContain("b.log", judged);
		Assert.DoesNotContain("c.tmp", judged);
	}

	[TestMethod]
	public void EnumerateFiles_WithGitIgnore_LeavesOutWhatTheFilesNameAndNeverReadsAnIgnoredFolder()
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
		Assert.DoesNotContain(tree.PathOf("node_modules"), tree.ReadDirectories);
		Assert.DoesNotContain(tree.PathOf("src/generated"), tree.ReadDirectories);
	}

	[TestMethod]
	public void EnumerateFiles_WithoutGitIgnore_ListsTheIgnoredFilesToo()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile(".gitignore", "node_modules/\n");
		tree.AddFile("node_modules/index.js");

		Assert.AreSequenceEqual([".gitignore", "node_modules/index.js"], Walk(tree, honorsGitIgnore: false));
	}

	[TestMethod]
	public void EnumerateFiles_TheGlobsAndTheGitIgnore_BothExclude()
	{
		var tree = new FakeFileTree(s_root);

		tree.AddFile(".gitignore", "*.log\n");
		tree.AddFile("a.log");
		tree.AddFile("b.tmp");
		tree.AddFile("c.cs");

		Assert.AreSequenceEqual([".gitignore", "c.cs"], Walk(tree, honorsGitIgnore: true, "*.tmp"));
	}

	[TestMethod]
	public void EnumerateFiles_AFolderThatThrowsWhileItIsRead_ContributesNoFiles()
	{
		var tree = new ThrowingTree(s_root);

		tree.AddFile("a.txt");
		tree.AddFile("bad/b.txt");
		tree.AddFile("good/c.txt");

		Assert.AreSequenceEqual(["a.txt", "good/c.txt"], Walk(tree, honorsGitIgnore: false));
	}

	[TestMethod]
	public void EnumerateFiles_ANullFileSystem_ThrowsBeforeTheEnumerationStarts()
	{
		var filter = new PathGlobFilter([], LocalPathComparisonPolicy.CaseSensitive);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			FileTreeWalker.EnumerateFiles(
				folderPath: s_root,
				rootFolderPath: s_root,
				filter,
				fileSystem: null!,
				gitIgnore: null,
				entryFilter: null,
				cancellationToken: CancellationToken.None
			)
		);
	}

	private sealed class ThrowingTree(string root) : IFileTreeFileSystem
	{
		private readonly FakeFileTree _inner = new(root);

		public string AddFile(string relativePath) => _inner.AddFile(relativePath);

		public IReadOnlyList<FileTreeEntry> ReadDirectory(string path) =>
			Path.GetFileName(path) == "bad" ? throw new UnauthorizedAccessException(path) : _inner.ReadDirectory(path);

		public FileAttributes GetAttributes(string path) => _inner.GetAttributes(path);

		public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

		public string GetPathOnDisk(string folderPath, string name) => _inner.GetPathOnDisk(folderPath, name);

		public string? ReadText(string path) => _inner.ReadText(path);
	}
}
