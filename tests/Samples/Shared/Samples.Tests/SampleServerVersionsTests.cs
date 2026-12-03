using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Editing;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Editing;

namespace Nickelony.Samples.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers how the sample tells an editor which of its texts a language server received, so the tokens of the server
/// follow the typing since.
/// </summary>
[STATestClass]
public sealed class SampleServerVersionsTests
{
	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of("a.lua");

	[TestMethod]
	public async Task Note_WhileTheEditorShowsTheReceivedText_RecordsTheTrackerVersionOfThatText()
	{
		await SampleTestHost.RunAsync(() =>
		{
			var editor = new TextEditor { Text = "print(1)" };

			using var changes = new EditorChangeTracker(editor.GetCodeEditor());
			var versions = new SampleEditorVersions(editor, changes.ChangeTracker);

			editor.Document.Insert(0, " ");
			versions.Note(storeVersion: 7, " print(1)");

			editor.Document.Insert(0, " ");

			Assert.AreEqual(1L, versions.Resolve(7));

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public async Task Note_AfterTheEditorMovedOn_RecordsNothing()
	{
		await SampleTestHost.RunAsync(() =>
		{
			var editor = new TextEditor { Text = "print(1)" };

			using var changes = new EditorChangeTracker(editor.GetCodeEditor());
			var versions = new SampleEditorVersions(editor, changes.ChangeTracker);

			editor.Document.Insert(0, " ");

			// A text of the same length and a text of another length are both texts that the editor does not show now.
			versions.Note(storeVersion: 7, "print(1) ");
			versions.Note(storeVersion: 8, "print(1)");

			Assert.IsNull(versions.Resolve(7));
			Assert.IsNull(versions.Resolve(8));

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public async Task Note_AfterMoreVersionsThanItKeeps_ForgetsTheOldestFirst()
	{
		await SampleTestHost.RunAsync(() =>
		{
			var editor = new TextEditor { Text = "print(1)" };

			using var changes = new EditorChangeTracker(editor.GetCodeEditor());
			var versions = new SampleEditorVersions(editor, changes.ChangeTracker);

			for (int storeVersion = 0; storeVersion < 70; storeVersion++)
				versions.Note(storeVersion, "print(1)");

			Assert.IsNull(versions.Resolve(0));
			Assert.IsNull(versions.Resolve(5));
			Assert.AreEqual(0L, versions.Resolve(6));
			Assert.AreEqual(0L, versions.Resolve(69));

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public async Task Note_ForgetsTheChangesBeforeTheOldestVersionItKeeps()
	{
		await SampleTestHost.RunAsync(() =>
		{
			var editor = new TextEditor { Text = "x" };

			using var changes = new EditorChangeTracker(editor.GetCodeEditor());
			var versions = new SampleEditorVersions(editor, changes.ChangeTracker);

			for (int storeVersion = 0; storeVersion < 100; storeVersion++)
			{
				editor.Document.Insert(0, "x");
				versions.Note(storeVersion, editor.Document.Text);
			}

			long oldest = versions.Resolve(36) ?? throw new InvalidOperationException("The oldest kept version is missing.");

			Assert.IsNull(versions.Resolve(35));
			Assert.IsFalse(changes.ChangeTracker.TryGetChangesSince(oldest - 1, out _));
			Assert.IsTrue(changes.ChangeTracker.TryGetChangesSince(oldest, out _));
			Assert.IsTrue(changes.ChangeTracker.TryGetChangesSince(versions.Resolve(99) ?? -1L, out _));

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public async Task TheInProcessTokenizer_ForgetsTheChangesOlderThanTheRetainedOnes()
	{
		await SampleTestHost.RunAsync(() =>
		{
			var editor = new TextEditor { Text = "x" };
			SampleTheme theme = SampleThemes.Catalog.GetThemeOrDefault("Light");

			using var tokens = new SampleSemanticTokens(editor, source: new FunctionSemanticTokensSource(), documentUri: s_documentUri, theme);

			ChangeTracker changes = tokens.Changes ?? throw new InvalidOperationException("The in-process tokenizer follows the changes.");

			for (int count = 0; count < 200; count++)
				editor.Document.Insert(0, "x");

			Assert.IsFalse(changes.TryGetChangesSince(0, out _));
			Assert.IsTrue(changes.TryGetChangesSince(changes.Version - 10, out _));

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public void Mirror_ForwardsEveryCallAndTellsTheWatchersTheTextOfEachVersion()
	{
		var versions = new SampleServerVersions();
		var server = new RecordingTarget();

		IDocumentSynchronizationTarget mirror = versions.Mirror(server);
		List<(long Version, string Text)> received = [];

		using IDisposable watch = versions.Watch(s_documentUri, (version, text) => received.Add((version, text)));

		mirror.OpenDocument(s_documentUri, "one", documentVersion: 1);

		mirror.UpdateDocument(s_documentUri, "two", documentVersion: 2);
		mirror.UpdateDocument(s_documentUri, "no version", documentVersion: null);

		mirror.MarkDocumentSaved(s_documentUri);
		mirror.CloseDocument(s_documentUri);

		Assert.AreSequenceEqual([(1L, "one"), (2L, "two")], received);
		Assert.AreSequenceEqual(["open one", "update two", "update no version", "save", "close"], server.Calls);
	}

	[TestMethod]
	public void Watch_StartsFromTheTextTheServerLastReceived()
	{
		var versions = new SampleServerVersions();

		IDocumentSynchronizationTarget mirror = versions.Mirror(new RecordingTarget());
		List<(long Version, string Text)> received = [];

		mirror.OpenDocument(s_documentUri, "one", documentVersion: 1);
		mirror.UpdateDocument(s_documentUri, "two", documentVersion: 2);

		using IDisposable watch = versions.Watch(s_documentUri, (version, text) => received.Add((version, text)));

		Assert.AreSequenceEqual([(2L, "two")], received);
	}

	[TestMethod]
	public void Watch_AfterTheDocumentClosed_StartsWithNothing()
	{
		var versions = new SampleServerVersions();

		IDocumentSynchronizationTarget mirror = versions.Mirror(new RecordingTarget());
		List<(long Version, string Text)> received = [];

		mirror.OpenDocument(s_documentUri, "one", documentVersion: 1);
		mirror.CloseDocument(s_documentUri);

		using IDisposable watch = versions.Watch(s_documentUri, (version, text) => received.Add((version, text)));

		Assert.IsEmpty(received);
	}

	[TestMethod]
	public void Watch_AfterItIsDisposed_ReceivesNothingMore()
	{
		var versions = new SampleServerVersions();

		IDocumentSynchronizationTarget mirror = versions.Mirror(new RecordingTarget());
		List<(long Version, string Text)> received = [];

		IDisposable watch = versions.Watch(s_documentUri, (version, text) => received.Add((version, text)));

		watch.Dispose();
		mirror.OpenDocument(s_documentUri, "one", documentVersion: 1);

		Assert.IsEmpty(received);
	}

	[TestMethod]
	public void Mirror_ForARename_TellsTheWatchersOfTheNewDocumentOnly()
	{
		DocumentUri renamed = TestDocumentUris.Of("b.lua");

		var versions = new SampleServerVersions();

		IDocumentSynchronizationTarget mirror = versions.Mirror(new RecordingTarget());
		List<(long Version, string Text)> oldDocument = [];

		List<(long Version, string Text)> newDocument = [];

		mirror.OpenDocument(s_documentUri, "one", documentVersion: 1);

		using IDisposable oldWatch = versions.Watch(s_documentUri, (version, text) => oldDocument.Add((version, text)));
		using IDisposable newWatch = versions.Watch(renamed, (version, text) => newDocument.Add((version, text)));

		oldDocument.Clear();

		mirror.RenameDocument(oldDocumentUri: s_documentUri, newDocumentUri: renamed, documentText: "two", documentVersion: 2);

		Assert.IsEmpty(oldDocument);
		Assert.AreSequenceEqual([(2L, "two")], newDocument);
	}

	private sealed class RecordingTarget : IDocumentSynchronizationTarget
	{
		internal List<string> Calls { get; } = [];

		public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) => Calls.Add($"open {documentText}");

		public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) => Calls.Add($"update {documentText}");

		public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null) =>
			Calls.Add($"rename {documentText}");

		public void CloseDocument(DocumentUri documentUri) => Calls.Add("close");

		public void MarkDocumentSaved(DocumentUri documentUri) => Calls.Add("save");
	}
}
