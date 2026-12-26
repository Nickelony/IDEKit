using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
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
	[DataRow("", "text\n")]
	[DataRow("one\n", "one\ntwo\r\n")]
	public async Task TheUndoOfTypingThatChangesTheLineTerminators_LeavesTheDocumentClean(string fileText, string typedText)
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);
		var view = new RecordingWindowView("editor", host.Dispatcher);

		await File.WriteAllTextAsync(host.DocumentPath, fileText, TestContext.CancellationToken);

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;

		view.Join(histories);
		view.Type(typedText);

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		UndoResult undone = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.IsTrue(host.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual(fileText, current.Content);
		Assert.IsFalse(current.IsDirty);
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task TheUndoOfTypingAfterAnEditThatWroteTheFirstLine_LeavesTheDocumentClean()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);
		var view = new RecordingWindowView("editor", host.Dispatcher);

		await File.WriteAllTextAsync(host.DocumentPath, string.Empty, TestContext.CancellationToken);

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;

		view.Join(histories);

		var applier = new WorkspaceEditApplier(host.Coordinator, new WorkspaceEditApplierOptions { Histories = histories, UndoDescription = "Agent edit" });
		var firstLine = new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), "one\n");

		_ = await applier.ApplyAsync(new WorkspaceEdit([new TextDocumentEdit(opened.DocumentUri, [firstLine])]), TestContext.CancellationToken);

		Assert.IsTrue(host.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? edited));
		Assert.AreEqual("one\n", edited.Content);
		_ = await SaveAsync(host, edited);

		view.Type("one\ntwo\n");

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		UndoResult undone = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.IsTrue(host.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual("one\n", current.Content);
		Assert.IsFalse(history.IsDirty);
		Assert.IsFalse(current.IsDirty, "The file holds the same text.");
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

		// The answer of the window comes later, and nothing tells when the point is lost.
		if (isTyping)
			await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.CancellationToken);
		else
			await WaitForAPointAsync(history);

		Assert.AreEqual(isTyping, history.IsDirty);

		int windowThread = window.Invoke(() => Environment.CurrentManagedThreadId);
		Assert.IsTrue(view.Touches.Where(touch => touch.What == nameof(IDocumentView.HasPendingEdits)).All(touch => touch.ThreadId == windowThread));
	}

	[TestMethod]
	[DataRow("nothing")]
	[DataRow("step of the text")]
	[DataRow("other text")]
	public async Task WhileAnotherWindowIsAskedAfterASave_TheHistoryIsFree(string meanwhile)
	{
		using var coordinatorThread = new DedicatedThreadDispatcher("coordinator");
		using var window = new DedicatedThreadDispatcher("window");
		using var isReleased = new ManualResetEventSlim();

		await using var host = new CoordinatorTestHost(customDispatch: action => coordinatorThread.InvokeAsync(action));

		// The window is busy from the notice of the save on, which this handler hears before the tracker.
		host.Coordinator.AttachedDocumentChanged += (_, change) =>
		{
			if (change.Kind == AttachedDocumentChangeKind.Saved)
				window.Post(() => isReleased.Wait(s_timeout));
		};

		using var histories = new DocumentHistoryTracker(host.Coordinator);
		DocumentSnapshot opened = await host.OpenViewAsync();
		_ = await host.Coordinator.AttachViewAsync(opened.DocumentUri, new GatedWindowView("window", window), TestContext.CancellationToken);

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		DocumentSnapshot edited = await ReplaceAsync(host, history, opened, "first");
		_ = await SaveAsync(host, edited);

		Assert.IsTrue(history.IsDirty, "The window did not answer yet.");
		Assert.IsTrue(IsFree(history), "An edit right after the save is refused.");

		if (meanwhile != "nothing")
			history.Record(UndoEntryFactory.Create(meanwhile, () => { }, () => { }));

		if (meanwhile == "other text")
			Assert.IsTrue(host.Store.Replace(new DocumentReplaceRequest(edited.Identity, "second", edited.FileFormat)).Applied);

		isReleased.Set();

		if (meanwhile == "other text")
			await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.CancellationToken);
		else
			await WaitForAPointAsync(history);

		Assert.AreEqual(meanwhile == "other text", history.IsDirty);
	}

	[TestMethod]
	public async Task ADocumentThatOpensInsideAnUndoOfIt_HasNoSavedPoint()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		UndoHistory history = histories.GetOrCreateHistory(DocumentUri.FromLocalPath(host.DocumentPath));
		UndoHistory other = histories.GetOrCreateHistory(DocumentUri.FromLocalPath(Path.Combine(host.FolderPath, "other.txt")));
		await File.WriteAllTextAsync(Path.Combine(host.FolderPath, "other.txt"), "other", TestContext.CancellationToken);

		history.Record(new OpeningEntry(async () =>
		{
			DocumentSnapshot opened = await host.OpenViewAsync();
			_ = await ReplaceAsync(host, opened, "before");

			_ = await host.Coordinator.OpenWithViewAsync(
				Path.Combine(host.FolderPath, "other.txt"),
				new GatedDocumentView("other"),
				cancellationToken: TestContext.CancellationToken
			);
		}));

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.IsTrue(history.IsDirty, "The file holds the text of the change that was undone.");
		Assert.IsFalse(other.IsDirty, "The undo does not touch the other document.");
	}

	private static Task WaitForAPointAsync(UndoHistory history)
	{
		return TestPolling.WaitForAsync(
			() => Task.FromResult(history.IsDirty),
			isSatisfied: isDirty => !isDirty,
			s_timeout,
			failureMessage: "The history got no saved point.",
			describeLastResult: isDirty => $"The history has unsaved changes: {isDirty}."
		);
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

	/// <summary>An entry whose undo opens documents, as a person does while it runs.</summary>
	private sealed class OpeningEntry(Func<Task> undo) : IUndoEntry
	{
		public string Description => "Edit";

		public async ValueTask UndoAsync(CancellationToken cancellationToken) => await undo();

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
	}
}
