using Nickelony.Toolkit.FileWatching;

namespace Nickelony.Toolkit.QuickPick.Files.Tests;

/// <summary>
/// Covers how the list of files treats a symbolic link or a junction: the walk does not enter it, and a report
/// about it lists nothing.
/// </summary>
[TestClass]
public sealed class FileListTrackerLinkTests
{
	[TestMethod]
	public async Task EnsureStartedAsync_DoesNotEnterAFolderLinkAndListsTheFilesBehindItOnce()
	{
		using var host = new FileListTestHost();
		string target = host.Write("real/a.txt");

		if (!TestLinks.TryCreateFolderLink(host.PathOf("link"), Path.GetDirectoryName(target)!))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		FileListTracker tracker = host.CreateTracker();

		await tracker.EnsureStartedAsync(CancellationToken.None);

		Assert.AreEqual(target, Assert.ContainsSingle(FileListTestHost.PathsOf(tracker)));
	}

	[TestMethod]
	public async Task DeliverAsync_ACreatedLink_IsNotListed()
	{
		using var host = new FileListTestHost();

		string target = host.Write("real/a.txt");
		string link = host.PathOf("link");

		FileListTracker tracker = host.CreateTracker();

		await tracker.EnsureStartedAsync(CancellationToken.None);

		if (!TestLinks.TryCreateFolderLink(link, Path.GetDirectoryName(target)!))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		await host.DeliverAsync(new FileChange(link, FileChangeKind.Created));

		Assert.AreEqual(target, Assert.ContainsSingle(FileListTestHost.PathsOf(tracker)));
	}
}
