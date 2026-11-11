using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	private static DocumentReplaceRequest ReplaceRequest(DocumentSnapshot snapshot, string text = "replaced") =>
		new(snapshot.Identity, text, snapshot.FileFormat);

	[TestMethod]
	public async Task ReplaceAsync_AViewWithPendingEdits_IsBlocked_AndTheStoreKeepsItsText()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();
		fixture.View.HasPendingEdits = true;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(opened),
			TestContext.CancellationToken
		);

		Assert.IsNull(replaced.StoreResult);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, replaced.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual([fixture.View.ViewId], ViewIdsOf(replaced.ViewSynchronization));
		Assert.AreEqual("initial", replaced.BlockedSnapshot?.Content);
		Assert.AreEqual(0, fixture.View.RefreshCount);
	}

	[TestMethod]
	public async Task ReplaceAsync_AViewWithAConflict_IsBlocked()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();
		fixture.View.HasConflict = true;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(opened),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, replaced.ViewSynchronization.Outcome);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual("initial", current.Content);
	}

	[TestMethod]
	public async Task ReplaceAsync_AViewWhoseStateProbeThrows_IsBlockedWithTheException()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();
		fixture.View.ThrowOnStateProbe = true;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(opened),
			TestContext.CancellationToken
		);

		DocumentViewSynchronizationIssue issue = Assert.ContainsSingle(replaced.ViewSynchronization.Issues);

		Assert.AreEqual(fixture.View.ViewId, issue.ViewId);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewStateProbeFailed, issue.Failure?.Code);
		Assert.IsInstanceOfType<InvalidOperationException>(issue.Failure?.Exception);
		Assert.IsNull(replaced.StoreResult);
	}

	[TestMethod]
	public async Task ReplaceAsync_AViewWhoseOnlyProblemIsAnEarlierFailedSynchronization_IsRefreshed()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();
		await fixture.MarkViewUnsynchronizedAsync(opened);
		int refreshes = fixture.View.RefreshCount;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(opened),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, replaced.ViewSynchronization.Outcome);
		Assert.AreEqual(refreshes + 1, fixture.View.RefreshCount);
		Assert.AreEqual("replaced", fixture.View.Text);
	}

	[TestMethod]
	public async Task ReplaceAsync_ARefreshThatFails_IsReportedUnsynchronized()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();
		fixture.View.FailRefresh = true;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(opened),
			TestContext.CancellationToken
		);

		fixture.View.FailRefresh = false;

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, replaced.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual([fixture.View.ViewId], ViewIdsOf(replaced.ViewSynchronization));
	}

	[TestMethod]
	public async Task ReplaceAsync_ADisposedStore_ThrowsObjectDisposedException_AndRefreshesNoView()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();
		await fixture.Store.DisposeAsync();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			fixture.Coordinator.ReplaceAsync(ReplaceRequest(opened), TestContext.CancellationToken)
		);

		Assert.AreEqual(0, fixture.View.RefreshCount);
	}

	[TestMethod]
	public async Task ReplaceAsync_ADispatcherThatFaultsAfterTheStoreChangedTheDocument_ReturnsTheResultAndReportsTheViews()
	{
		bool faultAfterRunning = false;

		await using var fixture = new CoordinatorTestHost(customDispatch: action =>
		{
			action();

			return faultAfterRunning
				? Task.FromException(new InvalidOperationException("The dispatcher faulted after the action."))
				: Task.CompletedTask;
		});

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		faultAfterRunning = true;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(opened),
			TestContext.CancellationToken
		);

		faultAfterRunning = false;

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, replaced.ViewSynchronization.Outcome);

		DocumentViewSynchronizationIssue issue = Assert.ContainsSingle(replaced.ViewSynchronization.Issues);

		Assert.AreEqual(fixture.View.ViewId, issue.ViewId);
		Assert.IsInstanceOfType<InvalidOperationException>(issue.Failure?.Exception);
	}

	[TestMethod]
	public async Task ReplaceAsync_TypingQueuedBehindTheReplacement_RunsAfterTheCheckTheReplacementAndTheRefresh()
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

		DocumentViewCoordinatorOpenResult open = await RunQueuedAsync(
			fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, fixture.View)
		);

		// The replacement queues its action before it returns, and the typing lands behind it on the views' thread.
		Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> replacing = fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(open.Snapshot!),
			TestContext.CancellationToken
		);

		int refreshesBeforeTyping = -1;

		queue.Enqueue(
			(
				() =>
				{
					refreshesBeforeTyping = fixture.View.RefreshCount;
					fixture.View.HasPendingEdits = true;
				},

				new TaskCompletionSource()
			)
		);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await RunQueuedAsync(replacing);
		inline = true;

		while (queue.TryDequeue(out (Action Action, TaskCompletionSource Completion) next))
		{
			next.Action();
			next.Completion.TrySetResult();
		}

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, replaced.ViewSynchronization.Outcome);
		Assert.AreEqual(1, refreshesBeforeTyping);
		Assert.AreEqual("replaced", fixture.View.Text);

		fixture.View.HasPendingEdits = false;

		// Runs the queued actions until the task completes.
		async Task<T> RunQueuedAsync<T>(Task<T> task)
		{
			while (!task.IsCompleted)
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

			return await task;
		}
	}
}
