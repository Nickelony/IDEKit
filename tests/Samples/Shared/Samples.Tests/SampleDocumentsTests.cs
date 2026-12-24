using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Documents.Views.Avalonia;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Documents.Views.Wpf;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.Samples.Wpf.Tests;

#endif // AVALONIA

/// <summary>Covers the document store of the sample without a window: an edit to a file that no tab shows.</summary>
[STATestClass]
public sealed class SampleDocumentsTests
{
	[TestMethod]
	public async Task ApplyEdit_ToAFileThatNoTabShows_EditsSavesAndClosesIt()
	{
		using var directory = new TemporaryFolder("sample-");
		string path = Path.Combine(directory.Path, "closed.lua");
		File.WriteAllText(path, "local old = 1");

		await SampleTestHost.RunAsync(async () =>
		{
			var dispatcher = UiDispatcher.FromCurrent();
			await using var documents = new SampleDocuments($"{directory.Path}.Trash", dispatcher, action => dispatcher.Post(action));

			var edit = new WorkspaceEdit([
				new TextDocumentEdit(
					TestDocumentUris.Of(path),
					[new TextEdit(new TextPositionRange(new TextPosition(0, 6), new TextPosition(0, 9)), "new")]
				),
			]);

			Assert.AreEqual(1, await documents.ApplyEditAsync(edit));
			Assert.AreEqual("local new = 1", File.ReadAllText(path));
			Assert.IsFalse(documents.TryGetVersion(path, out _), "The saved document that no tab shows is not tracked after the edit.");
		});
	}

	// The save and the reload of the file watcher meet in the ordinary course, so a few rounds let them meet here.
	[TestMethod]
	public async Task ASaveInTheMomentOfAReload_WritesTheFile()
	{
		using var directory = new TemporaryFolder("sample-");
		string path = Path.Combine(directory.Path, "shown.lua");
		File.WriteAllText(path, "0");

		await SampleTestHost.RunAsync(async () =>
		{
			var dispatcher = UiDispatcher.FromCurrent();
			await using var documents = new SampleDocuments($"{directory.Path}.Trash", dispatcher, action => dispatcher.Post(action));
			var editor = new TextEditor();

			await documents.AttachAsync(path, new EditorDocumentView("view", editor));

			for (int round = 1; round <= 40; round++)
			{
				editor.Text = $"{round}";
				_ = await documents.Coordinator.PublishPendingEditsAsync(DocumentUri.FromLocalPath(path));

				Assert.IsTrue(documents.Coordinator.Documents.TryGetSnapshot(DocumentUri.FromLocalPath(path), out DocumentSnapshot? snapshot));
				Task reload = documents.Coordinator.ReloadAsync(new DocumentReloadRequest(snapshot.Identity));

				Assert.AreEqual(DocumentSaveOutcome.Saved, (await documents.SaveAsync(path))?.Outcome);
				await reload;
			}
		});
	}

	[TestMethod]
	public async Task Save_OfADocumentThatAViewShows_TellsTheMirroredServerThatTheFileWasWritten()
	{
		using var directory = new TemporaryFolder("sample-");
		string path = Path.Combine(directory.Path, "shown.lua");
		File.WriteAllText(path, "local old = 1");

		await SampleTestHost.RunAsync(async () =>
		{
			var dispatcher = UiDispatcher.FromCurrent();
			await using var documents = new SampleDocuments($"{directory.Path}.Trash", dispatcher, action => dispatcher.Post(action));
			var server = new RecordingServer();

			using var mirror = documents.SynchronizeServer(server, _ => true);

			var editor = new TextEditor();
			await documents.AttachAsync(path, new EditorDocumentView("view", editor));

			editor.Text = "local new = 1";

			Assert.AreEqual("local new = 1", await documents.SaveTextAsync(path));
			Assert.AreSequenceEqual(["open", "update", "save"], server.Calls);

			// A save that writes nothing, because no change followed, is not a save for the server.
			Assert.AreEqual("local new = 1", await documents.SaveTextAsync(path));
			Assert.AreSequenceEqual(["open", "update", "save"], server.Calls);
		});
	}

	[TestMethod]
	public async Task SaveAs_OfADocumentWhoseFileChangedOnDisk_WritesTheTextOfTheDocumentAndLeavesTheChangedFile()
	{
		using var directory = new TemporaryFolder("sample-");

		string path = Path.Combine(directory.Path, "shown.lua");
		string target = Path.Combine(directory.Path, "copy.lua");

		File.WriteAllText(path, "local old = 1");

		await SampleTestHost.RunAsync(async () =>
		{
			var dispatcher = UiDispatcher.FromCurrent();
			await using var documents = new SampleDocuments($"{directory.Path}.Trash", dispatcher, action => dispatcher.Post(action));

			var editor = new TextEditor();
			await documents.AttachAsync(path, new EditorDocumentView("view", editor));

			editor.Text = "local typed = 1";

			// The watcher of the sample has not seen the change yet, so the stamp the document tracks is stale.
			File.WriteAllText(path, "changed by another program");

			DocumentSaveAsResult? saved = await documents.SaveAsAsync(path, target);

			Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved?.Outcome);
			Assert.AreEqual("local typed = 1", File.ReadAllText(target));
			Assert.AreEqual("changed by another program", File.ReadAllText(path));
		});
	}

	[TestMethod]
	[DataRow("close")]
	[DataRow("reopen")]
	[DataRow("revert")]
	[DataRow("save in another encoding")]
	public async Task ACallInTheMomentOfAReloadOrASave_WaitsForIt(string call)
	{
		using var directory = new TemporaryFolder("sample-");
		string path = Path.Combine(directory.Path, "open.lua");

		// A reload or a save of a large file lasts long enough for a call to meet it.
		string text = new('-', 4_000_000);
		File.WriteAllText(path, text);

		await SampleTestHost.RunAsync(async () =>
		{
			var dispatcher = UiDispatcher.FromCurrent();
			await using var documents = new SampleDocuments($"{directory.Path}.Trash", dispatcher, action => dispatcher.Post(action));

			_ = await documents.OpenAsync(path);
			Assert.IsTrue(documents.Coordinator.Documents.TryGetSnapshot(DocumentUri.FromLocalPath(path), out DocumentSnapshot? snapshot));

			Task holder;

			if (call is "close" or "reopen")
			{
				// The reload brings a newer text, which these calls have nothing against.
				File.WriteAllText(path, $"{text}-");
				holder = ((IDocumentStore)documents.Coordinator.Documents).ReloadAsync(new DocumentReloadRequest(snapshot.Identity));
			}
			else
			{
				var typed = new DocumentReplaceRequest(snapshot.Identity, $"{text}+", snapshot.FileFormat);
				_ = await documents.Coordinator.ReplaceAsync(typed);
				holder = documents.SaveAsync(path);
			}

			switch (call)
			{
				case "close":
					await documents.CloseAsync(path);
					Assert.IsFalse(documents.TryGetVersion(path, out _), "The document is not tracked any more.");
					break;

				case "reopen":
					DocumentReloadResult? reopened = await documents.ReopenAsync(path, TextEncoding.Utf8);
					Assert.IsTrue(reopened is { Outcome: DocumentReloadOutcome.Reloaded or DocumentReloadOutcome.Unchanged }, $"{reopened?.Outcome}");
					break;

				case "revert":
					Assert.IsTrue(await documents.RevertAsync(path));
					break;

				default:
					TextFileFormat utf16 = snapshot.FileFormat with { Encoding = TextEncoding.Utf16LittleEndian, HasBom = true };
					DocumentSaveResult? saved = await documents.SaveAsync(path, utf16);
					Assert.AreEqual(DocumentSaveOutcome.Saved, saved?.Outcome);
					break;
			}

			await holder;
		});
	}

	[TestMethod]
	public async Task ApplyEdit_ToAFileThatATabShows_LeavesItTrackedAndUnsaved()
	{
		using var directory = new TemporaryFolder("sample-");
		string path = Path.Combine(directory.Path, "shown.lua");
		File.WriteAllText(path, "local old = 1");

		await SampleTestHost.RunAsync(async () =>
		{
			var dispatcher = UiDispatcher.FromCurrent();
			await using var documents = new SampleDocuments($"{directory.Path}.Trash", dispatcher, action => dispatcher.Post(action));

			await documents.AttachAsync(path, new EditorDocumentView("view", new TextEditor()));

			var edit = new WorkspaceEdit([
				new TextDocumentEdit(
					TestDocumentUris.Of(path),
					[new TextEdit(new TextPositionRange(new TextPosition(0, 6), new TextPosition(0, 9)), "new")]
				),
			]);

			Assert.AreEqual(1, await documents.ApplyEditAsync(edit));
			Assert.IsTrue(documents.TryGetVersion(path, out _));
			Assert.IsTrue(documents.IsDirty(path));
		});
	}

	/// <summary>A language server stand-in that records the kind of each call and ignores its arguments.</summary>
	private sealed class RecordingServer : IDocumentSynchronizationTarget
	{
		public List<string> Calls { get; } = [];

		public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) => Calls.Add("open");

		public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) => Calls.Add("update");

		public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null) =>
			Calls.Add("rename");

		public void CloseDocument(DocumentUri documentUri) => Calls.Add("close");

		public void MarkDocumentSaved(DocumentUri documentUri) => Calls.Add("save");
	}
}
