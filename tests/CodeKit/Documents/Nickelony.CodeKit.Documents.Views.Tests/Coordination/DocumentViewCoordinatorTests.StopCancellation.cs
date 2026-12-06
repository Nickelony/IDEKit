using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// A view that ends a call by throwing the cancellation of its token did not fail: the stop of the coordinator ended the call. Where the store was
// already changed, the operation reports an issue of kind Failed whose failure has the code of a cancellation instead of the code of a failed view.
// A lease acquisition that the stop ended comes before the store, so the delete, the folder delete or the folder rename end with their own Canceled
// outcome, and the leases that were acquired are rolled back.
public sealed partial class DocumentViewCoordinatorTests
{
	private static string AcknowledgeApply => nameof(GatedDocumentView.AcknowledgeApplyAsync);

	[TestMethod]
	public async Task StopAsync_WhileAViewRefreshes_ReportsAFailedIssueWithTheCanceledCode()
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
	public async Task StopAsync_WhileAViewAcknowledgesAnIdentityChange_ReportsAFailedIssueWithTheCanceledCode()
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
	public async Task StopAsync_WhileAViewAcknowledgesADiscard_ReportsAFailedIssueWithTheCanceledCode()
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
	public async Task StopAsync_WhileAViewAcquiresADeleteLease_EndsTheDeleteCanceledAndRollsTheAcquiredLeasesBack()
	{
		await using var fixture = new CoordinatorTestHost();

		(GatedDocumentView leased, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "leased");
		(GatedDocumentView stuck, _) = await AttachSecondViewAsync(fixture, "stuck", AcquireLease);

		stuck.HonorsCancellation = true;

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await stuck.StartedAsync(AcquireLease);
		await fixture.Coordinator.StopAsync().WaitAsync(s_viewTimeout);

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await delete.WaitAsync(s_viewTimeout);

		// The delete is canceled and names no blocking or failed view: the stop ended the acquisition before the store was reached.
		Assert.AreEqual(DocumentDeleteOutcome.Canceled, deleted.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, deleted.ViewSynchronization.Outcome);
		Assert.IsEmpty(deleted.ViewSynchronization.Issues);
		Assert.IsTrue(File.Exists(fixture.DocumentPath));

		// The lease that the first view acquired was rolled back, and the stuck one never held one.
		Assert.AreEqual(0, leased.LeaseDepth);
		Assert.AreEqual(1, leased.ReleaseCount);
		Assert.AreEqual(0, stuck.LeaseDepth);
	}

	[TestMethod]
	public async Task StopAsync_WhileAViewAcquiresADeleteLeaseForAFolderDelete_EndsTheDeleteCanceled()
	{
		await using var fixture = new CoordinatorTestHost();

		(string directory, GatedDocumentView view) = await AttachInFolderAsync(fixture, "removed", AcquireLease);

		Task<DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult>> delete = fixture.Coordinator.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(directory),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);
		await fixture.Coordinator.StopAsync().WaitAsync(s_viewTimeout);

		DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult> deleted = await delete.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentFolderDeleteOutcome.Canceled, deleted.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, deleted.ViewSynchronization.Outcome);
		Assert.IsTrue(Directory.Exists(directory));
		Assert.AreEqual(0, view.LeaseDepth);
	}

	[TestMethod]
	public async Task StopAsync_WhileAViewAcquiresADeleteLeaseForAFolderRename_EndsTheRenameCanceled()
	{
		await using var fixture = new CoordinatorTestHost();
		using var destination = new TemporaryFolder();

		(string directory, GatedDocumentView view) = await AttachInFolderAsync(fixture, "moved", AcquireLease);

		string destinationPath = Path.Combine(destination.Path, "moved");

		Task<DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult>> rename = fixture.Coordinator.RenameFolderAsync(
			new DocumentFolderRenameRequest(directory, destinationPath),
			TestContext.CancellationToken
		);

		await view.StartedAsync(AcquireLease);
		await fixture.Coordinator.StopAsync().WaitAsync(s_viewTimeout);

		DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult> renamed = await rename.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentFolderRenameOutcome.Canceled, renamed.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, renamed.ViewSynchronization.Outcome);
		Assert.IsTrue(Directory.Exists(directory));
		Assert.IsFalse(Directory.Exists(destinationPath));
		Assert.AreEqual(0, view.LeaseDepth);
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

	// Attaches a second view to the document of the fixture, then makes the named members complete later.
	private async Task<(GatedDocumentView View, DocumentSnapshot Snapshot)> AttachSecondViewAsync(
		CoordinatorTestHost fixture,
		string viewId,
		params string[] yieldOn
	)
	{
		var view = new GatedDocumentView(viewId) { HonorsCancellation = true };

		DocumentViewCoordinatorOpenResult opened = await StartOpen(fixture, view).WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);

		view.GateOn(yieldOn);
		return (view, opened.Snapshot!);
	}

	// Attaches a view to a document inside a new folder of the fixture, then makes the named members complete later, and honors the cancellation.
	private async Task<(string Directory, GatedDocumentView View)> AttachInFolderAsync(
		CoordinatorTestHost fixture,
		string folderName,
		params string[] yieldOn
	)
	{
		string directory = Path.Combine(fixture.FolderPath, folderName);

		Directory.CreateDirectory(directory);

		string path = Path.Combine(directory, "inside.txt");

		await File.WriteAllTextAsync(path, "inside", TestContext.CancellationToken);

		var view = new GatedDocumentView("stuck") { HonorsCancellation = true };

		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenWithViewAsync(
			filePath: path,
			view,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);

		view.GateOn(yieldOn);
		return (directory, view);
	}

	private static void AssertCanceledIssue(DocumentViewSynchronizationResult synchronization, string viewId)
	{
		DocumentViewSynchronizationIssue issue = Assert.ContainsSingle(synchronization.Issues);

		Assert.AreEqual(viewId, issue.ViewId);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, issue.Failure?.Code);
		Assert.IsInstanceOfType<OperationCanceledException>(issue.Failure?.Exception);
	}
}
