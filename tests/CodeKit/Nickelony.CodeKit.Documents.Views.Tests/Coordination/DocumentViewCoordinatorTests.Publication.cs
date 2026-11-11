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
		var view = new FakePublishingView("publisher");

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view)).Snapshot!;
		view.Type("edited");

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(
			opened.DocumentUri,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.IsFalse(view.HasPendingEdits);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual("edited", current.Content);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_AViewThatCannotPublish_IsReportedAsBlocking()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();
		fixture.View.HasPendingEdits = true;

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(
			opened.DocumentUri,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, published.ViewSynchronization.Outcome);
		Assert.AreEqual(fixture.View.ViewId, published.ViewSynchronization.Issues.Single().ViewId);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_AViewThatThrows_IsReportedWithItsFailure()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new FakePublishingView("publisher") { ThrowOnPublish = true };

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view)).Snapshot!;

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(
			opened.DocumentUri,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, published.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewPublishFailed, published.ViewSynchronization.Issues.Single().Failure?.Code);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_AnotherSpellingOfThePath_ReachesTheViews()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new FakePublishingView("publisher");

		DocumentSnapshot opened = (await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view)).Snapshot!;
		view.Type("edited");

		string otherSpelling = Path.Combine(fixture.DirectoryPath, ".", Path.GetFileName(fixture.DocumentPath));

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(otherSpelling),
			TestContext.CancellationToken
		);

		Assert.AreNotEqual(opened.DocumentUri.LocalPath, otherSpelling);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current));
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
			opened.DocumentUri,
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
}
