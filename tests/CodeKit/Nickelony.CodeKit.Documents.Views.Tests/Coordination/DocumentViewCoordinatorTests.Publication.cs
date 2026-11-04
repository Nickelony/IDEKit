using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Reloading;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task PublishPendingEditsAsync_PublishesTheHeldBackText_AndCompletesOnceTheStoreAppliedIt()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new PublishingView("publisher");

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view)).Snapshot!;
		view.Type("edited");

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(
			opened.DocumentId,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.IsFalse(view.HasPendingEdits);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(opened.DocumentId, out DocumentSnapshot? current));
		Assert.AreEqual("edited", current.Content);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_AViewThatCannotPublish_IsReportedAsBlocking()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();
		fixture.View.HasPendingEdits = true;

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(
			opened.DocumentId,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, published.ViewSynchronization.Outcome);
		Assert.AreEqual(fixture.View.ViewId, published.ViewSynchronization.Issues.Single().ViewId);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_AViewThatThrows_IsReportedWithItsFailure()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new PublishingView("publisher") { ThrowOnPublish = true };

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view)).Snapshot!;

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(
			opened.DocumentId,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, published.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewPublishFailed, published.ViewSynchronization.Issues.Single().Failure?.Code);
	}

	[TestMethod]
	public async Task ReloadHooks_PublishTheHeldBackText_SoAChangedFileUnderItIsAConflict_ThatTheDecisionResolves()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new PublishingView("publisher");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view);

		view.Type("typed");
		File.WriteAllText(fixture.DocumentPath, "changed on disk");

		DocumentReloadOutcome? decided = null;

		var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
			fixture.Store,

			DocumentViewReloadHooksFactory.Create(
				fixture.Coordinator,
				fixture.Dispatcher,

				(conflict, _) =>
				{
					decided = conflict.Outcome;
					return Task.FromResult<DocumentConflictResolutionMode?>(DocumentConflictResolutionMode.ResolveWithDisk);
				}
			)
		);

		reloads.QueueFiles([fixture.DocumentPath]);
		await reloads.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		// Without the publication the store would see a clean document and reload over the typed text without asking.
		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, decided);
		Assert.AreEqual("changed on disk", view.Text);
		Assert.IsFalse(view.HasPendingEdits);
	}

	[TestMethod]
	public async Task ReloadHooks_ANullDecision_KeepsTheConflictAndReportsIt()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new PublishingView("publisher");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view);

		view.Type("typed");
		File.WriteAllText(fixture.DocumentPath, "changed on disk");

		var reported = new List<DocumentReloadResult>();

		var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
			fixture.Store,

			DocumentViewReloadHooksFactory.Create(
				coordinator: fixture.Coordinator,
				dispatcher: fixture.Dispatcher,
				decideConflict: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null),

				reportFailure: (result, _) =>
				{
					reported.Add(result);
					return Task.CompletedTask;
				}
			)
		);

		reloads.QueueFiles([fixture.DocumentPath]);
		await reloads.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, reported.Single().Outcome);
		Assert.AreEqual("typed", view.Text);
	}

	[TestMethod]
	public async Task ReloadHooks_ThePromptOfAPassStartedOffTheDispatcher_StartsOnTheDispatcherThread()
	{
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);
		var view = new PublishingView("publisher");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view);

		view.Type("typed");
		File.WriteAllText(fixture.DocumentPath, "changed on disk");

		int promptThreadId = -1;

		var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
			fixture.Store,

			DocumentViewReloadHooksFactory.Create(
				fixture.Coordinator,
				fixture.Dispatcher,

				(_, _) =>
				{
					promptThreadId = Environment.CurrentManagedThreadId;
					return Task.FromResult<DocumentConflictResolutionMode?>(DocumentConflictResolutionMode.ResolveWithDisk);
				}
			)
		);

		reloads.QueueFiles([fixture.DocumentPath]);
		await reloads.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		// The pass runs on the test thread and on the pool, and the prompt of a host shows a dialog, so it must reach the views' thread.
		Assert.AreNotEqual(-1, promptThreadId);
		Assert.AreEqual(fixture.PumpThreadId, promptThreadId);
		Assert.AreEqual("changed on disk", view.Text);
	}

	[TestMethod]
	public async Task ReloadHooks_TheFailureReportOfACallOffTheDispatcher_StartsOnTheDispatcherThread()
	{
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);
		int reportThreadId = -1;

		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			coordinator: fixture.Coordinator,
			dispatcher: fixture.Dispatcher,
			decideConflict: (_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null),

			reportFailure: (_, _) =>
			{
				reportThreadId = Environment.CurrentManagedThreadId;
				return Task.CompletedTask;
			}
		);

		await hooks.ReportReloadFailure!(CreateConflict(fixture), TestContext.CancellationToken);

		Assert.AreNotEqual(Environment.CurrentManagedThreadId, reportThreadId);
		Assert.AreEqual(fixture.PumpThreadId, reportThreadId);
	}

	[TestMethod]
	public async Task ReloadHooks_ADispatcherThatCompletesWithoutRunningTheCall_FaultsTheHook()
	{
		await using var fixture = new CoordinatorTestHost();
		bool decided = false;

		FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
			fixture.Coordinator,
			new ScriptedUiDispatcher(_ => Task.CompletedTask),

			(_, _) =>
			{
				decided = true;
				return Task.FromResult<DocumentConflictResolutionMode?>(null);
			}
		);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => hooks.DecideReload!(CreateConflict(fixture), TestContext.CancellationToken));

		Assert.IsFalse(decided);
	}

	[TestMethod]
	public async Task ReloadHooks_ANullArgument_Throws()
	{
		await using var fixture = new CoordinatorTestHost();

		static Task<DocumentConflictResolutionMode?> decide(DocumentReloadResult _1, CancellationToken _2) =>
			Task.FromResult<DocumentConflictResolutionMode?>(null);

		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentViewReloadHooksFactory.Create(null!, fixture.Dispatcher, decide));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentViewReloadHooksFactory.Create(fixture.Coordinator, null!, decide));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentViewReloadHooksFactory.Create(fixture.Coordinator, fixture.Dispatcher, null!));
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_AnotherSpellingOfThePath_ReachesTheViews()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new PublishingView("publisher");

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view)).Snapshot!;
		view.Type("edited");

		string otherSpelling = Path.Combine(fixture.DirectoryPath, ".", Path.GetFileName(fixture.DocumentPath));

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(
			otherSpelling,
			TestContext.CancellationToken
		);

		Assert.AreNotEqual(opened.DocumentId, otherSpelling);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(opened.DocumentId, out DocumentSnapshot? current));
		Assert.AreEqual("edited", current.Content);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_ReadsTheSnapshotInTheActionOfTheFinalCheck()
	{
		Queue<(Action Action, TaskCompletionSource Completion)> queue = new();
		bool inline = false;

		// Once the test body ends, the dispatcher runs each action inline, so the teardown of a failed test does not wait for a pump.
		await using var fixture = new CoordinatorTestHost(customDispatch: action =>
		{
			if (inline)
			{
				action();
				return Task.CompletedTask;
			}

			TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
			queue.Enqueue((action, completion));
			return completion.Task;
		});

		Task<DocumentViewCoordinatorOpenResult> opening = fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, fixture.View);

		while (!opening.IsCompleted)
			await RunNextAsync();

		DocumentSnapshot opened = (await opening).Snapshot!;
		IDocumentViewCoordinator coordinator = fixture.Coordinator;

		Task<DocumentViewCoordinatorPublicationResult> publishing = coordinator.PublishPendingEditsAsync(
			opened.DocumentId,
			TestContext.CancellationToken
		);

		// The publication of the views, then the final check.
		await RunNextAsync();
		(Action check, TaskCompletionSource checkCompletion) = await DequeueAsync();
		check();

		// A publication that typing scheduled runs on the views' thread before the dispatcher completes the check.
		Assert.AreEqual(
			DocumentMutationOutcome.Changed,
			fixture.Store.Replace(new DocumentReplaceRequest(opened.Identity, "typed", opened.FileFormat)).Outcome
		);

		checkCompletion.TrySetResult();

		while (!publishing.IsCompleted)
			await RunNextAsync();

		DocumentViewCoordinatorPublicationResult published = await publishing;
		inline = true;

		while (queue.Count > 0)
			await RunNextAsync();

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.AreEqual(opened.Version, published.Snapshot?.Version);
		Assert.AreEqual(opened.Content, published.Snapshot?.Content);

		async Task<(Action Action, TaskCompletionSource Completion)> DequeueAsync()
		{
			(Action Action, TaskCompletionSource Completion) next;

			while (!queue.TryDequeue(out next))
				await Task.Delay(1, TestContext.CancellationToken);

			return next;
		}

		async Task RunNextAsync()
		{
			if (queue.TryDequeue(out (Action Action, TaskCompletionSource Completion) next))
			{
				next.Action();
				next.Completion.TrySetResult();
			}
			else
			{
				await Task.Delay(1, TestContext.CancellationToken);
			}
		}
	}

	private static DocumentReloadResult CreateConflict(CoordinatorTestHost fixture) =>
		new(DocumentReloadOutcome.ExternalFileConflict, new DocumentRequestIdentity(default, fixture.DocumentPath, 0), null);

	// Holds typed text back until the coordinator asks it to publish, as an editor view that publishes when typing pauses does.
	private sealed class PublishingView(string viewId) : IDocumentPublishingView
	{
		private DocumentSnapshot? _synchronized;

		public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested;

		public string ViewId => viewId;

		public DocumentKey? DocumentKey => _synchronized?.DocumentKey;

		public bool HasPendingEdits => _synchronized is not null && Text != _synchronized.Content;

		public bool HasConflict => false;

		public string Text { get; private set; } = string.Empty;

		public bool ThrowOnPublish { get; set; }

		// Runs when the coordinator asks the view to publish, before the view raises its edits.
		public Action? OnPublish { get; set; }

		public void Type(string text) => Text = text;

		public void PublishPendingEdits()
		{
			OnPublish?.Invoke();

			if (ThrowOnPublish)
				throw new InvalidOperationException("The view cannot publish.");

			if (HasPendingEdits && _synchronized is { } synchronized)
			{
				ApplyRequested?.Invoke(
					this,
					new ApplyRequestedEventArgs(new DocumentReplaceRequest(synchronized.Identity, Text, synchronized.FileFormat))
				);
			}
		}

		public DocumentViewOpenResult Open(DocumentSnapshot snapshot)
		{
			Adopt(snapshot);
			return new DocumentViewOpenResult(DocumentViewOpenOutcome.Opened);
		}

		public DocumentViewRefreshResult Refresh(DocumentSnapshot snapshot)
		{
			Adopt(snapshot);
			return new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Refreshed);
		}

		public DocumentViewIdentityResult AcknowledgeIdentity(DocumentViewIdentityChange change)
		{
			_synchronized = change.Snapshot;
			return new DocumentViewIdentityResult(DocumentViewIdentityOutcome.Updated);
		}

		public DocumentViewApplyResult AcknowledgeApply(DocumentMutationResult result)
		{
			if (result.Snapshot is { } snapshot)
				_synchronized = snapshot;

			return new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied);
		}

		public void Close() => _synchronized = null;

		private void Adopt(DocumentSnapshot snapshot)
		{
			_synchronized = snapshot;
			Text = snapshot.Content;
		}
	}
}
