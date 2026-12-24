using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Undo;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// A document store, a coordinator and a history tracker over real editors, so a test opens documents in panes
/// and drives the undo of the recorders the way a host does.
/// </summary>
internal sealed class EditorUndoTestHost : IAsyncDisposable
{
	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = new TextFileFormat(TextEncoding.Utf8, HasBom: false, LineTerminatorStyle.Lf),
	};

	private readonly DocumentUri? _uri;
	private readonly List<Pane> _panes = [];

	/// <param name="text">
	/// The text of the document that <see cref="OpenAsync"/> opens by default, or <see langword="null"/> for none.
	/// </param>
	/// <param name="historyOptions">The options of every history, or <see langword="null"/> for the defaults.</param>
	internal EditorUndoTestHost(string? text = null, UndoHistoryOptions? historyOptions = null)
	{
		Files = new FakeInlineDocumentFileSystem(new LocalDocumentFileSystem());
		Store = new DocumentStore(Files);
		Coordinator = new DocumentViewCoordinator(Store, UiDispatcher.FromCurrent());
		Histories = new DocumentHistoryTracker(Coordinator, historyOptions);
		Clock = new FakeTimeProvider();

		if (text is not null)
			_uri = NewDocument(text);
	}

	internal FakeInlineDocumentFileSystem Files { get; }

	internal DocumentStore Store { get; }

	internal DocumentViewCoordinator Coordinator { get; }

	internal DocumentHistoryTracker Histories { get; }

	internal FakeTimeProvider Clock { get; }

	internal DocumentUri NewDocument(string text) => Store.CreateUntitled(text, s_openOptions).Snapshot!.DocumentUri;

	/// <summary>Shows a document in a new editor and starts a recorder for it.</summary>
	/// <param name="options">
	/// The options of the recorder, or <see langword="null"/> for the defaults; the clock is always the fake one.
	/// </param>
	/// <param name="uri">
	/// The document to show, or <see langword="null"/> for the one that the constructor created.
	/// </param>
	internal async Task<Pane> OpenAsync(EditorUndoRecorderOptions? options = null, DocumentUri? uri = null)
	{
		DocumentUri target = uri ?? _uri ?? throw new InvalidOperationException("The test host has no default document.");

		var editor = new TextEditor();
		var view = new EditorDocumentView($"view-{_panes.Count}", editor);

		DocumentViewCoordinatorOpenResult attached = await Coordinator.AttachViewAsync(target, view);

		Assert.AreEqual(
			DocumentViewCoordinatorOpenOutcome.Opened,
			attached.Outcome == DocumentViewCoordinatorOpenOutcome.AlreadyOpen ? DocumentViewCoordinatorOpenOutcome.Opened : attached.Outcome
		);

		return Add(editor, view, options, uri: target);
	}

	/// <summary>Opens a file from disk in a new editor and starts a recorder for it.</summary>
	internal async Task<Pane> OpenFileAsync(string path, EditorUndoRecorderOptions? options = null)
	{
		var editor = new TextEditor();
		var view = new EditorDocumentView($"view-{_panes.Count}", editor);

		DocumentViewCoordinatorOpenResult opened = await Coordinator.OpenWithViewAsync(path, view, s_openOptions);

		return Add(editor, view, options, uri: opened.Snapshot!.DocumentUri);
	}

	/// <summary>
	/// Closes the tab of a pane the way a host does: the recorder stops and the view leaves the document.
	/// </summary>
	internal void Close(Pane pane)
	{
		pane.Recorder.Dispose();
		Coordinator.DetachView(pane.View);
	}

	/// <summary>Publishes the typing of a pane and saves its document.</summary>
	internal async Task SaveAsync(Pane pane)
	{
		_ = await Coordinator.PublishPendingEditsAsync(pane.Uri);
		Assert.IsTrue(Store.TryGetSnapshot(pane.Uri, out DocumentSnapshot? current));

		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saved = await Coordinator.SaveAsync(
			new DocumentSaveRequest(current.Identity, current.OnDiskStamp)
		);

		Assert.IsTrue(saved.StoreResult?.Succeeded, "The document is saved.");
	}

	/// <summary>Renames the document of a pane, or saves it as another file, which leaves the old one behind.</summary>
	internal async Task MoveAsync(Pane pane, string newPath, bool isSaveAs)
	{
		Assert.IsTrue(Store.TryGetSnapshot((DocumentUri)pane.History.Key, out DocumentSnapshot? current));

		bool moved = isSaveAs
			? (await Coordinator.SaveAsAsync(new DocumentSaveAsRequest(current.Identity, current.OnDiskStamp, newPath))).StoreResult.Succeeded
			: (await Coordinator.RenameAsync(new DocumentRenameRequest(current.Identity, current.OnDiskStamp, newPath))).StoreResult.Succeeded;

		Assert.IsTrue(moved, "The document has its new name.");
	}

	/// <summary>
	/// Saves a document, closes its pane and has the store stop tracking it, as a host does that keeps no closed file.
	/// </summary>
	internal async Task SaveCloseAndReleaseAsync(Pane pane)
	{
		await SaveAsync(pane);
		Close(pane);

		Assert.IsTrue(Store.TryGetSnapshot(pane.Uri, out DocumentSnapshot? closed));

		_ = await Coordinator.CloseAsync(new DocumentCloseRequest(closed.Identity));
	}

	public async ValueTask DisposeAsync()
	{
		foreach (Pane pane in _panes)
			pane.Recorder.Dispose();

		Histories.Dispose();

		await Coordinator.DisposeAsync();
		await Store.DisposeAsync();
	}

	private Pane Add(TextEditor editor, EditorDocumentView view, EditorUndoRecorderOptions? options, DocumentUri uri)
	{
		var recorder = new EditorUndoRecorder(
			view,
			Histories,

			options: (options ?? EditorUndoRecorderOptions.Default) with
			{
				TimeProvider = Clock,
			}
		);

		var pane = new Pane(editor, view, recorder, uri);

		_panes.Add(pane);
		return pane;
	}

	internal sealed record Pane(TextEditor Editor, EditorDocumentView View, EditorUndoRecorder Recorder, DocumentUri Uri)
	{
		internal UndoHistory History => Recorder.History;
	}
}
