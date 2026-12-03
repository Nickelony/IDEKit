using System.IO;
using Nickelony.Testing;
using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers how the reloader of the sample follows a folder over a watcher error.</summary>
[STATestClass]
public sealed class SampleFileReloaderTests
{
	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task WatchFolder_AfterAWatcherError_ReloadsALaterChange()
	{
		using var directory = new TemporaryFolder("sample-");
		string path = Path.Combine(directory.Path, "watched.lua");
		File.WriteAllText(path, "one");

		FileWatcher? firstWatcher = null;
		Action<IFileWatcher, Exception?>? reportFailure = null;

		FileWatcher CreateWatcher(
			string folder,
			Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
			Action<IFileWatcher, Exception?> onFailed
		)
		{
			var watcher = new FileWatcher(
				rootFolderPath: folder,
				dispatchAsync,
				watchSpecifications: [new FileWatchSpecification("*", IncludeSubdirectories: true)],
				onWatcherFailed: onFailed
			);

			if (firstWatcher is null)
			{
				firstWatcher = watcher;
				reportFailure = onFailed;
			}

			return watcher;
		}

		await SampleTestHost.RunAsync(async () =>
		{
			var dispatcher = UiDispatcher.FromCurrent();
			var texts = new List<string>();

			await using var documents = new SampleDocuments(
				trashFolderPath: $"{directory.Path}.Trash",
				dispatcher,
				runOnUiThread: action => dispatcher.Post(action),
				watcherFactory: CreateWatcher
			);

			documents.DiskTextApplied += (_, e) => texts.Add(e.Text);

			await documents.OpenAsync(path);
			await documents.Reloader.WatchFolderAsync(directory.Path);

			await SampleTestHost.WaitUntilAsync(() => TryWrite(path, "two"), "The file could not be written.");
			await SampleTestHost.WaitUntilAsync(() => texts.Contains("two"), "The change before the error was not reloaded.");

			Assert.IsNotNull(firstWatcher);
			Assert.IsNotNull(reportFailure);

			reportFailure(firstWatcher, new IOException("Internal buffer overflow."));

			await SampleTestHost.WaitUntilAsync(() => TryWrite(path, "three"), "The file could not be written.");
			await SampleTestHost.WaitUntilAsync(() => texts.Contains("three"), "The change after the error was not reloaded.");
		});
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task WatchFolder_LeavesOutTheChangesOfTheIgnoredFolder()
	{
		using var directory = new TemporaryFolder("sample-");

		string ignoredFolder = Path.Combine(directory.Path, ".state");
		string ignored = Path.Combine(ignoredFolder, "tabs.json");
		string watched = Path.Combine(directory.Path, "watched.lua");

		Directory.CreateDirectory(ignoredFolder);
		File.WriteAllText(watched, "one");

		await SampleTestHost.RunAsync(async () =>
		{
			var dispatcher = UiDispatcher.FromCurrent();
			int changes = 0;

			await using var documents = new SampleDocuments(
				trashFolderPath: $"{directory.Path}.Trash",
				dispatcher,
				runOnUiThread: action => dispatcher.Post(action),
				ignoredFolderPath: LocalPath.Normalize(ignoredFolder)
			);

			documents.FilesChanged += (_, _) => changes++;

			await documents.Reloader.WatchFolderAsync(directory.Path);

			await SampleTestHost.WaitUntilAsync(() => TryWrite(ignored, "{}"), "The file of the ignored folder could not be written.");

			// The watcher reports a change within its debounce delay, which the wait outlasts several times over.
			await Task.Delay(1500);

			Assert.AreEqual(0, changes, "A change in the ignored folder raised FilesChanged.");

			await SampleTestHost.WaitUntilAsync(() => TryWrite(watched, "two"), "The watched file could not be written.");
			await SampleTestHost.WaitUntilAsync(() => changes > 0, "A change outside the ignored folder was not seen.");
		});
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task WatchFolder_WithALogger_PassesItToTheWatchers()
	{
		using var directory = new TemporaryFolder("sample-");
		using var logger = new RecordingLogger();

		await SampleTestHost.RunAsync(async () =>
		{
			var dispatcher = UiDispatcher.FromCurrent();

			await using var documents = new SampleDocuments(
				trashFolderPath: $"{directory.Path}.Trash",
				dispatcher,
				runOnUiThread: action => dispatcher.Post(action),
				logger: logger
			);

			await documents.Reloader.WatchFolderAsync(directory.Path);

			// The file watcher logs the start of each watch, so an entry shows the logger reached it.
			Assert.IsTrue(logger.Messages.Any(message => message.Contains("Started file watcher", StringComparison.Ordinal)));
		});
	}

	// The reloader can still hold the file open from the change before, and on Windows that refuses the write.
	private static bool TryWrite(string path, string text)
	{
		try
		{
			File.WriteAllText(path, text);
			return true;
		}
		catch (IOException)
		{
			return false;
		}
	}
}
