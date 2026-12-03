using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration.Tests;

/// <summary>
/// Covers what the local disk lists of a folder that a cloud-sync provider keeps on demand, in a process that sees
/// every placeholder as a reparse point.
/// </summary>
[TestClass]
[TestCategory(TestCategories.SyncedFolder)]
[OSCondition(OperatingSystems.Windows)]
public sealed class LocalFileTreeFileSystemSyncedFolderTests
{
	[TestMethod]
	public void ReadDirectory_ListsEveryEntryOfTheSyncedFolder()
	{
		using var synced = SyncedFolderTestHost.Enter();

		string[] expected = [.. Directory.EnumerateFileSystemEntries(synced.Root).Order(StringComparer.Ordinal)];

		IReadOnlyList<FileTreeEntry> entries = LocalFileTreeFileSystem.Instance.ReadDirectory(synced.Root);

		Assert.IsNotEmpty(expected);
		Assert.AreSequenceEqual(expected, entries.Select(entry => entry.FilePath).Order(StringComparer.Ordinal));
	}

	[TestMethod]
	public void EnumerateFiles_ListsEveryFileBelowTheSyncedFolder()
	{
		using var synced = SyncedFolderTestHost.Enter();

		string root = LocalPath.Normalize(synced.Root);
		var filter = new PathGlobFilter([], LocalPathComparisonPolicy.ForCurrentPlatform);

		string[] listed =
		[
			.. FileTreeWalker.EnumerateFiles(folderPath: root, root, filter, cancellationToken: CancellationToken.None).Order(StringComparer.Ordinal),
		];

		string[] expected = [.. synced.ListFiles(root).Select(LocalPath.Normalize).Order(StringComparer.Ordinal)];

		Assert.IsNotEmpty(expected);
		Assert.AreSequenceEqual(expected, listed);
	}

	[TestMethod]
	public void GetAttributes_OfASyncedEntry_ReportsNoLink()
	{
		using var synced = SyncedFolderTestHost.Enter();

		foreach ((string path, FileAttributes attributes) in synced.ListEntries(synced.Root).Take(50))
		{
			Assert.IsTrue(attributes.HasFlag(FileAttributes.ReparsePoint), $"The expose mode marks {path} with the reparse-point attribute.");
			Assert.IsFalse(LocalFileTreeFileSystem.Instance.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint), $"{path} is no link.");
		}
	}
}
