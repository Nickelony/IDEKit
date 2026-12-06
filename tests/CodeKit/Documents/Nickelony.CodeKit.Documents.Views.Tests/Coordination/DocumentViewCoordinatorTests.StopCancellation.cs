using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// A view that ends a call by throwing the cancellation of its token did not fail: the stop of the coordinator ended the call, and the issue that the
// operation reports carries the code of a cancellation instead of the code of a failed view.
public sealed partial class DocumentViewCoordinatorTests
{
	private static string AcknowledgeApply => nameof(GatedDocumentView.AcknowledgeApplyAsync);

	[TestMethod]
	public async Task StopAsync_WhileAViewRefreshes_ReportsTheViewAsCanceledNotAsFailed()
	{
		await using var fixture = new CoordinatorTestHost();

		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "stuck", Refresh);

		view.HonorsCancellation = true;

		Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> replace = fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, "edited", snapshot.FileFormat),
			TestContext.CancellationToken
		);

		await view.StartedAsync(Refresh);
		await fixture.Coordinator.StopAsync().WaitAsync(s_viewTimeout);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await replace.WaitAsync(s_viewTimeout);

		AssertCanceledIssue(replaced.ViewSynchronization, "stuck");
	}

	[TestMethod]
	public async Task StopAsync_WhileAViewAcknowledgesAnIdentityChange_ReportsTheViewAsCanceledNotAsFailed()
	{
		await using var fixture = new CoordinatorTestHost();

		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "stuck", AcknowledgeIdentity);

		view.HonorsCancellation = true;

		Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> rename = fixture.Coordinator.RenameAsync(
			new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, Path.Combine(fixture.FolderPath, "renamed.txt")),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcknowledgeIdentity);
		await fixture.Coordinator.StopAsync().WaitAsync(s_viewTimeout);

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await rename.WaitAsync(s_viewTimeout);

		AssertCanceledIssue(renamed.ViewSynchronization, "stuck");
	}

	[TestMethod]
	public async Task StopAsync_WhileAViewAcknowledgesADiscard_ReportsTheViewAsCanceledNotAsFailed()
	{
		await using var fixture = new CoordinatorTestHost();

		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "stuck");

		// A change the view never published makes the discard a mutation that the view acknowledges.
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> changed = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, "edited", snapshot.FileFormat),
			TestContext.CancellationToken
		);

		view.GateOn(AcknowledgeApply);
		view.HonorsCancellation = true;

		DocumentSnapshot edited = changed.StoreResult!.Snapshot!;

		Task<DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>> discard = fixture.Coordinator.DiscardAsync(
			new DocumentDiscardRequest(edited.Identity),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcknowledgeApply);
		await fixture.Coordinator.StopAsync().WaitAsync(s_viewTimeout);

		DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discarded = await discard.WaitAsync(s_viewTimeout);

		AssertCanceledIssue(discarded.ViewSynchronization, "stuck");
	}

	[TestMethod]
	public async Task StopAsync_WhileAViewAcquiresADeleteLease_ReportsTheViewAsCanceledNotAsFailed()
	{
		await using var fixture = new CoordinatorTestHost();

		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "stuck", AcquireLease);

		view.HonorsCancellation = true;

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);
		await fixture.Coordinator.StopAsync().WaitAsync(s_viewTimeout);

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await delete.WaitAsync(s_viewTimeout);

		Assert.IsNull(deleted.StoreResult);
		Assert.IsTrue(File.Exists(fixture.DocumentPath));

		AssertCanceledIssue(deleted.ViewSynchronization, "stuck");
	}

	[TestMethod]
	public async Task AViewThatThrowsACancellationOfAnotherTokenWhileItRefreshes_StillFailed()
	{
		await using var fixture = new CoordinatorTestHost();

		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "stuck", Refresh);

		Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> replace = fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, "edited", snapshot.FileFormat),
			TestContext.CancellationToken
		);

		await view.StartedAsync(Refresh);

		// The coordinator did not stop, so the view ended the call for a reason of its own, which is a failure of the view.
		view.Fault(Refresh, new OperationCanceledException(new CancellationToken(canceled: true)));

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await replace.WaitAsync(s_viewTimeout);

		DocumentViewSynchronizationIssue issue = Assert.ContainsSingle(replaced.ViewSynchronization.Issues);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, replaced.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewRefreshFailed, issue.Failure?.Code);
	}

	private static void AssertCanceledIssue(DocumentViewSynchronizationResult synchronization, string viewId)
	{
		DocumentViewSynchronizationIssue issue = Assert.ContainsSingle(synchronization.Issues);

		Assert.AreEqual(viewId, issue.ViewId);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, issue.Failure?.Code);
		Assert.IsInstanceOfType<OperationCanceledException>(issue.Failure?.Exception);
	}
}
