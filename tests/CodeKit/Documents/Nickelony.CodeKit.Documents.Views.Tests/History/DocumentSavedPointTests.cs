using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Covers what a document history says about the file when a person or another flow goes on while the file is written.
/// </summary>
[TestClass]
public sealed class DocumentSavedPointTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task TypingThatTheViewHoldsBackDuringASave_IsUnsaved(bool isSaveAs)
	{
		var files = new GatedDocumentFileSystem(new LocalDocumentFileSystem());
		await using var host = new CoordinatorTestHost(fileSystem: files);
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		DocumentSnapshot edited = await ReplaceAsync(host, history, opened, "first");

		Task save = isSaveAs
			? host.Coordinator.SaveAsAsync(
				new DocumentSaveAsRequest(edited.Identity, edited.OnDiskStamp, Path.Combine(host.FolderPath, "copy.txt")),
				TestContext.CancellationToken
			)
			: SaveAsync(host, edited);

		await files.WriteEntered.WaitAsync(s_timeout, TestContext.CancellationToken);

		history.Record(UndoEntryFactory.Create("second", () => { }, () => { }));
		host.View.HasPendingEdits = true;

		files.ReleaseWrite();
		await save;

		Assert.IsTrue(history.IsDirty, "The file holds \"first\" alone.");
	}

	[TestMethod]
	public async Task ATextThatWasPublishedDuringASave_IsUnsaved_AndSoIsTheTextBefore()
	{
		var files = new GatedDocumentFileSystem(new LocalDocumentFileSystem());
		await using var host = new CoordinatorTestHost(fileSystem: files);
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		history.Record(histories.CreateTextEntry(history, "first", beforeText: "initial", afterText: "first"));
		DocumentSnapshot edited = await ReplaceAsync(host, opened, "first");

		Task save = SaveAsync(host, edited);
		await files.WriteEntered.WaitAsync(s_timeout, TestContext.CancellationToken);

		history.Record(histories.CreateTextEntry(history, "second", beforeText: "first", afterText: "second"));
		_ = await ReplaceAsync(host, edited, "second");

		files.ReleaseWrite();
		await save;

		Assert.IsTrue(history.IsDirty);

		_ = await history.UndoAsync(TestContext.CancellationToken);
		_ = await history.UndoAsync(TestContext.CancellationToken);

		Assert.IsTrue(host.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual("initial", current.Content);
		Assert.AreEqual("first", await File.ReadAllTextAsync(host.DocumentPath, TestContext.CancellationToken));
		Assert.IsTrue(history.IsDirty, "The file does not hold the text that it held before the save.");
	}

	/// <param name="isDuringTheLook">
	/// Whether the text is replaced while the tracker compares the store and the views, and not before.
	/// </param>
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ATextThatIsReplacedAroundTheNoticeOfTheSave_IsUnsaved(bool isDuringTheLook)
	{
		await using var host = new CoordinatorTestHost();
		UndoHistory? history = null;

		host.Coordinator.AttachedDocumentChanged += (_, change) =>
		{
			if (change.Kind != AttachedDocumentChangeKind.Saved)
				return;

			if (isDuringTheLook)
				host.View.OnStateProbe = Replace;
			else
				Replace();

			void Replace()
			{
				host.View.OnStateProbe = null;
				history!.Record(UndoEntryFactory.Create("second", () => { }, () => { }));

				_ = host.Store.Replace(new DocumentReplaceRequest(change.Snapshot.Identity, "second", change.Snapshot.FileFormat));
			}
		};

		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		history = histories.GetOrCreateHistory(opened.DocumentUri);

		_ = await SaveAsync(host, await ReplaceAsync(host, history, opened, "first"));

		Assert.IsTrue(history.IsDirty, "The file holds \"first\" alone.");
	}

	[TestMethod]
	public async Task AReload_IsTheSavedPoint_AlsoWhenAnotherOperationEndsBeforeTheViewFollows()
	{
		CoordinatorTestHost? host = null;
		bool isWritten = false;

		await using CoordinatorTestHost created = host = new CoordinatorTestHost(customDispatch: async action =>
		{
			if (isWritten && host!.Store.GetSnapshots()[0].Content == "outside")
			{
				isWritten = false;
				await EndAnotherOperationAsync(host);
			}

			action();
		});

		using var histories = new DocumentHistoryTracker(host.Coordinator);
		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		host.View.OnRefresh = () => history.Record(UndoEntryFactory.Create("reload", () => { }, () => { }));

		await File.WriteAllTextAsync(host.DocumentPath, "outside", TestContext.CancellationToken);
		isWritten = true;

		_ = await host.Coordinator.ReloadAsync(new DocumentReloadRequest(opened.Identity), TestContext.CancellationToken);

		Assert.IsFalse(isWritten);
		Assert.AreEqual("reload", history.NextUndo?.Description);
		Assert.IsFalse(history.IsDirty);

		_ = await history.UndoAsync(TestContext.CancellationToken);
		Assert.IsTrue(history.IsDirty, "The file holds the text of the other program.");
	}

	// Another writer puts the text of the file back, which makes the document clean before the view shows it.
	[TestMethod]
	public async Task ATextOfTheFileThatAViewDoesNotShowYet_IsNoSavedPoint()
	{
		CoordinatorTestHost? host = null;
		bool isEdited = false;

		await using CoordinatorTestHost created = host = new CoordinatorTestHost(customDispatch: async action =>
		{
			if (isEdited && !host!.Store.GetSnapshots()[0].IsDirty)
			{
				isEdited = false;
				await EndAnotherOperationAsync(host);
			}

			action();
		});

		using var histories = new DocumentHistoryTracker(host.Coordinator);
		var view = new RecordingWindowView("editor", host.Dispatcher);

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;

		view.Join(histories);

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		DocumentSnapshot edited = await ReplaceAsync(host, opened, "edited");
		isEdited = true;

		_ = await host.Coordinator.DiscardAsync(new DocumentDiscardRequest(edited.Identity), TestContext.CancellationToken);

		Assert.IsFalse(isEdited);
		Assert.AreEqual("initial", view.Text);
		Assert.IsFalse(history.IsDirty, "The view shows the text of the file now.");

		UndoResult undone = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("edited", view.Text);
		Assert.IsTrue(history.IsDirty, "The file holds \"initial\".");
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task TypingThatAViewHoldsBackDuringARename_LeavesThePointBeforeIt(bool isSaveAs)
	{
		using var window = new DedicatedThreadDispatcher("window");
		await using var host = new CoordinatorTestHost(customDispatch: action => window.InvokeAsync(action));
		using var histories = new DocumentHistoryTracker(host.Coordinator);
		var view = new RecordingWindowView("editor", window, publishDebounceDelay: TimeSpan.FromHours(1));

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;

		window.Invoke(() =>
		{
			view.Join(histories);
			view.Type("typed");
		});

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		string newPath = Path.Combine(host.FolderPath, "moved.txt");

		_ = isSaveAs
			? (object)await host.Coordinator.SaveAsAsync(
				new DocumentSaveAsRequest(opened.Identity, opened.OnDiskStamp, newPath),
				TestContext.CancellationToken
			)
			: await host.Coordinator.RenameAsync(
				new DocumentRenameRequest(opened.Identity, opened.OnDiskStamp, newPath),
				TestContext.CancellationToken
			);

		Assert.AreEqual("initial", await File.ReadAllTextAsync(newPath, TestContext.CancellationToken));
		Assert.IsTrue(history.IsDirty, "The typing is in no file.");

		UndoResult undone = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("initial", view.Text);
		Assert.IsFalse(history.IsDirty, "The file holds the text under its new name.");
	}

	[TestMethod]
	public async Task TheUndoOfTheFirstLineInAnEmptyFile_LeavesTheDocumentClean()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);
		var view = new RecordingWindowView("editor", host.Dispatcher);

		await File.WriteAllTextAsync(host.DocumentPath, string.Empty, TestContext.CancellationToken);

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;

		view.Join(histories);
		view.Type("text\n");

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		UndoResult undone = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.IsTrue(host.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual(string.Empty, current.Content);
		Assert.IsFalse(current.IsDirty);
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task ASaveOfADocumentWithoutChanges_BringsALostPointBack()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);
		List<AttachedDocumentChangeKind> changes = [];

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		history.RecordBarrier("a purge");
		Assert.IsTrue(history.IsDirty);

		host.Coordinator.AttachedDocumentChanged += (_, change) => changes.Add(change.Kind);
		_ = await SaveAsync(host, opened);

		Assert.IsFalse(history.IsDirty);
		Assert.IsEmpty(changes, "The save wrote nothing, so the event does not report one.");
	}

	[TestMethod]
	public async Task AnUndoDuringASave_IsUnsaved()
	{
		var files = new GatedDocumentFileSystem(new LocalDocumentFileSystem());
		await using var host = new CoordinatorTestHost(fileSystem: files);
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		history.Record(histories.CreateTextEntry(history, "first", beforeText: "initial", afterText: "first"));
		DocumentSnapshot edited = await ReplaceAsync(host, opened, "first");

		Task save = SaveAsync(host, edited);
		await files.WriteEntered.WaitAsync(s_timeout, TestContext.CancellationToken);

		UndoResult undone = await history.UndoAsync(TestContext.CancellationToken);
		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);

		files.ReleaseWrite();
		await save;

		Assert.AreEqual("first", await File.ReadAllTextAsync(host.DocumentPath, TestContext.CancellationToken));
		Assert.IsTrue(history.IsDirty, "The document holds \"initial\" again, and the file does not.");
	}

	[TestMethod]
	public async Task ADocumentThatOpensWithUnsavedText_HasNoSavedPoint()
	{
		await using var host = new CoordinatorTestHost();
		DocumentSnapshot opened = await host.OpenViewAsync();
		_ = await ReplaceAsync(host, opened, "unsaved");

		using var histories = new DocumentHistoryTracker(host.Coordinator);

		Assert.IsTrue(histories.GetOrCreateHistory(opened.DocumentUri).IsDirty);
	}

	[TestMethod]
	public async Task AViewThatCannotBeAsked_LosesTheSavedPoint()
	{
		await using var host = new CoordinatorTestHost();
		List<Exception> faults = [];
		using var histories = new DocumentHistoryTracker(host.Coordinator, reportFault: faults.Add);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		DocumentSnapshot edited = await ReplaceAsync(host, history, opened, "first");

		host.View.OnRefresh = () => host.View.ThrowOnStateProbe = true;

		_ = await SaveAsync(host, edited);

		Assert.IsTrue(history.IsDirty);
		Assert.IsNotEmpty(faults);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AViewInAnotherWindow_IsAskedOnItsOwnThread(bool isTyping)
	{
		using var coordinatorThread = new DedicatedThreadDispatcher("coordinator");
		using var window = new DedicatedThreadDispatcher("window");

		var files = new GatedDocumentFileSystem(new LocalDocumentFileSystem());
		await using var host = new CoordinatorTestHost(fileSystem: files, customDispatch: action => coordinatorThread.InvokeAsync(action));
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		var view = new GatedWindowView("window", window);
		_ = await host.Coordinator.AttachViewAsync(opened.DocumentUri, view, TestContext.CancellationToken);

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		DocumentSnapshot edited = await ReplaceAsync(host, history, opened, "first");

		Task save = SaveAsync(host, edited);
		await files.WriteEntered.WaitAsync(s_timeout, TestContext.CancellationToken);

		if (isTyping)
			view.Type("typed");

		files.ReleaseWrite();
		await save;

		// The answer of the window comes later, and the history is held until then.
		await TestPolling.WaitForAsync(
			() => Task.FromResult(IsFree(history)),
			isSatisfied: isFree => isFree,
			s_timeout,
			failureMessage: "The window did not answer.",
			describeLastResult: _ => $"The history has unsaved changes: {history.IsDirty}."
		);

		Assert.AreEqual(isTyping, history.IsDirty);

		int windowThread = window.Invoke(() => Environment.CurrentManagedThreadId);
		Assert.IsTrue(view.Touches.Where(touch => touch.What == nameof(IDocumentView.HasPendingEdits)).All(touch => touch.ThreadId == windowThread));
	}

	/// <summary>Runs a call that changes nothing, which raises what the operation before it queued.</summary>
	private static Task EndAnotherOperationAsync(CoordinatorTestHost host) =>
		host.Coordinator.PublishPendingEditsAsync(host.Store.GetSnapshots()[0].DocumentUri);

	private Task<DocumentViewCoordinatorDocumentResult<DocumentSaveResult>> SaveAsync(CoordinatorTestHost host, DocumentSnapshot snapshot) =>
		host.Coordinator.SaveAsync(new DocumentSaveRequest(snapshot.Identity, snapshot.OnDiskStamp), TestContext.CancellationToken);

	/// <summary>Records an edit that a person published.</summary>
	private Task<DocumentSnapshot> ReplaceAsync(CoordinatorTestHost host, UndoHistory history, DocumentSnapshot snapshot, string text)
	{
		history.Record(UndoEntryFactory.Create(text, () => { }, () => { }));
		return ReplaceAsync(host, snapshot, text);
	}

	private async Task<DocumentSnapshot> ReplaceAsync(CoordinatorTestHost host, DocumentSnapshot snapshot, string text)
	{
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat),
			TestContext.CancellationToken
		);

		return replaced.StoreResult!.Snapshot!;
	}

	private static bool IsFree(UndoHistory history)
	{
		if (!history.TryBeginGroup("look", UndoPlaces.Everything, out UndoGroup? group, out _))
			return false;

		group.Dispose();
		return true;
	}
}
