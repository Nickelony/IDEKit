using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the persister directly: what a commit writes and installs, and how an external conflict resolves.
/// </summary>
[TestClass]
public sealed class DocumentPersisterTests
{
	private static readonly FileStamp s_stampA = StoreCollaboratorsTestHost.StampOf("a");
	private static readonly FileStamp s_stampB = StoreCollaboratorsTestHost.StampOf("b");

	public required TestContext TestContext { get; set; }

	private static DocumentSaveRequest CommitOf(LogicalDocument document, FileStamp expected) =>
		new(StoreCollaboratorsTestHost.IdentityOf(document), expected);

	[TestMethod]
	public async Task CommitAsync_ForADirtyDocument_WritesTheContentAndInstallsTheBaseline()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);
		host.Edit(document, "changed");

		host.FileSystem.OnWrite = (_, _, _, _) => Task.FromResult(new FileWriteResult(FileWriteOutcome.Replaced, s_stampB));

		DocumentSaveResult result = await host
			.Persister.SaveAsync(CommitOf(document, s_stampA), forceWrite: false, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentSaveOutcome.Saved, result.Outcome);
		Assert.AreEqual("changed", document.SavedContent);
		Assert.AreEqual(s_stampB, document.OnDiskStamp);
		Assert.IsFalse(document.IsDirty);
		Assert.AreEqual(1, document.DiskOperationGate.CurrentCount);
	}

	[TestMethod]
	public async Task CommitAsync_ForACleanDocumentWhoseFileExists_WritesNothing()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);

		DocumentSaveResult result = await host
			.Persister.SaveAsync(CommitOf(document, s_stampA), forceWrite: false, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentSaveOutcome.Saved, result.Outcome);
		Assert.IsEmpty(host.FileSystem.Calls);
	}

	[TestMethod]
	public async Task CommitAsync_ForACleanDocument_ReportsAConflictWhenTheExpectedStampDiffers()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);

		DocumentSaveResult result = await host
			.Persister.SaveAsync(CommitOf(document, s_stampB), forceWrite: false, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentSaveOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(s_stampA, result.ObservedOnDiskStamp);
		Assert.IsEmpty(host.FileSystem.Calls);
	}

	[TestMethod]
	public async Task CommitAsync_WithForceWrite_WritesACleanDocument()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);

		host.FileSystem.OnWrite = (_, _, _, _) => Task.FromResult(new FileWriteResult(FileWriteOutcome.Replaced, s_stampB));

		DocumentSaveResult result = await host
			.Persister.SaveAsync(CommitOf(document, s_stampA), forceWrite: true, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentSaveOutcome.Saved, result.Outcome);
		Assert.HasCount(1, host.FileSystem.Calls);
	}

	[TestMethod]
	public async Task CommitAsync_WhenTheWriteThrows_ReportsWriteFailedAndReleasesTheGate()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);
		host.Edit(document, "changed");
		host.FileSystem.OnWrite = (_, _, _, _) => throw new IOException("disk full");

		DocumentSaveResult result = await host
			.Persister.SaveAsync(CommitOf(document, s_stampA), forceWrite: false, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentSaveOutcome.WriteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.WriteFailed, result.Failure?.Code);
		Assert.AreEqual(1, document.DiskOperationGate.CurrentCount);
		Assert.IsEmpty(host.Stop());
	}

	[TestMethod]
	public async Task ResolveExternalConflictAsync_WithDisk_AdoptsTheContentOfTheObservedStamp()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);
		host.Edit(document, "changed");
		host.FileSystem.OnRead = (_, _) => Task.FromResult(FileReadResult.FromContent("disk", TestSnapshots.FileFormat, s_stampB));

		var request = new DocumentConflictResolutionRequest(
			StoreCollaboratorsTestHost.IdentityOf(document),
			s_stampB,
			DocumentConflictResolutionMode.ResolveWithDisk
		);

		DocumentConflictResolutionResult result = await host
			.Persister.ResolveExternalConflictAsync(request, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, result.Outcome);
		Assert.AreEqual("disk", document.Content);
		Assert.IsFalse(document.IsDirty);
	}

	[TestMethod]
	public async Task ResolveExternalConflictAsync_WithDiskThatChangedAgain_ReportsTheConflictAndKeepsTheContent()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);
		host.Edit(document, "changed");
		host.FileSystem.OnRead = (_, _) => Task.FromResult(FileReadResult.FromContent("disk", TestSnapshots.FileFormat, s_stampB));

		var request = new DocumentConflictResolutionRequest(
			StoreCollaboratorsTestHost.IdentityOf(document),
			s_stampA,
			DocumentConflictResolutionMode.ResolveWithDisk
		);

		DocumentConflictResolutionResult result = await host
			.Persister.ResolveExternalConflictAsync(request, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual("changed", document.Content);
	}

	[TestMethod]
	public async Task ResolveExternalConflictAsync_WithLogical_WritesTheContentOverTheDisk()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);
		host.Edit(document, "changed");

		host.FileSystem.OnWrite = (_, _, _, _) => Task.FromResult(new FileWriteResult(FileWriteOutcome.Replaced, s_stampB));

		var request = new DocumentConflictResolutionRequest(
			StoreCollaboratorsTestHost.IdentityOf(document),
			s_stampA,
			DocumentConflictResolutionMode.ResolveWithLogical
		);

		DocumentConflictResolutionResult result = await host
			.Persister.ResolveExternalConflictAsync(request, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithLogical, result.Outcome);
		Assert.AreEqual(s_stampB, document.OnDiskStamp);
	}

	[TestMethod]
	public async Task ResolveExternalConflictAsync_WithAnUndefinedChoice_ThrowsBeforeTouchingTheDocument()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);
		host.Edit(document, "changed");

		var request = new DocumentConflictResolutionRequest(
			StoreCollaboratorsTestHost.IdentityOf(document),
			s_stampA,
			(DocumentConflictResolutionMode)99
		);

		await Assert
			.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
				host.Persister.ResolveExternalConflictAsync(request, TestContext.CancellationToken)
			)
			.ConfigureAwait(false);

		Assert.AreEqual("changed", document.Content);
		Assert.IsEmpty(host.FileSystem.Calls);
	}
}
