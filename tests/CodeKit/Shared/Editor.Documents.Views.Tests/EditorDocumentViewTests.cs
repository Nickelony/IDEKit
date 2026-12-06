using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;
#if AVALONIA
using AvaloniaEdit;

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;

namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class EditorDocumentViewTests
{
	// The view completes each call on the thread that owns the editor, which is the test thread, so the body has finished when the task returns.
	private static Task RunAsync(Func<Task> body) => body();

	private static readonly TextFileFormat s_format = new(TextEncoding.Utf8, HasBom: false, LineTerminatorStyle.Lf);

	private static DocumentSnapshot Snapshot(string text, long version = 0, DocumentKey? key = null)
	{
		return new DocumentSnapshot(
			DocumentKey: key ?? new DocumentKey(Guid.NewGuid()),
			DocumentUri: TestDocumentUris.Of("view-test.lua"),
			DisplayName: "view-test.lua",
			version,
			SavedVersion: version,
			IsDirty: false,
			Text: new StringTextSnapshot(text),
			FileFormat: s_format,
			OnDiskStamp: FileStamp.Missing
		);
	}

	[TestMethod]
	public async Task Open_PutsTheSnapshotTextInTheEditor_AndTypingInTheEditorIsPending()
	{
		await RunAsync(() =>
		{
			var editor = new TextEditor();
			var view = new EditorDocumentView("view", editor);

			Assert.AreEqual(DocumentViewOpenOutcome.Opened, view.OpenAsync(Snapshot("print(1)")).GetAwaiter().GetResult().Outcome);
			Assert.AreEqual("print(1)", editor.Text);
			Assert.IsFalse(view.HasPendingEdits);

			bool dirtyChanged = false;

			view.DirtyChanged += (_, _) => dirtyChanged = true;
			editor.Text = "print(2)";

			Assert.IsTrue(view.HasPendingEdits);
			Assert.IsTrue(dirtyChanged);

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public async Task TheOptionsConstructor_TakesThePublishDelay_SoTypingPublishesAtOnceWithAZeroDelay()
	{
		await RunAsync(() =>
		{
			var editor = new TextEditor();
			var view = new EditorDocumentView("view", editor, new DocumentTextViewOptions { PublishDebounceDelay = TimeSpan.Zero });

			int publications = 0;

			view.ApplyRequested += (_, _) => publications++;
			view.OpenAsync(Snapshot("print(1)")).GetAwaiter().GetResult();

			editor.Text = "print(2)";

			Assert.AreEqual(1, publications);

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public void TheOptionsConstructor_RejectsNullArguments()
	{
		var editor = new TextEditor();

		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorDocumentView("view", editor, options: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorDocumentView("view", null!, DocumentTextViewOptions.Default));
	}

	[TestMethod]
	public async Task TypingInTheEditor_OfAViewWithTheDefaultPublishDelay_RaisesEditedButAdoptingASnapshotDoesNot()
	{
		await RunAsync(() =>
		{
			var editor = new TextEditor();
			var view = new EditorDocumentView("view", editor);

			int edits = 0;

			view.Edited += (_, _) => edits++;

			DocumentSnapshot opened = Snapshot("print(1)");
			view.OpenAsync(opened).GetAwaiter().GetResult();

			view.RefreshAsync(Snapshot("print(2)", 1, opened.DocumentKey)).GetAwaiter().GetResult();

			Assert.AreEqual("print(2)", editor.Text);
			Assert.AreEqual(0, edits);

			editor.Text = "print(3)";

			Assert.AreEqual(1, edits);

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public async Task Refresh_ReplacesOnlyTheChangedText_SoTheCaretStays()
	{
		await RunAsync(() =>
		{
			var editor = new TextEditor();
			var view = new EditorDocumentView("view", editor);

			DocumentSnapshot opened = Snapshot("print(1)\nprint(2)");
			view.OpenAsync(opened).GetAwaiter().GetResult();
			editor.CaretOffset = 3;

			DocumentViewRefreshResult refreshed = view.RefreshAsync(Snapshot("print(1)\nprint(3)", 1, opened.DocumentKey)).GetAwaiter().GetResult();

			Assert.AreEqual(DocumentViewRefreshOutcome.Refreshed, refreshed.Outcome);
			Assert.AreEqual("print(1)\nprint(3)", editor.Text);
			Assert.AreEqual(3, editor.CaretOffset);

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public async Task AcknowledgeApply_OfAPublicationThatAChangeOfAnotherLineOvertook_KeepsTheCaretWhereTheTypingPutIt()
	{
		await RunAsync(() =>
		{
			var editor = new TextEditor();
			var view = new EditorDocumentView("view", editor);

			DocumentSnapshot opened = Snapshot("one\ntwo\nthree\n");
			view.OpenAsync(opened).GetAwaiter().GetResult();
			List<DocumentReplaceRequest> published = [];
			view.ApplyRequested += (_, e) => published.Add(e.Request);

			editor.Document.Replace(8, 5, "THREE!");
			editor.CaretOffset = 14;
			view.PublishPendingEditsAsync().GetAwaiter().GetResult();

			DocumentSnapshot other = Snapshot("first\ntwo\nthree\n", 1, opened.DocumentKey);

			view.AcknowledgeApplyAsync(new DocumentMutationResult(DocumentMutationOutcome.StaleVersion, published[0].Identity, other))
				.GetAwaiter()
				.GetResult();

			// The other change lies before the caret, so the caret moves with the text it follows.
			Assert.AreEqual("first\ntwo\nTHREE!\n", editor.Text);
			Assert.AreEqual(16, editor.CaretOffset);
			Assert.AreEqual("first\ntwo\nTHREE!\n", published[1].Content);

			return Task.CompletedTask;
		});
	}

	[TestMethod]
	public async Task DeleteLease_MakesTheEditorReadOnlyUntilItIsReleased()
	{
		await RunAsync(() =>
		{
			var editor = new TextEditor();
			var view = new EditorDocumentView("view", editor);

			view.OpenAsync(Snapshot("print(1)")).GetAwaiter().GetResult();

			Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Acquired, view.AcquireDeleteLeaseAsync().GetAwaiter().GetResult().Outcome);
			Assert.IsTrue(editor.IsReadOnly);

			Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Released, view.ReleaseDeleteLeaseAsync().GetAwaiter().GetResult().Outcome);
			Assert.IsFalse(editor.IsReadOnly);

			return Task.CompletedTask;
		});
	}
}
