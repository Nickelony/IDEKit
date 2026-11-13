using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.FileSystem;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the drafts that keep unsaved typing across a crash, and the autosave that the settings turn on.</summary>
[STATestClass]
public sealed class SampleDraftsTests
{
	// The draft a crashed run left over the sample script, as the recorder wrote it. The test thread is an STA thread that the workbench is created
	// on, so the seed blocks instead of awaiting: a continuation would leave that thread.
	private static void SeedDraft(SampleFiles files, string content)
	{
		var documents = new DocumentStore(new LocalDocumentFileSystem());

		try
		{
			DocumentSnapshot opened = documents.OpenAsync(files.LuaPath).GetAwaiter().GetResult().Snapshot!;
			DocumentSnapshot typed = documents.Replace(new DocumentReplaceRequest(opened.Identity, content, opened.FileFormat)).Snapshot!;

			new DocumentDraftStore(files.DraftsFolderPath).WriteAsync(typed).GetAwaiter().GetResult();
		}
		finally
		{
			documents.DisposeAsync().AsTask().GetAwaiter().GetResult();
		}
	}

	[TestMethod]
	public async Task Start_ADraftOverTheFileAsItIs_ComesBackAsUnsavedText()
	{
		using var directory = new TemporaryDirectory("sample-");

		var files = new SampleFiles(directory.Path);
		string onDisk = File.ReadAllText(files.LuaPath);

		SeedDraft(files, "-- typed before the crash\n" + onDisk);

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SamplePane pane = workbench.Tabs.Panes.Find(files.LuaPath) ?? throw new AssertFailedException("The script is not open.");

				Assert.StartsWith("-- typed before the crash\n", pane.Editor.Text);
				Assert.IsTrue(pane.View.IsDirty);

				StringAssert.Contains(workbench.StatusBar.Message, "Restored unsaved changes of sample.lua");

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task Start_AFileChangedSinceTheDraft_KeepsTheFileAsItIs()
	{
		using var directory = new TemporaryDirectory("sample-");

		var files = new SampleFiles(directory.Path);

		SeedDraft(files, "-- typed before the crash\n");
		File.WriteAllText(files.LuaPath, "-- changed by another program\n");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SamplePane pane = workbench.Tabs.Panes.Find(files.LuaPath) ?? throw new AssertFailedException("The script is not open.");

				Assert.AreEqual("-- changed by another program\n", pane.Editor.Text);
				Assert.IsFalse(pane.View.IsDirty);

				StringAssert.Contains(workbench.StatusBar.Message, "kept the draft of sample.lua (FileChanged)");

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task Flush_WritesTheDraftOfATypedDocument_AndADisposeClearsIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		var files = new SampleFiles(directory.Path);

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await workbench.Tabs.OpenAsync(files.ReadmePath);

				pane.Editor.Text = "typed\n";

				await workbench.Drafts.FlushAsync();

				Assert.HasCount(1, Directory.GetFiles(files.DraftsFolderPath, "*.draft.json"));
			}
		);

		Assert.IsEmpty(Directory.GetFiles(files.DraftsFolderPath, "*.draft.json"));
	}

	[TestMethod]
	public async Task HandleFocusLost_WithTheSettingOn_SavesTheTypedFile()
	{
		using var directory = new TemporaryDirectory("sample-");

		var files = new SampleFiles(directory.Path);

		File.WriteAllText(files.SettingsPath, """{ "autosaveOnFocusLoss": true }""");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await workbench.Tabs.OpenAsync(files.ReadmePath);

				pane.Editor.Text = "typed\n";

				workbench.Autosave.HandleFocusLost();

				await SampleTestHost.WaitUntilAsync(() => File.ReadAllText(files.ReadmePath) == "typed\n", "The focus loss did not save the file.");

				Assert.IsFalse(pane.View.IsDirty);

				await SampleTestHost.WaitUntilAsync(() => workbench.StatusBar.Message.Contains("Autosaved README.md"), "The save was not announced.");
			}
		);
	}

	[TestMethod]
	public async Task HandleFocusLost_WithTheDefaultSettings_SavesNothing()
	{
		using var directory = new TemporaryDirectory("sample-");

		var files = new SampleFiles(directory.Path);
		string before = File.ReadAllText(files.ReadmePath);

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await workbench.Tabs.OpenAsync(files.ReadmePath);

				pane.Editor.Text = "typed\n";

				workbench.Autosave.HandleFocusLost();

				await Task.Delay(300);

				Assert.AreEqual(before, await File.ReadAllTextAsync(files.ReadmePath));
				Assert.IsTrue(pane.View.IsDirty);
			}
		);
	}
}
