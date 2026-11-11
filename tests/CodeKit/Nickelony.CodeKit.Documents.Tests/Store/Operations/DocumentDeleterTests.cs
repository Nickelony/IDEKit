using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>Covers the deleter directly: what a delete removes and the delete reservation each exit releases.</summary>
[TestClass]
public sealed class DocumentDeleterTests
{
	private static readonly string s_root = Path.Combine(Path.GetTempPath(), "deleter-tests");

	private static readonly FileStamp s_stampA = StoreCollaboratorsTestHost.StampOf("a");
	private static readonly FileStamp s_stampB = StoreCollaboratorsTestHost.StampOf("b");

	public required TestContext TestContext { get; set; }

	private static string PathOf(string name) => Path.Combine(s_root, name);

	[TestMethod]
	public async Task DeleteAsync_RemovesTheFileAndTheDocumentAndReleasesTheDeleteReservation()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument(PathOf("a.txt"), s_stampA);

		DocumentDeleteResult result = await host
			.Deleter.DeleteAsync(new DocumentDeleteRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, result.Outcome);
		Assert.IsFalse(host.Locked(tracker => tracker.TryGetDocument(TestDocumentUris.Of(PathOf("a.txt")), out _)));
		Assert.IsFalse(host.Locked(tracker => tracker.IsDeleteActive(document)));
		Assert.IsEmpty(host.Stop());
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheFileSystemReportsAConflict_KeepsTheDocumentTrackedAndReleasesTheReservation()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument(PathOf("a.txt"), s_stampA);

		host.FileSystem.OnDelete = (_, _, _) => Task.FromResult(new FileDeleteResult(FileDeleteOutcome.ExternalFileConflict, s_stampB));

		DocumentDeleteResult result = await host
			.Deleter.DeleteAsync(new DocumentDeleteRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDeleteOutcome.ExternalFileConflict, result.Outcome);
		Assert.IsTrue(host.Locked(tracker => tracker.TryGetDocument(TestDocumentUris.Of(PathOf("a.txt")), out _)));
		Assert.IsFalse(host.Locked(tracker => tracker.IsDeleteActive(document)));
		Assert.AreEqual(1, document.DiskOperationGate.CurrentCount);
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheFileSystemThrows_ReportsDeleteFailed()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument(PathOf("a.txt"), s_stampA);
		host.FileSystem.OnDelete = (_, _, _) => throw new IOException("busy");

		DocumentDeleteResult result = await host
			.Deleter.DeleteAsync(new DocumentDeleteRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.IsFalse(host.Locked(tracker => tracker.IsDeleteActive(document)));
	}
}
