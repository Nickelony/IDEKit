using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the closer directly: the removal, the identity checks and the refusals of a dirty or held document.
/// </summary>
[TestClass]
public sealed class DocumentCloserTests
{
	private static DocumentCloseRequest CloseOf(LogicalDocument document) => new(StoreCollaboratorsTestHost.IdentityOf(document));

	private static bool IsTracked(StoreCollaboratorsTestHost host, LogicalDocument document) =>
		host.Locked(tracker => tracker.TryGetDocument(document.DocumentUri, out _));

	[TestMethod]
	public void Close_OfACleanDocument_StopsTrackingItAndReturnsTheSnapshotBeforeTheRemoval()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");

		DocumentCloseResult result = host.Closer.Close(CloseOf(document));

		Assert.AreEqual(DocumentCloseOutcome.Closed, result.Outcome);
		Assert.AreEqual(StoreCollaboratorsTestHost.IdentityOf(document), result.RequestedIdentity);
		Assert.AreEqual("content", result.Snapshot!.Content);
		Assert.IsFalse(IsTracked(host, document));
	}

	[TestMethod]
	public void Close_OfADocumentWithUnsavedChanges_KeepsItAndReportsUnsavedChanges()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		host.Edit(document, "changed");

		DocumentCloseResult result = host.Closer.Close(CloseOf(document));

		Assert.AreEqual(DocumentCloseOutcome.UnsavedChanges, result.Outcome);
		Assert.IsTrue(result.Snapshot!.IsDirty);
		Assert.IsTrue(IsTracked(host, document));
	}

	[TestMethod]
	public void Close_ForAnUnknownDocument_ReportsDocumentNotFound()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		var identity = new DocumentRequestIdentity(document.DocumentKey, TestDocumentUris.Of("other"), 0);

		DocumentCloseResult result = host.Closer.Close(new DocumentCloseRequest(identity));

		Assert.AreEqual(DocumentCloseOutcome.DocumentNotFound, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.IsTrue(IsTracked(host, document));
	}

	[TestMethod]
	public void Close_ForAnotherInstanceOfThePath_ReportsStaleInstance()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		var identity = new DocumentRequestIdentity(new DocumentKey(Guid.NewGuid()), document.DocumentUri, document.Version);

		DocumentCloseResult result = host.Closer.Close(new DocumentCloseRequest(identity));

		Assert.AreEqual(DocumentCloseOutcome.StaleInstance, result.Outcome);
		Assert.AreEqual(document.DocumentKey, result.Snapshot!.DocumentKey);
		Assert.IsTrue(IsTracked(host, document));
	}

	[TestMethod]
	public void Close_AgainstAnOutdatedVersion_ReportsStaleVersion()
	{
		var host = new StoreCollaboratorsTestHost();

		LogicalDocument document = host.AddDocument("doc");
		DocumentCloseRequest request = CloseOf(document);

		host.Edit(document, "changed");

		DocumentCloseResult result = host.Closer.Close(request);

		Assert.AreEqual(DocumentCloseOutcome.StaleVersion, result.Outcome);
		Assert.IsTrue(IsTracked(host, document));
	}

	[TestMethod]
	public void Close_WhileAFileOperationHoldsTheGate_ReportsOperationInProgressBeforeLookingAtTheText()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		host.Edit(document, "changed");
		Assert.IsTrue(document.DiskOperationGate.Wait(0, CancellationToken.None));

		DocumentCloseResult result = host.Closer.Close(CloseOf(document));

		Assert.AreEqual(DocumentCloseOutcome.OperationInProgress, result.Outcome);
		Assert.IsTrue(IsTracked(host, document));
	}

	[TestMethod]
	public void Close_AfterTheStopBegan_ThrowsObjectDisposed()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		host.Stop();

		Assert.ThrowsExactly<ObjectDisposedException>(() => host.Closer.Close(CloseOf(document)));
	}
}
