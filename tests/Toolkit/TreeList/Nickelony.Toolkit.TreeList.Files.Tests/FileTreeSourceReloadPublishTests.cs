namespace Nickelony.Toolkit.TreeList.Files.Tests;

/// <summary>
/// Pins how often a tree list over a file source tells its view to read the rows when a reload expands every folder of a workspace, each
/// folder answering from its own read on a pool thread.
/// </summary>
[TestClass]
public sealed class FileTreeSourceReloadPublishTests
{
	private const int FolderCount = 500;
	private const int FilesPerFolder = 11;

	// The folders answer over a few tens of milliseconds, and an answer that waits for the others waits at most a short delay, so a handful of
	// reads covers the reload; one read for each folder is what it took before.
	private const int MaximumPublishes = 20;

	private static void Fill(FileTreeTestHost host)
	{
		for (int folder = 0; folder < FolderCount; folder++)
		{
			_ = host.Tree.AddFolder($"f{folder}");

			for (int file = 0; file < FilesPerFolder; file++)
				_ = host.Tree.AddFile($"f{folder}/a{file}.cs");
		}
	}

	[TestMethod]
	public async Task AReloadThatExpandsFiveHundredFolders_TellsTheViewAHandfulOfTimes()
	{
		using FileTreeTestHost host = new();

		Fill(host);
		host.Source.Refresh();

		await TestPolling.UntilOnCallerContextAsync(() => host.Controller.RowCount == FolderCount, TestPolling.DefaultTimeout, "The folders did not list.");

		for (int folder = 0; folder < FolderCount; folder++)
			await host.Controller.ExpandAsync(host.Tree.PathOf($"f{folder}"));

		const int expandedRows = FolderCount * (FilesPerFolder + 1);

		await TestPolling.UntilOnCallerContextAsync(() => host.Controller.RowCount == expandedRows, TestPolling.DefaultTimeout, "The folders did not expand.");

		// The workspace empties and fills again, so every expanded folder is a new node that the expand state of its path expands, and loads again.
		for (int folder = 0; folder < FolderCount; folder++)
			host.Tree.Delete(host.Tree.PathOf($"f{folder}"), onlyIfEmpty: false);

		host.Source.Refresh();

		await TestPolling.UntilOnCallerContextAsync(() => host.Controller.RowCount == 0, TestPolling.DefaultTimeout, "The folders did not leave.");

		Fill(host);

		int published = 0;

		host.Controller.StateChanged += (_, _) => published++;
		host.Source.Refresh();

		await TestPolling.UntilOnCallerContextAsync(() => host.Controller.RowCount == expandedRows, TestPolling.DefaultTimeout, "The folders did not load again.");

		// The last answer publishes at once, so no read waits on the delay.
		Assert.IsLessThanOrEqualTo(MaximumPublishes, published, "The reads of the rows for 500 folders.");
		Assert.IsEmpty(host.Faults);
	}
}
