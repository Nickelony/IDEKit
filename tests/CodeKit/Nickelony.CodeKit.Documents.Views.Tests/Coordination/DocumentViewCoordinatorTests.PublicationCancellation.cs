using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task PublishPendingEditsAsync_ATokenCanceledBeforeTheCall_ReportsCanceledAndAsksNoViewToPublish()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new PublishingView("publisher");

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view)).Snapshot!;
		view.Type("edited");

		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(opened.DocumentId, cancellation.Token);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Canceled, published.ViewSynchronization.Outcome);
		Assert.IsEmpty(published.ViewSynchronization.Issues);
		Assert.IsNull(published.Snapshot);
		Assert.IsTrue(view.HasPendingEdits);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(opened.DocumentId, out DocumentSnapshot? current));
		Assert.AreEqual(opened.Content, current.Content);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_ATokenCanceledWhileTheViewsPublish_ReportsCanceledBeforeTheFinalCheck()
	{
		using var cancellation = new CancellationTokenSource();
		await using var fixture = new CoordinatorTestHost();

		var view = new PublishingView("publisher") { OnPublish = cancellation.Cancel };

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view)).Snapshot!;
		view.Type("edited");

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(opened.DocumentId, cancellation.Token);

		// The view raised its edits before the cancellation, so the store holds them although the call reports no publication.
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Canceled, published.ViewSynchronization.Outcome);
		Assert.IsNull(published.Snapshot);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(opened.DocumentId, out DocumentSnapshot? current));
		Assert.AreEqual("edited", current.Content);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_ATokenCanceledWhileAnApplyIsInFlight_ReportsCanceledWithoutWaitingForIt()
	{
		var dispatch = new QueuedDispatch();
		await using var fixture = new CoordinatorTestHost(customDispatch: dispatch.Invoke);

		using var cancellation = new CancellationTokenSource();
		using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(10));

		try
		{
			Task<DocumentViewCoordinatorOpenResult> opening = fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, fixture.View);
			await dispatch.RunUntilCompletedAsync(opening, deadline.Token);

			DocumentSnapshot opened = (await opening).Snapshot!;

			// The store applied the text at once, and the acknowledgment waits for the dispatcher, so the apply is in flight.
			fixture.View.RaiseApply(ReplaceRequest(opened, "published"));
			await dispatch.WaitForCountAsync(1, deadline.Token);

			Task<DocumentViewCoordinatorPublicationResult> publishing = fixture.Coordinator.PublishPendingEditsAsync(opened.DocumentId, cancellation.Token);

			// The pending actions are the acknowledgment of the apply and the publication of the views; the dispatcher runs the second first.
			await dispatch.WaitForCountAsync(2, deadline.Token);
			dispatch.RunAt(1);

			// Only a publication that bypassed the held dispatcher could complete here, and a loaded thread pool can delay such a bug, so the wait is long.
			await Task.Delay(500, deadline.Token);

			Assert.IsFalse(publishing.IsCompleted);

			await cancellation.CancelAsync();

			// The operation raises its queued changes through the dispatcher before it completes, and the acknowledgment of the apply stays pending.
			await dispatch.RunNewestUntilCompletedAsync(publishing, deadline.Token);

			DocumentViewCoordinatorPublicationResult published = await publishing;

			Assert.AreEqual(DocumentViewSynchronizationOutcome.Canceled, published.ViewSynchronization.Outcome);
			Assert.IsNull(published.Snapshot);
			Assert.AreEqual(1, dispatch.Count);
		}
		finally
		{
			dispatch.RunInlineFromNow();
		}
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_ATokenCanceledOnceTheFinalCheckStarted_ReturnsThePublishedResult()
	{
		using var cancellation = new CancellationTokenSource();

		int dispatches = 0;
		bool armed = false;

		await using var fixture = new CoordinatorTestHost(customDispatch: action =>
		{
			action();

			// The first action of a publication has the views publish and the second is the final check.
			if (armed && ++dispatches == 2)
				cancellation.Cancel();

			return Task.CompletedTask;
		});

		var view = new PublishingView("publisher");

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view)).Snapshot!;
		armed = true;

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(opened.DocumentId, cancellation.Token);

		Assert.IsTrue(cancellation.IsCancellationRequested);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.AreEqual(opened.Version, published.Snapshot?.Version);
	}

	[TestMethod]
	public async Task ReloadHooks_ATokenCanceledBeforeTheReload_ReportACanceledReloadInsteadOfAReloadThatTheViewsBlocked()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new PublishingView("publisher");

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view)).Snapshot!;

		// A canceled publication asks no view to publish, so the view still holds text the store does not have.
		view.Type("edited");

		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		var hooks = DocumentViewReloadHooksFactory.Create(
			fixture.Coordinator,
			fixture.Dispatcher,
			(_, _) => Task.FromResult<DocumentConflictResolutionMode?>(null)
		);

		DocumentReloadResult reloaded = await hooks.ReloadDocument(opened.DocumentId, cancellation.Token);

		Assert.AreEqual(DocumentReloadOutcome.Canceled, reloaded.Outcome);
		Assert.AreEqual(opened.DocumentId, reloaded.Snapshot?.DocumentId);
		Assert.IsTrue(view.HasPendingEdits);
	}

	// A dispatcher that holds each action until the test runs it, so a test decides which acknowledgment of the coordinator is still pending.
	private sealed class QueuedDispatch
	{
		private readonly List<(Action Action, TaskCompletionSource Completion)> _pending = [];

		private bool _inline;

		internal int Count
		{
			get
			{
				lock (_pending)
					return _pending.Count;
			}
		}

		internal Task Invoke(Action action)
		{
			if (_inline)
			{
				action();
				return Task.CompletedTask;
			}

			TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

			lock (_pending)
				_pending.Add((action, completion));

			return completion.Task;
		}

		internal void RunAt(int index)
		{
			(Action Action, TaskCompletionSource Completion) next;

			lock (_pending)
			{
				next = _pending[index];
				_pending.RemoveAt(index);
			}

			next.Action();
			next.Completion.TrySetResult();
		}

		internal async Task WaitForCountAsync(int count, CancellationToken cancellationToken)
		{
			while (Count < count)
				await Task.Delay(1, cancellationToken);
		}

		internal async Task RunUntilCompletedAsync(Task task, CancellationToken cancellationToken)
		{
			while (!task.IsCompleted)
			{
				if (Count > 0)
					RunAt(0);
				else
					await Task.Delay(1, cancellationToken);
			}
		}

		// Runs the newest pending action while another one is pending, so the oldest action never runs.
		internal async Task RunNewestUntilCompletedAsync(Task task, CancellationToken cancellationToken)
		{
			while (!task.IsCompleted)
			{
				if (Count > 1)
					RunAt(Count - 1);
				else
					await Task.Delay(1, cancellationToken);
			}
		}

		// The teardown of a test runs every action that is still pending, and later ones run at once.
		internal void RunInlineFromNow()
		{
			_inline = true;

			while (Count > 0)
				RunAt(0);
		}
	}
}
