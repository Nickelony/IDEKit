using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the replacer directly: the content swap, the identity checks and the refusals while a file operation holds
/// the document.
/// </summary>
[TestClass]
public sealed class LogicalContentReplacerTests
{
	private static DocumentReplaceRequest ReplaceOf(LogicalDocument document, string content) =>
		new(StoreCollaboratorsTestHost.IdentityOf(document), content, TestSnapshots.FileFormat);

	[TestMethod]
	public void Replace_WithNewContent_ChangesTheDocumentAndAdvancesItsVersion()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");

		DocumentMutationResult result = host.Replacer.Replace(ReplaceOf(document, "changed"));

		Assert.AreEqual(DocumentMutationOutcome.Changed, result.Outcome);
		Assert.AreEqual("changed", document.Content);
		Assert.AreEqual(1, document.Version);
		Assert.IsTrue(document.IsDirty);
	}

	[TestMethod]
	public void Replace_WithTheSameContentAndFormat_ReportsNoChange()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");

		DocumentMutationResult result = host.Replacer.Replace(ReplaceOf(document, document.Content));

		Assert.AreEqual(DocumentMutationOutcome.NoChange, result.Outcome);
		Assert.AreEqual(0, document.Version);
	}

	[TestMethod]
	public void Replace_ForAnUnknownDocument_ReportsDocumentNotFound()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		var identity = new DocumentRequestIdentity(document.DocumentKey, TestDocumentUris.Of("other"), 0);

		DocumentMutationResult result = host.Replacer.Replace(new DocumentReplaceRequest(identity, "x", TestSnapshots.FileFormat));

		Assert.AreEqual(DocumentMutationOutcome.DocumentNotFound, result.Outcome);
	}

	[TestMethod]
	public void Replace_AgainstAnOutdatedVersion_ReportsStaleDocument()
	{
		var host = new StoreCollaboratorsTestHost();

		LogicalDocument document = host.AddDocument("doc");
		DocumentReplaceRequest request = ReplaceOf(document, "first");

		host.Replacer.Replace(request);

		DocumentMutationResult result = host.Replacer.Replace(request);

		Assert.AreEqual(DocumentMutationOutcome.StaleDocument, result.Outcome);
	}

	[TestMethod]
	public void Replace_WhileADeleteIsInFlight_ReportsOperationInProgress()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		host.Locked(tracker => tracker.ReserveDelete(document));

		DocumentMutationResult result = host.Replacer.Replace(ReplaceOf(document, "changed"));

		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, result.Outcome);
		Assert.AreEqual("content", document.Content);
	}

	[TestMethod]
	public void Discard_OfADirtyDocument_RestoresThePersistedContentAsTheNewBaseline()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		host.Edit(document, "changed");

		DocumentMutationResult result = host.Replacer.Discard(new DocumentDiscardRequest(StoreCollaboratorsTestHost.IdentityOf(document)));

		Assert.AreEqual(DocumentMutationOutcome.Changed, result.Outcome);
		Assert.AreEqual("content", document.Content);
		Assert.AreEqual(document.Version, document.PersistedVersion);
		Assert.IsFalse(document.IsDirty);
	}

	[TestMethod]
	public void Discard_OfACleanDocument_ReportsNoChange()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");

		DocumentMutationResult result = host.Replacer.Discard(new DocumentDiscardRequest(StoreCollaboratorsTestHost.IdentityOf(document)));

		Assert.AreEqual(DocumentMutationOutcome.NoChange, result.Outcome);
	}

	[TestMethod]
	public void Discard_WhileAFileOperationHoldsTheGate_ReportsOperationInProgress()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		host.Edit(document, "changed");
		Assert.IsTrue(document.DiskOperationGate.Wait(0, CancellationToken.None));

		DocumentMutationResult result = host.Replacer.Discard(new DocumentDiscardRequest(StoreCollaboratorsTestHost.IdentityOf(document)));

		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, result.Outcome);
		Assert.AreEqual("changed", document.Content);
	}

	[TestMethod]
	public void Discard_AfterTheStopBegan_ThrowsObjectDisposed()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc");
		host.Stop();

		Assert.ThrowsExactly<ObjectDisposedException>(() =>
			host.Replacer.Discard(new DocumentDiscardRequest(StoreCollaboratorsTestHost.IdentityOf(document)))
		);
	}
}
