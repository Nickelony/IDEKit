using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.QuickPick.Files.Tests;

/// <summary>
/// Covers the list of files of a folder that a cloud-sync provider keeps on demand, in a process that sees
/// every placeholder as a reparse point.
/// </summary>
[TestClass]
[TestCategory(TestCategories.SyncedFolder)]
[OSCondition(OperatingSystems.Windows)]
public sealed class FileListTrackerSyncedFolderTests
{
	[TestMethod]
	public async Task EnsureStartedAsync_ListsEveryFileOfTheSyncedFolder()
	{
		using var synced = SyncedFolderTestHost.Enter();
		using var host = new FileListTestHost();

		string[] expected = [.. synced.ListFiles(synced.Root).Select(LocalPath.Normalize).Order(StringComparer.Ordinal)];

		FileListTracker tracker = host.CreateTracker(rootFolderPaths: [LocalPath.Normalize(synced.Root)]);

		await tracker.EnsureStartedAsync(CancellationToken.None);

		Assert.IsNotEmpty(expected);
		Assert.AreSequenceEqual(expected, FileListTestHost.PathsOf(tracker).Order(StringComparer.Ordinal));
	}

	[TestMethod]
	public async Task DeliverAsync_ACreatedFileOfTheSyncedFolder_StaysListed()
	{
		using var synced = SyncedFolderTestHost.Enter();
		using var host = new FileListTestHost();

		string root = LocalPath.Normalize(synced.Root);

		FileListTracker tracker = host.CreateTracker(rootFolderPaths: [root]);

		await tracker.EnsureStartedAsync(CancellationToken.None);

		string path = FileListTestHost.PathsOf(tracker).Order(StringComparer.Ordinal).First();
		int count = FileListTestHost.PathsOf(tracker).Length;

		await host.DeliverAsync(root, new FileChange(path, FileChangeKind.Created));

		Assert.AreEqual(count, FileListTestHost.PathsOf(tracker).Length, "The report reads the entry again, finds no link and keeps it listed.");
		Assert.Contains(path, FileListTestHost.PathsOf(tracker));
	}
}
