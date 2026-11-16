namespace Nickelony.Toolkit.TreeList.Files.Tests;

/// <summary>Covers how a file tree follows the edits of a <c>.gitignore</c> file on the real disk.</summary>
[TestClass]
public sealed class FileTreeSourceGitIgnoreTests
{
	private static FileTreeSource CreateSource(string root)
	{
		return new(
			rootFolderPath: root,
			fileSystem: LocalFileTreeFileSystem.Instance,

			options: FileTreeSourceOptions.Default with
			{
				CompactFolders = false,
				CreateGitIgnore = () => new GitIgnoreFilter(root, LocalFileTreeFileSystem.Instance, LocalPathComparisonPolicy.ForCurrentPlatform),
			}
		);
	}

	private static string[] Names(FileTreeSource source) => [.. source.GetRoots().Select(item => item.Name)];

	private static void WriteFiles(string root, string gitIgnore)
	{
		File.WriteAllText(Path.Combine(root, ".gitignore"), gitIgnore);
		File.WriteAllText(Path.Combine(root, "a.cs"), "a");
		File.WriteAllText(Path.Combine(root, "build.log"), "log");
	}

	[TestMethod]
	public async Task HandleBatchAsync_OfAnEditedGitIgnoreFile_ReadsTheRulesAgainAndReloadsTheTree()
	{
		using TemporaryDirectory directory = new("treegitignore-");
		string root = LocalPath.Normalize(directory.Path);

		WriteFiles(root, gitIgnore: "");

		using FileTreeSource source = CreateSource(root);

		Assert.AreSequenceEqual([".gitignore", "a.cs", "build.log"], Names(source));

		File.WriteAllText(Path.Combine(root, ".gitignore"), "*.log\n");

		await source.HandleBatchAsync(
			new FileChangeBatch([new FileChange(Path.Combine(root, ".gitignore"), FileChangeKind.Changed)]),
			CancellationToken.None
		);

		Assert.AreSequenceEqual([".gitignore", "a.cs"], Names(source));
	}

	[TestMethod]
	public void Refresh_ReadsTheGitIgnoreFilesAgain()
	{
		using TemporaryDirectory directory = new("treegitignore-");
		string root = LocalPath.Normalize(directory.Path);

		WriteFiles(root, gitIgnore: "");

		using FileTreeSource source = CreateSource(root);

		Assert.AreSequenceEqual([".gitignore", "a.cs", "build.log"], Names(source));

		File.WriteAllText(Path.Combine(root, ".gitignore"), "*.log\n");
		source.Refresh();

		Assert.AreSequenceEqual([".gitignore", "a.cs"], Names(source));
	}

	[TestMethod]
	public async Task HandleBatchAsync_OfAFolderThatWasListed_ReloadsItWhenAGitIgnoreChanges()
	{
		using TemporaryDirectory directory = new("treegitignore-");

		string root = LocalPath.Normalize(directory.Path);
		string folder = Path.Combine(root, "sub");

		_ = Directory.CreateDirectory(folder);

		File.WriteAllText(Path.Combine(folder, "a.cs"), "a");
		File.WriteAllText(Path.Combine(folder, "b.log"), "log");

		using FileTreeSource source = CreateSource(root);

		FileTreeItem sub = Assert.ContainsSingle(source.GetRoots());
		IReadOnlyList<FileTreeItem> before = await source.GetChildrenAsync(sub, CancellationToken.None);

		Assert.AreSequenceEqual(["a.cs", "b.log"], [.. before.Select(item => item.Name)]);

		List<string> reloaded = [];
		source.ItemsChanged += (_, e) => reloaded.Add(e.Kind == TreeListChangeKind.Reset ? "<root>" : e.Key);

		File.WriteAllText(Path.Combine(root, ".gitignore"), "*.log\n");

		await source.HandleBatchAsync(
			new FileChangeBatch([new FileChange(Path.Combine(root, ".gitignore"), FileChangeKind.Created)]),
			CancellationToken.None
		);

		Assert.Contains(sub.FilePath, reloaded);

		IReadOnlyList<FileTreeItem> after = await source.GetChildrenAsync(sub, CancellationToken.None);

		Assert.AreSequenceEqual(["a.cs"], [.. after.Select(item => item.Name)]);
	}
}
