using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed partial class DocumentViewCoordinatorTests
{
	private static readonly DocumentOpenOptions s_openOptions = new() { NoBomEncodings = [TextEncoding.Utf8], NewFileFormat = TestSnapshots.FileFormat };

	private static string[] ViewIdsOf(DocumentViewSynchronizationResult synchronization) =>
		[.. synchronization.Issues.Select(issue => issue.ViewId)];

	private sealed class FakeCoordinatorView(CoordinatorTestHost fixture, string viewId = "test-view") : IDocumentDeleteLeaseView
	{
		private DocumentKey? _documentKey;
		private EventHandler<ApplyRequestedEventArgs>? _applyRequested;

		private int _documentKeyReads;
		private int _refreshCount;

		private TaskCompletionSource _nextRefresh = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private bool _hasPendingEdits;

		public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested
		{
			add
			{
				if (ThrowOnSubscribe)
					throw new InvalidOperationException("The view cannot subscribe.");

				ApplySubscribeThreadId = Environment.CurrentManagedThreadId;

				// A test parks the add so it can detach the view between the coordinator's registration and
				// its subscription, exercising the attach/detach race.
				SubscribeEntered?.TrySetResult();
				SubscribeGate?.Task.GetAwaiter().GetResult();

				_applyRequested += value;
			}
			remove
			{
				if (ThrowOnUnsubscribe)
					throw new InvalidOperationException("The view cannot unsubscribe.");

				ApplyUnsubscribeThreadId = Environment.CurrentManagedThreadId;
				_applyRequested -= value;
			}
		}

		public string ViewId => ViewIdProvider?.Invoke() ?? viewId;

		/// <summary>A provider for the view id; the default is the id supplied to the constructor.</summary>
		public Func<string>? ViewIdProvider { get; set; }

		public string? DocumentId { get; private set; }

		/// <summary>The number of successful document-key reads after which the getter throws; a negative value (the default) never throws.</summary>
		public int ThrowAfterDocumentKeyReads { get; set; } = -1;

		public bool ThrowOnSubscribe { get; set; }

		public bool ThrowOnUnsubscribe { get; set; }

		/// <summary>
		/// A gate the subscription add waits on, so a test can detach the view between the coordinator's registration and its subscription.
		/// </summary>
		public TaskCompletionSource? SubscribeGate { get; set; }

		/// <summary>A source that completes when the subscription add is entered, before it blocks on <see cref="SubscribeGate"/>.</summary>
		public TaskCompletionSource? SubscribeEntered { get; set; }

		public int ApplySubscriberCount => _applyRequested?.GetInvocationList().Length ?? 0;

		/// <summary>
		/// Whether <see cref="Open"/> reports <see cref="DocumentViewOpenOutcome.AlreadyOpen"/> when the view already has a document,
		/// matching the interface contract.
		/// </summary>
		public bool ReportAlreadyOpenWhenAttached { get; set; }

		/// <summary>
		/// An action that runs at the end of <see cref="Open"/>, after the view adopted the snapshot, so tests can change the view's reported state
		/// inside the attach itself.
		/// </summary>
		public Action? OnAfterOpen { get; set; }

		/// <summary>
		/// An action that runs at the start of <see cref="Refresh"/>, before the snapshot is adopted, so tests can re-enter the coordinator
		/// from inside a dispatched view member.
		/// </summary>
		public Action? OnRefresh { get; set; }

		public int? ApplySubscribeThreadId { get; private set; }

		public int? ApplyUnsubscribeThreadId { get; private set; }

		public int? LastOpenThreadId { get; private set; }

		public int? LastRefreshThreadId { get; private set; }

		public int? LastCloseThreadId { get; private set; }

		public DocumentKey? DocumentKey
		{
			get
			{
				if (ThrowAfterDocumentKeyReads >= 0 && _documentKeyReads++ >= ThrowAfterDocumentKeyReads)
					throw new InvalidOperationException("The view cannot report its document key.");

				return DocumentKeyOverride ?? _documentKey;
			}
			private set => _documentKey = value;
		}

		/// <summary>
		/// A document key the view reports instead of its adopted one, so tests can model a view rebound to another document instance
		/// at the same path between capture and sweep.
		/// </summary>
		public DocumentKey? DocumentKeyOverride { get; set; }

		public bool HasPendingEdits
		{
			get => ThrowOnStateProbe ? throw new InvalidOperationException("The view cannot report its pending-edit state.") : _hasPendingEdits;
			set => _hasPendingEdits = value;
		}

		public bool HasConflict { get; set; }

		public bool FailRefresh { get; set; }

		/// <summary>
		/// The refresh outcome returned when <see cref="FailRefresh"/> is not set; a non-refreshed outcome models a view that keeps its content
		/// without throwing.
		/// </summary>
		public DocumentViewRefreshOutcome RefreshOutcome { get; set; } = DocumentViewRefreshOutcome.Refreshed;

		public bool FailIdentityAck { get; set; }

		public bool BlockDeleteLease { get; set; }

		/// <summary>
		/// Whether the view throws while a delete lease is being entered, so tests can pin that a throwing entry is reported with the lease
		/// failure code.
		/// </summary>
		public bool ThrowOnDeleteLeaseEntry { get; set; }

		public bool FailDeleteLeaseRelease { get; set; }

		public bool ThrowOnDeleteLeaseRelease { get; set; }

		/// <summary>
		/// The failure carried by a rejected or failed delete-lease result, so tests can pin that the coordinator surfaces the view-provided detail.
		/// </summary>
		public DocumentOperationFailure? DeleteLeaseFailure { get; set; }

		/// <summary>
		/// Runs when a delete lease is entered, after the coordinator captured its view set but before the store delete starts;
		/// tests use it to attach competing views inside that window.
		/// </summary>
		public Action? OnDeleteLeaseEntered { get; set; }

		public DocumentViewOpenOutcome OpenOutcome { get; set; } = DocumentViewOpenOutcome.Opened;

		public DocumentOperationFailure? OpenFailure { get; set; }

		public bool ThrowOnOpen { get; set; }

		public bool ThrowOnClose { get; set; }

		/// <summary>
		/// Whether the view throws while reporting its pending-edit state, so tests can pin how a throwing state probe blocks an operation.
		/// </summary>
		public bool ThrowOnStateProbe { get; set; }

		/// <summary>
		/// Whether the view throws while acknowledging an applied mutation, so tests can pin the synthesized acknowledgment failure.
		/// </summary>
		public bool ThrowOnAcknowledgeApply { get; set; }

		/// <summary>
		/// Whether the view throws while acknowledging an identity change, so tests can pin the synthesized identity-update failure.
		/// </summary>
		public bool ThrowOnIdentityAck { get; set; }

		public int CloseCount { get; private set; }

		public int OpenCount { get; private set; }

		/// <summary>
		/// Returns the number of completed refresh calls. The count is synchronization-safe because an acknowledgment can run on another thread.
		/// </summary>
		public int RefreshCount => Volatile.Read(ref _refreshCount);

		/// <summary>
		/// A task that completes when the view finishes its next refresh call, so a test awaits an acknowledgment that runs on another thread
		/// instead of polling the count. Read it before the action that causes the refresh.
		/// </summary>
		public Task NextRefresh => Volatile.Read(ref _nextRefresh).Task;

		public int DeleteLeaseReleaseCount { get; private set; }

		public bool ReceivedSnapshotInDispatch { get; private set; }

		public string Text { get; private set; } = string.Empty;

		public void SetText(string text) => Text = text;

		public DocumentViewOpenResult Open(DocumentSnapshot snapshot)
		{
			if (ThrowOnOpen)
				throw new InvalidOperationException("The view cannot attach.");

			OpenCount++;
			ReceivedSnapshotInDispatch = fixture.IsInsideDispatch;
			LastOpenThreadId = Environment.CurrentManagedThreadId;

			if (ReportAlreadyOpenWhenAttached && _documentKey is not null)
				return new DocumentViewOpenResult(DocumentViewOpenOutcome.AlreadyOpen, OpenFailure);

			AdoptSnapshot(snapshot);
			OnAfterOpen?.Invoke();
			return new DocumentViewOpenResult(OpenOutcome, OpenFailure);
		}

		public DocumentViewRefreshResult Refresh(DocumentSnapshot snapshot)
		{
			if (FailRefresh)
				throw new InvalidOperationException("The view cannot refresh the document.");

			LastRefreshThreadId = Environment.CurrentManagedThreadId;
			OnRefresh?.Invoke();

			if (RefreshOutcome != DocumentViewRefreshOutcome.Refreshed)
			{
				// A view that cannot apply the snapshot reports a non-refreshed outcome without throwing;
				// it keeps its current content.
				PublishRefresh();

				return new DocumentViewRefreshResult(
					RefreshOutcome,
					new DocumentOperationFailure(DocumentViewOperationFailureCodes.ViewRefreshFailed, "The view kept its current content.")
				);
			}

			// The snapshot is adopted before the refresh is published, so a test that waits for it
			// observes the applied content as well.
			AdoptSnapshot(snapshot);
			PublishRefresh();
			return new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Refreshed);
		}

		public DocumentViewIdentityResult AcknowledgeIdentity(DocumentViewIdentityChange change)
		{
			if (ThrowOnIdentityAck)
				throw new InvalidOperationException("The view cannot acknowledge the identity change.");

			if (FailIdentityAck)
			{
				return new DocumentViewIdentityResult(
					DocumentViewIdentityOutcome.Failed,

					new DocumentOperationFailure(
						DocumentViewOperationFailureCodes.ViewIdentityUpdateFailed,
						"The view rejected the identity change."
					)
				);
			}

			AdoptSnapshot(change.Snapshot);
			return new DocumentViewIdentityResult(DocumentViewIdentityOutcome.Updated);
		}

		public DocumentViewDeleteLeaseResult EnterDeleteLease()
		{
			OnDeleteLeaseEntered?.Invoke();

			if (ThrowOnDeleteLeaseEntry)
				throw new InvalidOperationException("Lease entry failed.");

			return BlockDeleteLease
				? new(DocumentViewDeleteLeaseOutcome.Failed, DeleteLeaseFailure)
				: new(DocumentViewDeleteLeaseOutcome.Entered);
		}

		public DocumentViewDeleteLeaseResult ReleaseDeleteLease()
		{
			DeleteLeaseReleaseCount++;

			if (ThrowOnDeleteLeaseRelease)
				throw new InvalidOperationException("Lease release failed.");

			return FailDeleteLeaseRelease
				? new(DocumentViewDeleteLeaseOutcome.Failed, DeleteLeaseFailure)
				: new(DocumentViewDeleteLeaseOutcome.Released);
		}

		public DocumentViewApplyResult AcknowledgeApply(DocumentMutationResult result)
		{
			if (ThrowOnAcknowledgeApply)
				throw new InvalidOperationException("The view cannot acknowledge the applied mutation.");

			if (result.Snapshot is null)
				return new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied);

			DocumentViewRefreshResult refresh = Refresh(result.Snapshot);

			if (refresh.Outcome != DocumentViewRefreshOutcome.Refreshed)
				return new DocumentViewApplyResult(DocumentViewApplyOutcome.Failed, refresh.Failure);

			// The acknowledgment of an applied mutation is the view's own published content becoming
			// the document state, so successfully applied acknowledgments clear the pending edits that
			// would otherwise keep blocking disk operations.
			HasPendingEdits = false;

			return new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied);
		}

		public void Close()
		{
			// Closing detaches the view from its document, matching the interface contract.
			CloseCount++;

			if (ThrowOnClose)
				throw new InvalidOperationException("The view cannot close.");

			LastCloseThreadId = Environment.CurrentManagedThreadId;
			DocumentId = null;
			DocumentKey = null;
		}

		public void RaiseApply(DocumentReplaceRequest request) => _applyRequested?.Invoke(this, new ApplyRequestedEventArgs(request));

		private void PublishRefresh()
		{
			Interlocked.Increment(ref _refreshCount);
			Interlocked.Exchange(ref _nextRefresh, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
		}

		private void AdoptSnapshot(DocumentSnapshot snapshot)
		{
			DocumentId = snapshot.DocumentId;
			DocumentKey = snapshot.DocumentKey;
			Text = snapshot.Content;
		}
	}

	[TestMethod]
	public async Task AsyncOperations_NullRequest_ThrowSynchronously()
	{
		await using var fixture = new CoordinatorTestHost();

		var operations = new (string Name, Action Invoke)[]
		{
			("RenameAsync", () => _ = fixture.Coordinator.RenameAsync(null!, TestContext.CancellationToken)),
			("SaveAsAsync", () => _ = fixture.Coordinator.SaveAsAsync(null!, TestContext.CancellationToken)),
			("DeleteAsync", () => _ = fixture.Coordinator.DeleteAsync(null!, TestContext.CancellationToken)),
			("RenameDirectoryAsync", () => _ = fixture.Coordinator.RenameDirectoryAsync(null!, TestContext.CancellationToken)),
			("DeleteDirectoryAsync", () => _ = fixture.Coordinator.DeleteDirectoryAsync(null!, TestContext.CancellationToken)),
			("ReleaseAsync", () => _ = fixture.Coordinator.ReleaseAsync(null!, TestContext.CancellationToken)),
			("CommitAsync", () => _ = fixture.Coordinator.CommitAsync(null!, TestContext.CancellationToken)),
			("ReloadAsync", () => _ = fixture.Coordinator.ReloadAsync(null!, TestContext.CancellationToken)),
			("ResolveExternalConflictAsync", () => _ = fixture.Coordinator.ResolveExternalConflictAsync(null!, TestContext.CancellationToken)),
		};

		// A null request is an argument error and must surface as an immediate exception instead of a
		// faulted task, matching the coordinator's synchronous members.
		foreach ((string name, Action invoke) in operations)
			Assert.ThrowsExactly<ArgumentNullException>(invoke, $"{name} must throw ArgumentNullException synchronously.");
	}

	[TestMethod]
	public async Task StopAsync_ClosesRemainingViewsWhenAnEarlierViewThrowsOnClose()
	{
		await using var fixture = new CoordinatorTestHost();
		await fixture.OpenViewAsync();
		var secondView = new FakeCoordinatorView(fixture, "second-view");

		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: secondView,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
		fixture.View.ThrowOnClose = true;

		await fixture.Coordinator.StopAsync();

		// A throwing close must not prevent the remaining views from being released or fault the
		// memoized stop task for later callers.
		Assert.AreEqual(1, secondView.CloseCount);

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			fixture.Coordinator.OpenAsync(fixture.DocumentPath, s_openOptions, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task StopAsync_WithoutRegisteredViewsDoesNotInvokeTheDispatchDelegate()
	{
		// Releasing the views runs through the dispatch delegate, and with no registration there is
		// nothing to run: a dispatcher that cannot run anything must not fault the stop task.
		await using var fixture = new CoordinatorTestHost(throwingDispatch: true);

		await fixture.Coordinator.StopAsync();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			fixture.Coordinator.OpenAsync(fixture.DocumentPath, s_openOptions, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task StopAsync_ViewThatThrowsWhileUnsubscribingStillClosesEveryView()
	{
		await using var fixture = new CoordinatorTestHost();
		await fixture.OpenViewAsync();
		var secondView = new FakeCoordinatorView(fixture, "second-view");

		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view: secondView,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
		fixture.View.ThrowOnUnsubscribe = true;

		await fixture.Coordinator.StopAsync();

		// The unsubscribe of one view failing must not fault the teardown or leave the remaining views
		// attached.
		Assert.AreEqual(1, fixture.View.CloseCount);
		Assert.AreEqual(1, secondView.CloseCount);
	}

	[TestMethod]
	public async Task StopAsync_IsIdempotentClosesViewsAndRejectsNewOperations()
	{
		await using var fixture = new CoordinatorTestHost();
		await fixture.OpenViewAsync();

		Task first = fixture.Coordinator.StopAsync();
		Task second = fixture.Coordinator.StopAsync();

		Assert.AreSame(first, second);
		await first;

		Assert.AreEqual(1, fixture.View.CloseCount);

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			fixture.Coordinator.OpenAsync(fixture.DocumentPath, s_openOptions, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task Documents_ExposesTrackedSnapshotsFromStore()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot snapshot = await fixture.OpenViewAsync();

		IReadOnlyList<DocumentSnapshot> snapshots = fixture.Coordinator.Documents.GetSnapshotsUnderDirectory(fixture.DirectoryPath);

		Assert.HasCount(1, snapshots);
		Assert.AreEqual(snapshot.DocumentId, snapshots[0].DocumentId);
		Assert.AreEqual(snapshot.Version, snapshots[0].Version);
	}

	[TestMethod]
	public async Task Constructor_InheritsStorePathComparisonWhenNoOverrideIsSupplied()
	{
		await using var fixture = new CoordinatorTestHost(options: new DocumentStoreOptions { PathComparison = LocalPathComparisonPolicy.CaseSensitive });

		DocumentSnapshot first = await fixture.OpenViewAsync();
		string caseVariantPath = Path.Combine(fixture.DirectoryPath, "DOCUMENT.txt");

		var secondView = new FakeCoordinatorView(fixture, "second-view");

		DocumentViewCoordinatorOpenResult second = await fixture.Coordinator.OpenWithViewAsync(
			filePath: caseVariantPath,
			options: s_openOptions,
			view: secondView,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, second.Outcome);
		Assert.AreNotEqual(first.DocumentId, second.Snapshot!.DocumentId);

		// A mutation of the first document must not refresh the case-variant view: the coordinator uses the
		// case-sensitive policy of the store instead of the operating-system default.
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(new(first.DocumentKey, first.DocumentId, first.Version), "edited", first.FileFormat)
		);

		Assert.IsNotNull(replaced.StoreResult);
		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult.Outcome);
		Assert.AreEqual(1, fixture.View.RefreshCount);
		Assert.AreEqual(0, secondView.RefreshCount);
		Assert.AreEqual(second.Snapshot.DocumentId, secondView.DocumentId);
	}

	[TestMethod]
	public async Task ReplaceAndDiscard_WithACanceledToken_ReportCanceledBeforeTheStoreIsReached()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot snapshot = await fixture.OpenViewAsync();

		var identity = new DocumentRequestIdentity(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version);
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(identity, "edited", snapshot.FileFormat),
			cancellation.Token
		);

		DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discarded = await fixture.Coordinator.DiscardAsync(
			new DocumentDiscardRequest(identity),
			cancellation.Token
		);

		Assert.AreEqual(DocumentMutationOutcome.Canceled, replaced.StoreResult?.Outcome);
		Assert.AreEqual(snapshot.Version, replaced.StoreResult?.Snapshot?.Version);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, replaced.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.Canceled, discarded.StoreResult.Outcome);
		Assert.AreEqual(snapshot.Version, discarded.StoreResult.Snapshot?.Version);
		Assert.IsFalse(discarded.StoreResult.Applied);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(snapshot.DocumentId, out DocumentSnapshot? current));
		Assert.AreEqual(snapshot.Version, current?.Version);
		Assert.AreEqual(snapshot.Content, current?.Content);
	}

	[TestMethod]
	public async Task Rename_IdentitySynchronizationRekeysViewForLaterOperations()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot snapshot = await fixture.OpenViewAsync();
		string destinationPath = Path.Combine(fixture.DirectoryPath, "renamed.txt");

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await fixture.Coordinator.RenameAsync(
			new DocumentRenameRequest(
				new(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version),
				snapshot.OnDiskStamp,
				destinationPath
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.StoreResult.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, renamed.ViewSynchronization.Outcome);
		Assert.AreEqual(renamed.StoreResult.Snapshot!.DocumentId, fixture.View.DocumentId);

		// The view is now tracked under the destination id and its new version, so a later mutation
		// must still find it as a peer instead of leaving it attached to the old identity.
		int refreshBefore = fixture.View.RefreshCount;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(
				new(renamed.StoreResult.Snapshot.DocumentKey, renamed.StoreResult.Snapshot.DocumentId, renamed.StoreResult.Snapshot.Version),
				"after rename",
				renamed.StoreResult.Snapshot.FileFormat
			)
		);

		Assert.IsNotNull(replaced.StoreResult);
		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult.Outcome);
		Assert.AreEqual(refreshBefore + 1, fixture.View.RefreshCount);
		Assert.AreEqual("after rename", fixture.View.Text);
	}

	[TestMethod]
	public async Task DirectoryRename_SucceedsAndRekeysSynchronizedView()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot snapshot = await fixture.OpenViewAsync();
		using var destination = new TemporaryDirectory();
		string destinationPath = Path.Combine(destination.Path, "moved");

		DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult> result = await fixture.Coordinator.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(fixture.DirectoryPath, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, result.StoreResult?.Outcome);
		Assert.IsNotNull(result.StoreResult);
		Assert.HasCount(1, result.StoreResult.Snapshots);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, result.ViewSynchronization.Outcome);
		Assert.IsEmpty(result.ViewSynchronization.Issues);

		string movedDocumentPath = Path.Combine(destinationPath, "document.txt");

		Assert.AreEqual(Path.GetFullPath(movedDocumentPath), result.StoreResult!.Snapshots[0].DocumentId);
		Assert.AreEqual(result.StoreResult!.Snapshots[0].DocumentId, fixture.View.DocumentId);
		Assert.IsTrue(File.Exists(movedDocumentPath));
		Assert.IsFalse(File.Exists(fixture.DocumentPath));

		// The view is tracked under the moved document's new identity, so a later mutation still
		// reaches it.
		int refreshBefore = fixture.View.RefreshCount;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(
				new(
					result.StoreResult!.Snapshots[0].DocumentKey,
					result.StoreResult!.Snapshots[0].DocumentId,
					result.StoreResult!.Snapshots[0].Version
				),

				"after move",
				result.StoreResult!.Snapshots[0].FileFormat
			)
		);

		Assert.IsNotNull(replaced.StoreResult);
		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult.Outcome);
		Assert.AreEqual(refreshBefore + 1, fixture.View.RefreshCount);
		Assert.AreEqual("after move", fixture.View.Text);
	}

	[TestMethod]
	public async Task StopAsync_WaitsForActiveOperationToFinish()
	{
		var fileSystem = new GatedDocumentFileSystem(new LocalDocumentFileSystem());
		await using var fixture = new CoordinatorTestHost(fileSystem);

		DocumentSnapshot snapshot = await fixture.OpenViewAsync();

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.DeleteEntered.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

		// The delete holds the active-operation registration, so the stop must wait for it instead of
		// detaching views while the operation is still running.
		Task stop = fixture.Coordinator.StopAsync();
		Assert.IsFalse(stop.IsCompleted);

		fileSystem.ReleaseDelete();
		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await delete;
		await stop;

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, result.StoreResult?.Outcome);
		Assert.AreEqual(1, fixture.View.CloseCount);
	}

	// Owns a temporary directory with one document file, the store, and a coordinator whose dispatch
	// shapes model the delegate contract: inline, deferred completion, throwing, and a dedicated
	// single-threaded pump that runs actions on its own thread.
	private sealed class CoordinatorTestHost : IAsyncDisposable
	{
		private readonly TemporaryDirectory _tempDirectory;
		private readonly BlockingCollection<(Action Action, TaskCompletionSource Completion)>? _pumpQueue;
		private readonly Thread? _pumpThread;

		private int _dispatchDepth;

		public CoordinatorTestHost(
			IDocumentFileSystem? fileSystem = null,
			DocumentStoreOptions? options = null,
			bool deferredDispatch = false,
			bool throwingDispatch = false,
			bool pumpDispatch = false,
			Func<Action, Task>? customDispatch = null,
			Func<IDocumentStore, IDocumentStore>? wrapStore = null
		)
		{
			_tempDirectory = new TemporaryDirectory();
			DirectoryPath = _tempDirectory.Path;
			DocumentPath = Path.Combine(DirectoryPath, "document.txt");
			File.WriteAllText(DocumentPath, "initial");
			Store = new DocumentStore(fileSystem ?? new LocalDocumentFileSystem(options?.PathComparison), options);

			Func<Action, Task> dispatch;

			if (customDispatch is not null)
			{
				dispatch = customDispatch;
			}
			else if (throwingDispatch)
			{
				dispatch = RunThrowing;
			}
			else if (deferredDispatch)
			{
				dispatch = RunDeferred;
			}
			else if (pumpDispatch)
			{
				_pumpQueue = [];
				_pumpThread = new Thread(RunPump) { IsBackground = true, Name = "views-test-pump" };
				_pumpThread.Start();
				dispatch = RunOnPump;
			}
			else
			{
				dispatch = RunInline;
			}

			Dispatcher = new ScriptedUiDispatcher(dispatch, Posted.Add);
			Coordinator = new DocumentViewCoordinator(wrapStore?.Invoke(Store) ?? Store, Dispatcher);
			View = new FakeCoordinatorView(this);
		}

		/// <summary>The dispatcher the coordinator was constructed with.</summary>
		public IUiDispatcher Dispatcher { get; }

		public string DirectoryPath { get; }

		public string DocumentPath { get; }

		public int PumpThreadId { get; private set; }

		public DocumentStore Store { get; }

		public DocumentViewCoordinator Coordinator { get; }

		/// <summary>The actions the coordinator posted to the dispatcher, such as the rethrow of a handler fault.</summary>
		public List<Action> Posted { get; } = [];

		public FakeCoordinatorView View { get; }

		/// <summary>
		/// Whether the fixture's inline dispatcher faults before running an action, so tests can pin how the coordinator reports a delegate
		/// that violates the contract.
		/// </summary>
		public bool FailDispatch { get; set; }

		public bool IsInsideDispatch => _dispatchDepth > 0;

		public async Task<DocumentSnapshot> OpenViewAsync()
		{
			DocumentViewCoordinatorOpenResult result = await Coordinator.OpenWithViewAsync(DocumentPath, s_openOptions, View);

			Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, result.Outcome);
			return result.Snapshot!;
		}

		// Discard acknowledges the views of a clean document, which returns NoChange without
		// touching the file. The failing refresh records the view as unsynchronized.
		public async Task MarkViewUnsynchronizedAsync(DocumentSnapshot snapshot)
		{
			View.FailRefresh = true;

			DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discard = await Coordinator.DiscardAsync(
				new DocumentDiscardRequest(new(snapshot.DocumentKey, snapshot.DocumentId, snapshot.Version))
			);

			View.FailRefresh = false;

			Assert.AreEqual(DocumentMutationOutcome.NoChange, discard.StoreResult.Outcome);
		}

		/// <summary>
		/// Starts an open of a competing view from the fixture view's delete-lease callback, which is the window between the coordinator's
		/// view capture and the store operation. The returned task completes when the attach finished; an operation that reached its store call
		/// always triggered it.
		/// </summary>
		public Task<DocumentViewCoordinatorOpenResult> AttachViewDuringDeleteLease(FakeCoordinatorView view)
		{
			TaskCompletionSource<DocumentViewCoordinatorOpenResult> attach = new(TaskCreationOptions.RunContinuationsAsynchronously);

			View.OnDeleteLeaseEntered = () =>
			{
				if (!attach.Task.IsCompleted)
					_ = AttachAsync();
			};

			return attach.Task;

			async Task AttachAsync()
			{
				try
				{
					attach.TrySetResult(await Coordinator.OpenWithViewAsync(DocumentPath, s_openOptions, view));
				}
				catch (Exception exception)
				{
					attach.TrySetException(exception);
				}
			}
		}

		public async ValueTask DisposeAsync()
		{
			try
			{
				await Coordinator.DisposeAsync();
			}
			catch (InvalidOperationException)
			{
				// A test may deliberately fault the dispatcher during teardown; the coordinator stays stopped
				// and the fixture still releases the store and the temporary directory.
			}

			await Store.DisposeAsync();

			if (_pumpQueue is not null)
			{
				_pumpQueue.CompleteAdding();
				_pumpThread!.Join();
				_pumpQueue.Dispose();
			}

			_tempDirectory.Dispose();
		}

		private Task RunInline(Action action)
		{
			ThrowIfDispatchFails();
			_dispatchDepth++;

			try
			{
				action();
			}
			finally
			{
				_dispatchDepth--;
			}

			return Task.CompletedTask;
		}

		// Completes asynchronously after running the action, which is the dispatcher shape the
		// constructor contract allows in addition to the inline one.
		private async Task RunDeferred(Action action)
		{
			ThrowIfDispatchFails();
			_dispatchDepth++;

			try
			{
				await Task.Yield();
				action();
			}
			finally
			{
				_dispatchDepth--;
			}
		}

		// Violates the delegate contract by faulting before the action runs; tests pin how the
		// coordinator reports that fault.
		private Task RunThrowing(Action action) => throw new InvalidOperationException("The dispatch delegate cannot run the action.");

		// Runs the action on the fixture's dedicated pump thread; the returned task completes after the
		// action ran, which is the shape a real single-threaded UI host provides.
		private Task RunOnPump(Action action)
		{
			TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
			_pumpQueue!.Add((action, completion));
			return completion.Task;
		}

		private void RunPump()
		{
			PumpThreadId = Environment.CurrentManagedThreadId;

			foreach ((Action action, TaskCompletionSource completion) in _pumpQueue!.GetConsumingEnumerable())
			{
				_dispatchDepth++;

				try
				{
					action();
				}
				finally
				{
					_dispatchDepth--;
					completion.TrySetResult();
				}
			}
		}

		private void ThrowIfDispatchFails()
		{
			if (FailDispatch)
				throw new InvalidOperationException("The dispatch delegate cannot run the action.");
		}
	}
}
