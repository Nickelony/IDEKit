using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Toolkit.FileWatching.Tests;

/// <summary>
/// Covers what a snapshot walk reads of a folder that a cloud-sync provider keeps on demand, in a process that sees
/// every placeholder as a reparse point.
/// </summary>
[TestClass]
[TestCategory(TestCategories.SyncedFolder)]
[OSCondition(OperatingSystems.Windows)]
public sealed class FileSnapshotWalkerSyncedFolderTests
{
	[TestMethod]
	public void Walk_ListsTheOnlineOnlyFilesOfTheSyncedFolderAndOpensNone()
	{
		using var synced = SyncedFolderTestHost.Enter();

		// A file that the provider keeps online only downloads when it is opened, so the walk covers a folder of such files, which it reads
		// from their metadata alone.
		string folder = synced.FindOnlineOnlyFolder() ?? "";

		if (folder.Length == 0)
			Assert.Inconclusive("The synced folder has no folder whose files are all online only.");

		string[] expected = [.. synced.ListFiles(folder).Select(LocalPath.Normalize).Order(StringComparer.Ordinal)];

		var walker = new FileSnapshotWalker(
			rootFolderPath: LocalPath.Normalize(folder),
			watchSpecifications: [new FileWatchSpecification("*", IncludeSubdirectories: true)],
			pathComparison: LocalPathComparisonPolicy.ForCurrentPlatform,
			logger: NullLogger.Instance
		);

		Dictionary<string, FileSnapshotEntry> snapshot = walker.Walk(CancellationToken.None);

		Assert.AreSequenceEqual(expected, snapshot.Keys.Order(StringComparer.Ordinal));
		Assert.IsTrue(snapshot.Values.All(entry => entry.ContentFingerprint == 0), "A file that is not opened has no fingerprint.");

		foreach (string path in expected)
			Assert.IsTrue(SyncedFolderTestHost.IsOnlineOnly(File.GetAttributes(path)), $"{path} is still online only after the walk.");
	}

	[TestMethod]
	public void TryCreateEntry_ForAnOnlineOnlyFileOfTheSyncedFolder_ReadsItsMetadataAndOpensNothing()
	{
		using var synced = SyncedFolderTestHost.Enter();

		string folder = synced.FindOnlineOnlyFolder() ?? "";

		if (folder.Length == 0)
			Assert.Inconclusive("The synced folder has no folder whose files are all online only.");

		string path = LocalPath.Normalize(synced.ListFiles(folder).Order(StringComparer.Ordinal).First());

		Assert.IsTrue(FileSnapshotWalker.TryCreateEntry(path, out FileSnapshotEntry entry));

		var info = new FileInfo(path);

		Assert.AreEqual(
			new FileSnapshotEntry(IsDirectory: false, LastWriteTimeUtcTicks: info.LastWriteTimeUtc.Ticks, Length: info.Length, ContentFingerprint: 0),
			entry
		);

		Assert.IsTrue(SyncedFolderTestHost.IsOnlineOnly(File.GetAttributes(path)), "The file is still online only.");
	}
}
