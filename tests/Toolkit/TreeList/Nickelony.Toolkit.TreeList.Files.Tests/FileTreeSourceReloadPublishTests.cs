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

	// A held answer waits at most this long, so the reads of the rows are a few plus one for each delay that the reload took. The bound follows
	// the time of the run, which keeps a starved thread pool from failing it, while a read for each of the 500 folders would need a reload of
	// 25 seconds to pass.
	private static readonly TimeSpan s_holdDelay = TimeSpan.FromMilliseconds(50.0);

	private const int PublishesBesidesTheDelays = 3;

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

		var reload = System.Diagnostics.Stopwatch.StartNew();

		host.Source.Refresh();

		await TestPolling.UntilOnCallerContextAsync(() => host.Controller.RowCount == expandedRows, TestPolling.DefaultTimeout, "The folders did not load again.");

		reload.Stop();

		double allowed = PublishesBesidesTheDelays + (reload.Elapsed / s_holdDelay);

		Assert.IsLessThanOrEqualTo(allowed, published, $"The reads of the rows for 500 folders in {reload.ElapsedMilliseconds} ms.");
		Assert.IsEmpty(host.Faults);
	}
}
