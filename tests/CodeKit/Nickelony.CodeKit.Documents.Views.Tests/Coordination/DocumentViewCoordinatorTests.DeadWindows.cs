using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// A window whose thread ended while its view stayed attached refuses every call of the coordinator. The refusal fails that view only: the operation
// returns its result with the view reported as failed, and the views of the other windows are served.
public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task StopAsync_WhenTheDispatcherOfAViewHasShutDown_ClosesAndUnsubscribesTheViewOfTheOtherWindowAndRaisesTheClose()
	{
		await using var windows = new Windows();

		CoordinatorTestHost fixture = windows.Host;
		List<string> changes = RecordChanges(fixture.Coordinator);

		(GatedWindowView a, GatedWindowView b, _) = await AttachTwoWindowsAsync(windows);

		windows.WindowA.Dispose();

		await fixture.Coordinator.StopAsync().WaitAsync(s_viewTimeout);

		Assert.AreEqual(1, b.CloseCount, "The view of the window that is still open is closed.");
		Assert.AreEqual(0, a.SubscriberCount, "The view of the closed window is unsubscribed.");
		Assert.AreEqual(0, b.SubscriberCount);
		Assert.AreSequenceEqual(["Opened document.txt", "Closed document.txt"], changes);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(a));
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(b));
	}

	[TestMethod]
	public async Task ReplaceAsync_WhenTheDispatcherOfAViewHasShutDown_ReplacesTheDocumentAndReportsThatViewAsFailed()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		(_, GatedWindowView b, DocumentSnapshot snapshot) = await AttachTwoWindowsAsync(windows);

		windows.WindowA.Dispose();

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> result = await fixture.Coordinator.ReplaceAsync(
			ReplaceRequest(snapshot, "replaced"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, result.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, result.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual(["a"], ViewIdsOf(result.ViewSynchronization));

		DocumentViewSynchronizationIssue issue = result.ViewSynchronization.Issues.Single();

		Assert.AreEqual(DocumentViewSynchronizationIssueKind.Failed, issue.Kind);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewDispatcherUnavailable, issue.Failure?.Code);
		Assert.AreEqual("replaced", b.Text, "The view of the window that is still open follows the replacement.");
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_WhenTheDispatcherOfAViewHasShutDown_BlocksOnThatViewAndStillPublishesTheOther()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		(_, GatedWindowView b, _) = await AttachTwoWindowsAsync(windows);

		Assert.IsTrue(b.Type("typed"));

		windows.WindowA.Dispose();

		DocumentViewCoordinatorPublicationResult result = await fixture.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(fixture.DocumentPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, result.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual(["a"], ViewIdsOf(result.ViewSynchronization));
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewDispatcherUnavailable, result.ViewSynchronization.Issues.Single().Failure?.Code);
		Assert.AreEqual("typed", StoreSnapshotOf(fixture).Content, "The edit of the window that is still open reached the store.");
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheDispatcherOfAViewHasShutDown_BlocksOnThatViewAndReleasesTheLeaseOfTheOther()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		(_, GatedWindowView b, DocumentSnapshot snapshot) = await AttachTwoWindowsAsync(windows);

		windows.WindowA.Dispose();

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, result.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual(["a"], ViewIdsOf(result.ViewSynchronization));
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewDispatcherUnavailable, result.ViewSynchronization.Issues.Single().Failure?.Code);
		Assert.IsTrue(File.Exists(fixture.DocumentPath));
		Assert.AreEqual(0, b.LeaseDepth, "The lease of the window that is still open is released.");
	}

	[TestMethod]
	public async Task AttachViewAsync_ForAViewWhoseDispatcherHasShutDown_ReportsTheViewAsUnavailable()
	{
		await using var windows = new Windows();
		CoordinatorTestHost fixture = windows.Host;

		(GatedWindowView a, GatedWindowView b, DocumentSnapshot snapshot) = await AttachTwoWindowsAsync(windows);

		var late = new GatedWindowView("late", windows.WindowB);

		fixture.Coordinator.DetachView(a);
		fixture.Coordinator.DetachView(b);

		windows.WindowB.Dispose();

		DocumentViewCoordinatorOpenResult result = await fixture
			.Coordinator.AttachViewAsync(snapshot.DocumentUri, late, TestContext.CancellationToken)
			.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewUnavailable, result.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewDispatcherUnavailable, result.Failure?.Code);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(late));
	}
}
