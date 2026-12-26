using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed partial class DocumentTextViewBaseTests
{
	private const string DocumentName = "view-test.lua";

	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	public required TestContext TestContext { get; set; }

	private static DocumentSnapshot Snapshot(string text, long version = 0, DocumentKey? key = null) =>
		TestSnapshots.Create(document: DocumentName, content: text, version, documentKey: key);

	private static DocumentMutationResult Mutation(DocumentMutationOutcome outcome, DocumentSnapshot requested, DocumentSnapshot? current) =>
		new(outcome, requested.Identity, current);

	private static DocumentMutationResult Acknowledgment(DocumentReplaceRequest request, DocumentMutationOutcome outcome, DocumentSnapshot? current)
	{
		return new(outcome, request.Identity, current);
	}

	private static List<DocumentReplaceRequest> CapturePublications(TestTextView view)
	{
		List<DocumentReplaceRequest> published = [];
		view.ApplyRequested += (_, e) => published.Add(e.Request);

		return published;
	}

	[TestMethod]
	public async Task Open_ThroughTheCoordinator_ShowsTheDocumentTextWithoutPendingEdits()
	{
		await using var host = new CoordinatorTestHost();
		var view = new TestTextView();

		DocumentViewCoordinatorOpenResult opened = await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, s_openOptions);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
		Assert.AreEqual("initial", view.Text);
		Assert.AreEqual(opened.Snapshot?.DocumentKey, view.DocumentKey);
		Assert.AreEqual(opened.Snapshot?.DocumentUri, view.DocumentUri);
		Assert.IsFalse(view.HasPendingEdits);
		Assert.IsFalse(view.HasConflict);
		Assert.AreEqual(DocumentViewOpenOutcome.AlreadyOpen, view.Open(Snapshot("other")).Outcome);
		Assert.AreEqual("initial", view.Text);
	}

	[TestMethod]
	public void Refresh_OfAViewWithoutPendingEdits_AdoptsTheSnapshotText()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));

		DocumentViewRefreshResult refreshed = view.Refresh(Snapshot("print(2)", version: 1));

		Assert.AreEqual(DocumentViewRefreshOutcome.Refreshed, refreshed.Outcome);
		Assert.AreEqual("print(2)", view.Text);
		Assert.AreEqual("print(2)", view.SynchronizedText);
	}

	[TestMethod]
	public void Refresh_OfAViewWithPendingEdits_MarksItStaleAndKeepsTheTypedText()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));

		view.Type("print(2)");

		Assert.IsTrue(view.HasPendingEdits);
		Assert.AreEqual(DocumentViewRefreshOutcome.MarkedStale, view.Refresh(Snapshot("disk")).Outcome);
		Assert.AreEqual("print(2)", view.Text);
		Assert.AreEqual("print(1)", view.SynchronizedText);
	}

	[TestMethod]
	public void Refresh_WithASnapshotOlderThanTheOneHeld_IsIgnored()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)", version: 2);
		view.Open(opened);

		DocumentViewRefreshResult refreshed = view.Refresh(Snapshot("print(0)", version: 1, key: opened.DocumentKey));

		Assert.AreEqual(DocumentViewRefreshOutcome.Refreshed, refreshed.Outcome);
		Assert.AreEqual("print(1)", view.Text);
		Assert.AreEqual("print(1)", view.SynchronizedText);
	}

	// The document moved away before the publication, and another one has its old place now.
	[TestMethod]
	public void AcknowledgeApply_OfARefusalWithAnotherDocument_KeepsTheTypedTextWithoutAConflict()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);

		List<DocumentReplaceRequest> published = CapturePublications(view);
		view.Type("print(typed)");
		view.PublishPendingEdits();

		DocumentViewApplyResult acknowledged = view.AcknowledgeApply(
			Acknowledgment(published[0], DocumentMutationOutcome.StaleVersion, Snapshot(string.Empty, version: 3))
		);

		Assert.AreEqual(DocumentViewApplyOutcome.Failed, acknowledged.Outcome);
		Assert.IsFalse(view.HasConflict);
		Assert.IsTrue(view.HasPendingEdits);
		Assert.AreEqual(opened.DocumentKey, view.DocumentKey);
		Assert.AreEqual("print(typed)", view.Text);

		view.PublishPendingEdits();

		Assert.HasCount(2, published);
		Assert.AreEqual(opened.Identity, published[1].Identity);
	}

	[TestMethod]
	public void AcknowledgeApply_OfAPublicationThatAnOverlappingChangeOvertook_ReportsAConflictAndKeepsTheTypedTextUnpublished()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);

		List<DocumentReplaceRequest> published = CapturePublications(view);
		int conflictChanges = 0;

		view.ConflictChanged += (_, _) => conflictChanges++;
		view.Type("print(typed)");
		view.PublishPendingEdits();

		DocumentSnapshot current = Snapshot("print(disk)", version: 3, key: opened.DocumentKey);

		DocumentViewApplyResult acknowledged = view.AcknowledgeApply(Acknowledgment(published[0], DocumentMutationOutcome.StaleVersion, current));

		// The view acknowledged the newer snapshot, so the coordinator records no failure, and the conflict blocks by its state.
		Assert.AreEqual(DocumentViewApplyOutcome.Applied, acknowledged.Outcome);
		Assert.IsNull(acknowledged.Failure);
		Assert.IsTrue(view.HasConflict);
		Assert.AreEqual(1, conflictChanges);
		Assert.IsTrue(view.HasPendingEdits);
		Assert.AreEqual("print(typed)", view.Text);
		Assert.AreEqual("print(disk)", view.SynchronizedText);

		// The conflict holds the typed text back until the host resolves it.
		view.Type("print(typed!)");
		view.PublishPendingEdits();

		Assert.HasCount(1, published);

		view.KeepViewText();

		Assert.IsFalse(view.HasConflict);
		Assert.AreEqual(2, conflictChanges);
		Assert.HasCount(2, published);
		Assert.AreEqual(3, published[1].Identity.Version);
		Assert.AreEqual("print(typed!)", published[1].Content);
	}

	[TestMethod]
	public void AcknowledgeApply_OfADiscardThatIsNotThisViewsPublication_ReplacesTheEditorText()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);
		view.Type("print(typed)");

		DocumentSnapshot restored = Snapshot("print(1)", version: 1, key: opened.DocumentKey);
		DocumentViewApplyResult acknowledged = view.AcknowledgeApply(Mutation(DocumentMutationOutcome.Changed, opened, restored));

		Assert.AreEqual(DocumentViewApplyOutcome.Applied, acknowledged.Outcome);
		Assert.AreEqual("print(1)", view.Text);
		Assert.IsFalse(view.HasPendingEdits);
	}

	[TestMethod]
	public async Task RenameFolder_ThroughTheCoordinator_MovesTheViewAndRaisesDocumentRenamed()
	{
		await using var host = new CoordinatorTestHost();
		var view = new TestTextView();

		await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, s_openOptions);
		using var destination = new TemporaryFolder();
		string destinationPath = Path.Combine(destination.Path, "moved");

		int renamed = 0;
		view.DocumentRenamed += (_, _) => renamed++;

		DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult> result = await host.Coordinator.RenameFolderAsync(
			new DocumentFolderRenameRequest(host.FolderPath, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, result.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, result.ViewSynchronization.Outcome);
		Assert.AreEqual(result.StoreResult?.Snapshots[0].DocumentUri, view.DocumentUri);
		Assert.AreEqual(1, renamed);

		// The move leased the view, and its release gave the editor back its typing.
		Assert.IsFalse(view.ReadOnly);
		Assert.HasCount(2, view.ReadOnlyWrites);
	}

	[TestMethod]
	public void AcknowledgeIdentity_OfAViewWithPendingEdits_KeepsTheTypedTextPendingAgainstTheRenamedDocument()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);
		view.Type("print(typed)");

		DocumentSnapshot renamed = TestSnapshots.Create(document: "renamed.lua", content: "print(1)", version: 1, documentKey: opened.DocumentKey);

		var change = new DocumentViewIdentityChange(opened.DocumentKey, opened.DocumentUri, renamed);

		Assert.AreEqual(DocumentViewIdentityOutcome.Updated, view.AcknowledgeIdentity(change).Outcome);
		Assert.AreEqual(TestDocumentUris.Of("renamed.lua"), view.DocumentUri);
		Assert.AreEqual("print(typed)", view.Text);
		Assert.IsTrue(view.HasPendingEdits);
	}

	[TestMethod]
	public void AcknowledgeIdentity_ThatKeepsTheDocument_AdoptsTheSnapshotWithoutRaisingDocumentRenamed()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);

		int renamed = 0;
		view.DocumentRenamed += (_, _) => renamed++;

		var change = new DocumentViewIdentityChange(opened.DocumentKey, opened.DocumentUri, Snapshot("print(2)", 1, opened.DocumentKey));

		Assert.AreEqual(DocumentViewIdentityOutcome.Updated, view.AcknowledgeIdentity(change).Outcome);
		Assert.AreEqual(opened.DocumentKey, view.DocumentKey);
		Assert.AreEqual("print(2)", view.SynchronizedText);
		Assert.AreEqual("print(2)", view.Text);
		Assert.AreEqual(0, renamed);
	}

	[TestMethod]
	public void AcknowledgeIdentity_OfAnotherDocument_FailsAndLeavesTheViewOnItsDocument()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);

		DocumentSnapshot other = TestSnapshots.Create(document: "other.lua", content: "print(2)", version: 1);
		var change = new DocumentViewIdentityChange(other.DocumentKey, other.DocumentUri, Snapshot("print(3)", 1, other.DocumentKey));

		DocumentViewIdentityResult acknowledged = view.AcknowledgeIdentity(change);

		Assert.AreEqual(DocumentViewIdentityOutcome.Failed, acknowledged.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewIdentityUpdateFailed, acknowledged.Failure?.Code);
		Assert.AreEqual(opened.DocumentKey, view.DocumentKey);
		Assert.AreEqual(opened.DocumentUri, view.DocumentUri);
		Assert.AreEqual("print(1)", view.Text);
	}

	[TestMethod]
	public void DirtyChanged_IsRaisedOnlyWhenIsDirtyChanges()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);

		var observed = new List<bool>();
		view.DirtyChanged += (_, _) => observed.Add(view.IsDirty);

		view.Type("print(2)");
		view.Type("print(3)");
		view.Type("print(1)");

		// The store holds the published text unsaved, so the view stays dirty once its pending edits are acknowledged.
		view.Type("print(4)");
		view.PublishPendingEdits();

		view.AcknowledgeApply(
			Acknowledgment(published[0], DocumentMutationOutcome.Changed, Snapshot("print(4)", 1, opened.DocumentKey) with { IsDirty = true })
		);

		Assert.IsFalse(view.HasPendingEdits);
		Assert.IsTrue(view.IsDirty);

		view.Close();

		Assert.AreSequenceEqual([true, false, true, false], observed);
		Assert.IsFalse(view.IsDirty);
	}

	[TestMethod]
	public async Task Save_ThroughTheCoordinator_ClearsTheDirtyStateOfEveryCurrentView()
	{
		await using var host = new CoordinatorTestHost();

		var editing = new TestTextView("editing");
		var other = new TestTextView("other");

		await host.Coordinator.OpenWithViewAsync(host.DocumentPath, editing, s_openOptions);
		await host.Coordinator.OpenWithViewAsync(host.DocumentPath, other, s_openOptions);

		editing.Type("saved");
		await host.Coordinator.PublishPendingEditsAsync(editing.DocumentUri!, TestContext.CancellationToken);

		Assert.IsTrue(editing.IsDirty);
		Assert.IsTrue(other.IsDirty);
		Assert.IsTrue(host.Store.TryGetSnapshot(editing.DocumentUri!, out DocumentSnapshot? published));

		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saveResult = await host.Coordinator.SaveAsync(
			new DocumentSaveRequest(published.Identity, published.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, saveResult.StoreResult?.Outcome);
		Assert.AreEqual(published.Version, saveResult.StoreResult?.Snapshot?.Version);
		Assert.IsFalse(editing.IsDirty);
		Assert.IsFalse(other.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflictWithLogical_ThroughTheCoordinator_ClearsTheDirtyStateOfEveryCurrentView()
	{
		await using var host = new CoordinatorTestHost();

		var editing = new TestTextView("editing");
		var other = new TestTextView("other");

		await host.Coordinator.OpenWithViewAsync(host.DocumentPath, editing, s_openOptions);
		await host.Coordinator.OpenWithViewAsync(host.DocumentPath, other, s_openOptions);

		editing.Type("logical");
		await host.Coordinator.PublishPendingEditsAsync(editing.DocumentUri!, TestContext.CancellationToken);
		Assert.IsTrue(host.Store.TryGetSnapshot(editing.DocumentUri!, out DocumentSnapshot? dirty));

		File.WriteAllText(host.DocumentPath, "external");

		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> conflict = await host.Coordinator.ReloadAsync(
			new DocumentReloadRequest(dirty.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, conflict.StoreResult?.Outcome);

		DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult> resolved = await host.Coordinator.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				dirty.Identity,
				conflict.StoreResult!.ObservedOnDiskStamp!.Value,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithLogical, resolved.StoreResult?.Outcome);
		Assert.IsFalse(editing.IsDirty);
		Assert.IsFalse(other.IsDirty);
	}

	[TestMethod]
	public void AClosedView_RejectsTheCoordinatorCallsThatWouldReopenIt()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);
		view.Close();

		DocumentSnapshot later = Snapshot("print(2)", version: 1, key: opened.DocumentKey);

		DocumentViewRefreshResult refreshed = view.Refresh(later);
		DocumentViewApplyResult acknowledged = view.AcknowledgeApply(Mutation(DocumentMutationOutcome.Changed, opened, later));

		DocumentViewIdentityResult identity = view.AcknowledgeIdentity(new DocumentViewIdentityChange(opened.DocumentKey, opened.DocumentUri, later));

		Assert.AreEqual(DocumentViewRefreshOutcome.Failed, refreshed.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewRefreshFailed, refreshed.Failure?.Code);
		Assert.AreEqual(DocumentViewApplyOutcome.Failed, acknowledged.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewAcknowledgeFailed, acknowledged.Failure?.Code);
		Assert.AreEqual(DocumentViewIdentityOutcome.Failed, identity.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewIdentityUpdateFailed, identity.Failure?.Code);
		Assert.IsNull(view.DocumentKey);
		Assert.AreEqual("print(1)", view.Text);
	}

	[TestMethod]
	public void Dispose_StopsTheDebouncedPublication_AndTheCoordinatorCallsLeaveTheEditorAlone()
	{
		var dispatcher = new FakeUiDispatcher();
		var view = new TestTextView(dispatcher: dispatcher, publishDebounceDelay: TimeSpan.FromSeconds(1));

		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);
		view.Type("print(2)");

		Assert.AreEqual(1, dispatcher.PendingCount);

		view.Dispose();

		Assert.AreEqual(0, dispatcher.PendingCount);

		int dirtyChanges = 0;
		view.DirtyChanged += (_, _) => dirtyChanges++;
		view.Type("print(1)");
		view.PublishPendingEdits();

		DocumentSnapshot later = Snapshot("print(3)", version: 1, key: opened.DocumentKey);

		Assert.AreEqual(DocumentViewRefreshOutcome.Failed, view.Refresh(later).Outcome);

		Assert.AreEqual(DocumentViewApplyOutcome.Failed, view.AcknowledgeApply(Mutation(DocumentMutationOutcome.Changed, opened, later)).Outcome);

		Assert.AreEqual(
			DocumentViewIdentityOutcome.Failed,
			view.AcknowledgeIdentity(new DocumentViewIdentityChange(opened.DocumentKey, opened.DocumentUri, later)).Outcome
		);

		Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Failed, view.AcquireDeleteLease().Outcome);
		Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Failed, view.ReleaseDeleteLease().Outcome);

		Assert.AreEqual(0, dirtyChanges);
		Assert.IsEmpty(published);
		Assert.IsEmpty(view.ReadOnlyWrites);
		Assert.AreEqual("print(1)", view.Text);
		Assert.ThrowsExactly<ObjectDisposedException>(() => new TestTextView().Disposed().Open(Snapshot("print(1)")));
	}

	[TestMethod]
	public void Constructor_RejectsANegativePublishDelay()
	{
		// The constructor that takes the delay itself validates it, and names its own parameter.
		var thrown = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DelayTextView(TimeSpan.FromMilliseconds(-1)));

		Assert.AreEqual("publishDebounceDelay", thrown.ParamName);

		// A delay of zero is valid.
		Assert.IsNotNull(new DelayTextView(TimeSpan.Zero));
	}

	// A view that takes the delay as the protected constructor of the base does, so a test reaches the argument checks of that constructor.
	private sealed class DelayTextView(TimeSpan? delay) : DocumentTextViewBase("delay-view", new FakeUiDispatcher(), delay)
	{
		protected override bool IsReadOnly { get; set; }

		protected override string ReadText() => string.Empty;

		protected override void ReplaceText(string text) { }
	}

	// A view that takes its options as the protected constructor of the base does, so a test reaches the argument checks of that constructor.
	private sealed class OptionsTextView(string viewId = "options-view", DocumentTextViewOptions? options = null)
		: DocumentTextViewBase(viewId, new FakeUiDispatcher(), options!)
	{
		protected override bool IsReadOnly { get; set; }

		protected override string ReadText() => string.Empty;

		protected override void ReplaceText(string text) { }
	}

	// An editor double: its text, its read-only flag, and the failures a test asks its host members for.
	private sealed class TestTextView(
		string viewId = "text-view",
		IUiDispatcher? dispatcher = null,
		TimeSpan? publishDebounceDelay = null,
		DocumentTextViewConflictPolicy conflictPolicy = DocumentTextViewConflictPolicy.Raise
	)
		: DocumentTextViewBase(
			viewId,
			dispatcher ?? new FakeUiDispatcher(),
			new DocumentTextViewOptions { PublishDebounceDelay = publishDebounceDelay, ConflictPolicy = conflictPolicy }
		)
	{
		private int _readOnlyWriteAttempts;

		public string Text { get; private set; } = string.Empty;

		public bool ReadOnly { get; private set; }

		public List<bool> ReadOnlyWrites { get; } = [];

		public bool ThrowOnReplace { get; set; }

		/// <summary>Whether the replacement throws after the editor already shows the new text.</summary>
		public bool ThrowAfterReplace { get; set; }

		public bool ThrowOnReadOnly { get; set; }

		/// <summary>The one-based number of the read-only write that throws, or zero for none.</summary>
		public int ThrowOnReadOnlyWrite { get; set; }

		protected override bool IsReadOnly
		{
			get => ReadOnly;
			set
			{
				if (ThrowOnReadOnly || ++_readOnlyWriteAttempts == ThrowOnReadOnlyWrite)
					throw new InvalidOperationException("The editor cannot change its read-only state.");

				ReadOnlyWrites.Add(value);
				ReadOnly = value;
			}
		}

		// The view completes every call inside the call, so a test reads each result at once and fails when a call is left pending.
		public DocumentViewOpenResult Open(DocumentSnapshot snapshot) => OpenAsync(snapshot).Completed();

		public DocumentViewRefreshResult Refresh(DocumentSnapshot snapshot) => RefreshAsync(snapshot).Completed();

		public DocumentViewIdentityResult AcknowledgeIdentity(DocumentViewIdentityChange change) => AcknowledgeIdentityAsync(change).Completed();

		public DocumentViewApplyResult AcknowledgeApply(DocumentMutationResult result) => AcknowledgeApplyAsync(result).Completed();

		public DocumentViewDeleteLeaseResult AcquireDeleteLease() => AcquireDeleteLeaseAsync().Completed();

		public DocumentViewDeleteLeaseResult ReleaseDeleteLease() => ReleaseDeleteLeaseAsync().Completed();

		public void Close() => CloseAsync().Completed();

		public void PublishPendingEdits() => PublishPendingEditsAsync().Completed();

		public void Type(string text)
		{
			Text = text;
			HandleTextChanged();
		}

		// A keystroke that a read-only editor refuses; returns whether the editor took it.
		public bool TypeUnlessReadOnly(string text)
		{
			if (ReadOnly)
				return false;

			Type(text);
			return true;
		}

		public void MakeReadOnly() => ReadOnly = true;

		public TestTextView Disposed()
		{
			Dispose();
			return this;
		}

		protected override string ReadText() => Text;

		// An editor raises its change event inside the replacement, which the view must ignore.
		protected override void ReplaceText(string text)
		{
			if (ThrowOnReplace)
				throw new InvalidOperationException("The editor cannot replace its text.");

			Text = text;
			HandleTextChanged();

			if (ThrowAfterReplace)
				throw new InvalidOperationException("The editor failed after it replaced its text.");
		}
	}

	// Queues every dispatched action until the test runs the queue, as a message loop that answers later does. A queue that runs the newest
	// action first stands for a dispatcher that does not keep the order of its actions.
	private sealed class QueuedDispatch(bool runsNewestFirst = false)
	{
		private readonly ConcurrentQueue<(Action Action, TaskCompletionSource Completion)> _queue = new();
		private readonly ConcurrentStack<(Action Action, TaskCompletionSource Completion)> _stack = new();

		public int Count => _queue.Count + _stack.Count;

		public Task Dispatch(Action action)
		{
			var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

			if (runsNewestFirst)
				_stack.Push((action, completion));
			else
				_queue.Enqueue((action, completion));

			return completion.Task;
		}

		// Runs one action, so the continuations it releases run before the next one, as they do between the messages of a loop.
		public bool RunOne()
		{
			if (!(runsNewestFirst ? _stack.TryPop(out (Action Action, TaskCompletionSource Completion) entry) : _queue.TryDequeue(out entry)))
				return false;

			try
			{
				entry.Action();
				entry.Completion.SetResult();
			}
			catch (Exception exception)
			{
				entry.Completion.SetException(exception);
			}

			return true;
		}

		public async Task<T> RunUntilAsync<T>(Task<T> task, CancellationToken cancellationToken)
		{
			await RunUntilAsync((Task)task, cancellationToken);
			return await task;
		}

		public async Task RunUntilAsync(Task task, CancellationToken cancellationToken)
		{
			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(TimeSpan.FromSeconds(10));

			while (!task.IsCompleted)
			{
				RunOne();
				await Task.Delay(5, timeout.Token);
			}
		}
	}

	// A store over a temporary directory with one document, and a coordinator over a dispatcher that runs each action inline unless the test
	// supplies a queue. The disposal runs the queue while the coordinator stops, so a test that fails early does not hang.
	private sealed class CoordinatorTestHost : IAsyncDisposable
	{
		private readonly TemporaryFolder _directory = new();
		private readonly QueuedDispatch? _queue;

		public CoordinatorTestHost(QueuedDispatch? queue = null)
		{
			_queue = queue;

			FolderPath = _directory.Path;
			DocumentPath = Path.Combine(FolderPath, "document.txt");

			File.WriteAllText(DocumentPath, "initial");
			Store = new DocumentStore(new LocalDocumentFileSystem());

			Coordinator = new DocumentViewCoordinator(Store, queue is null ? new FakeUiDispatcher() : new ScriptedUiDispatcher(queue.Dispatch));
		}

		public string FolderPath { get; }

		public string DocumentPath { get; }

		public DocumentStore Store { get; }

		public DocumentViewCoordinator Coordinator { get; }

		public async ValueTask DisposeAsync()
		{
			if (_queue is not null)
				await _queue.RunUntilAsync(Coordinator.StopAsync(), CancellationToken.None);

			await Coordinator.DisposeAsync();
			await Store.DisposeAsync();

			_directory.Dispose();
		}
	}
}
