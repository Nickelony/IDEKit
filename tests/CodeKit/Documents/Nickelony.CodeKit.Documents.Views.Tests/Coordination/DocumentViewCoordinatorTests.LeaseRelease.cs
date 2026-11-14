using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task RenameDirectoryAsync_ALeaseReleaseFailure_StaysRecordedAndBlocksALaterDelete()
	{
		await using var fixture = new CoordinatorTestHost();
		await fixture.OpenViewAsync();
		using var destination = new TemporaryDirectory();
		fixture.View.FailDeleteLeaseRelease = true;

		// The view stays attached to the moved document, so the failed release is recorded as the view's state and not only reported.
		DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult> renamed = await fixture.Coordinator.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(fixture.DirectoryPath, Path.Combine(destination.Path, "moved")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, renamed.ViewSynchronization.Outcome);

		fixture.View.FailDeleteLeaseRelease = false;
		DocumentSnapshot moved = renamed.StoreResult!.Snapshots[0];

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(moved.Identity, moved.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.IsNull(deleted.StoreResult);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, deleted.ViewSynchronization.Outcome);
		Assert.Contains(fixture.View.ViewId, ViewIdsOf(deleted.ViewSynchronization));
	}
}
