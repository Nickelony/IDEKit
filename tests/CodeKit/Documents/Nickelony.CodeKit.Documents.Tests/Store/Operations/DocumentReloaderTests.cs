using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the reloader directly: what a reload adopts from the disk, and when it reports a conflict instead.
/// </summary>
[TestClass]
public sealed class DocumentReloaderTests
{
	private static readonly FileStamp s_stampA = StoreCollaboratorsTestHost.StampOf("a");
	private static readonly FileStamp s_stampB = StoreCollaboratorsTestHost.StampOf("b");

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task ReloadAsync_ForACleanDocument_AdoptsTheDiskContent()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);
		host.FileSystem.OnRead = (_, _) => Task.FromResult(FileReadResult.FromContent("disk", TestSnapshots.FileFormat, s_stampB));

		DocumentReloadResult result = await host
			.Reloader.ReloadAsync(new DocumentReloadRequest(StoreCollaboratorsTestHost.IdentityOf(document)), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, result.Outcome);
		Assert.AreEqual("disk", document.Content);
		Assert.AreEqual("disk", document.PersistedContent);
		Assert.AreEqual(s_stampB, document.OnDiskStamp);
		Assert.AreEqual(1, document.Version);
		Assert.AreEqual(1, document.DiskOperationGate.CurrentCount);
	}

	[TestMethod]
	public async Task ReloadAsync_ForACleanDocumentWithTheTrackedStamp_ReportsUnchanged()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);
		host.FileSystem.OnRead = (_, _) => Task.FromResult(FileReadResult.FromContent("text", TestSnapshots.FileFormat, s_stampA));

		DocumentReloadResult result = await host
			.Reloader.ReloadAsync(new DocumentReloadRequest(StoreCollaboratorsTestHost.IdentityOf(document)), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentReloadOutcome.Unchanged, result.Outcome);
		Assert.AreEqual(0, document.Version);
	}

	[TestMethod]
	public async Task ReloadAsync_ForADirtyDocument_HoldsTheGateDuringTheCaptureAndReportsTheConflictWithoutAdopting()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);
		host.Edit(document, "changed");
		int gateCountDuringCapture = -1;

		host.FileSystem.OnCaptureStamp = (_, _) =>
		{
			gateCountDuringCapture = document.DiskOperationGate.CurrentCount;
			return Task.FromResult(s_stampB);
		};

		DocumentReloadResult result = await host
			.Reloader.ReloadAsync(new DocumentReloadRequest(StoreCollaboratorsTestHost.IdentityOf(document)), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(s_stampB, result.ObservedOnDiskStamp);
		Assert.AreEqual(0, gateCountDuringCapture);
		Assert.AreEqual(1, document.DiskOperationGate.CurrentCount);
		Assert.AreEqual("changed", document.Content);
		Assert.AreEqual(s_stampA, document.OnDiskStamp);
		Assert.IsEmpty(host.Stop());
	}

	[TestMethod]
	public async Task ReloadAsync_ForADirtyDocumentWhoseGateIsHeld_ReportsOperationInProgressWithoutCapturing()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument("doc", s_stampA);
		host.Edit(document, "changed");

		Assert.IsTrue(document.DiskOperationGate.Wait(0));

		DocumentReloadResult result = await host
			.Reloader.ReloadAsync(new DocumentReloadRequest(StoreCollaboratorsTestHost.IdentityOf(document)), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentReloadOutcome.OperationInProgress, result.Outcome);
		Assert.IsEmpty(host.FileSystem.Calls);
		Assert.AreEqual(0, document.DiskOperationGate.CurrentCount);
	}
}
