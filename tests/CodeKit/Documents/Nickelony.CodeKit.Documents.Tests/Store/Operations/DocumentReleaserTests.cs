using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the releaser directly: the removal, the identity checks and the refusals of a dirty or held document.
/// </summary>
[TestClass]
public sealed class DocumentReleaserTests
{
	private static DocumentCloseRequest ReleaseOf(LogicalDocument document) => new(StoreCollaboratorsTestHost.IdentityOf(document));

	private static bool IsTracked(StoreCollaboratorsTestHost host, LogicalDocument document) =>
		host.Locked(tracker => tracker.TryGetDocument(document.DocumentUri, out _));

	[TestMethod]
	public void Release_OfACleanDocument_StopsTrackingItAndReturnsTheSnapshotBeforeTheRemoval()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");

		DocumentCloseResult result = host.Releaser.Release(ReleaseOf(document));

		Assert.AreEqual(DocumentCloseOutcome.Closed, result.Outcome);
		Assert.AreEqual(StoreCollaboratorsTestHost.IdentityOf(document), result.RequestedIdentity);
		Assert.AreEqual("content", result.Snapshot!.Content);
		Assert.IsFalse(IsTracked(host, document));
	}

	[TestMethod]
	public void Release_OfADocumentWithUnsavedChanges_KeepsItAndReportsUnsavedChanges()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		host.Edit(document, "changed");

		DocumentCloseResult result = host.Releaser.Release(ReleaseOf(document));

		Assert.AreEqual(DocumentCloseOutcome.UnsavedChanges, result.Outcome);
		Assert.IsTrue(result.Snapshot!.IsDirty);
		Assert.IsTrue(IsTracked(host, document));
	}

	[TestMethod]
	public void Release_ForAnUnknownDocument_ReportsDocumentNotFound()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		var identity = new DocumentRequestIdentity(document.DocumentKey, TestDocumentUris.Of("other"), 0);

		DocumentCloseResult result = host.Releaser.Release(new DocumentCloseRequest(identity));

		Assert.AreEqual(DocumentCloseOutcome.DocumentNotFound, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.IsTrue(IsTracked(host, document));
	}

	[TestMethod]
	public void Release_ForAnotherInstanceOfThePath_ReportsStaleDocumentInstance()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		var identity = new DocumentRequestIdentity(new DocumentKey(Guid.NewGuid()), document.DocumentUri, document.Version);

		DocumentCloseResult result = host.Releaser.Release(new DocumentCloseRequest(identity));

		Assert.AreEqual(DocumentCloseOutcome.StaleInstance, result.Outcome);
		Assert.AreEqual(document.DocumentKey, result.Snapshot!.DocumentKey);
		Assert.IsTrue(IsTracked(host, document));
	}

	[TestMethod]
	public void Release_AgainstAnOutdatedVersion_ReportsStaleDocument()
	{
		var host = new StoreCollaboratorsTestHost();

		LogicalDocument document = host.AddDocument("doc");
		DocumentCloseRequest request = ReleaseOf(document);

		host.Edit(document, "changed");

		DocumentCloseResult result = host.Releaser.Release(request);

		Assert.AreEqual(DocumentCloseOutcome.StaleVersion, result.Outcome);
		Assert.IsTrue(IsTracked(host, document));
	}

	[TestMethod]
	public void Release_WhileAFileOperationHoldsTheGate_ReportsOperationInProgressBeforeLookingAtTheText()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		host.Edit(document, "changed");
		Assert.IsTrue(document.DiskOperationGate.Wait(0, CancellationToken.None));

		DocumentCloseResult result = host.Releaser.Release(ReleaseOf(document));

		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, result.Outcome);
		Assert.IsTrue(IsTracked(host, document));
	}

	[TestMethod]
	public void Release_AfterTheStopBegan_ThrowsObjectDisposed()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		host.Stop();

		Assert.ThrowsExactly<ObjectDisposedException>(() => host.Releaser.Release(ReleaseOf(document)));
	}
}
