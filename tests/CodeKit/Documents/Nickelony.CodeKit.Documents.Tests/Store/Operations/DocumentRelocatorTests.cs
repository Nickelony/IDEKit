using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the relocator directly: the retarget of a rename and a save-as, and the reservations each one releases.
/// </summary>
[TestClass]
public sealed class DocumentRelocatorTests
{
	private static readonly string s_root = Path.Combine(Path.GetTempPath(), "relocator-tests");

	private static readonly FileStamp s_stampA = StoreCollaboratorsTestHost.StampOf("a");
	private static readonly FileStamp s_stampB = StoreCollaboratorsTestHost.StampOf("b");

	public required TestContext TestContext { get; set; }

	private static string PathOf(string name) => Path.Combine(s_root, name);

	[TestMethod]
	public async Task RenameAsync_MovesTheFileAndRetargetsTheDocument()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument(PathOf("old.txt"), s_stampA);
		FileStamp moved = s_stampA with { LastWriteTimeUtc = DateTime.UnixEpoch.AddDays(1) };
		host.FileSystem.OnMove = (_, _, _, _) => Task.FromResult(new FileMoveResult(FileMoveOutcome.Moved, moved));

		DocumentRenameResult result = await host
			.Relocator.RenameAsync(
				new DocumentRenameRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA, PathOf("new.txt")),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(PathOf("new.txt"), document.DocumentUri.LocalPath);
		Assert.AreEqual(moved, document.OnDiskStamp);
		Assert.IsTrue(host.Locked(tracker => tracker.TryGetDocument(TestDocumentUris.Of(PathOf("new.txt")), out _)));
		Assert.IsFalse(host.Locked(tracker => tracker.TryGetDocument(TestDocumentUris.Of(PathOf("old.txt")), out _)));

		AssertReleased(host, document, PathOf("new.txt"));
	}

	[TestMethod]
	public async Task RenameAsync_HandsTheIdentityPolicyOfTheStoreToTheFileSystem()
	{
		var identity = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };
		var host = new StoreCollaboratorsTestHost(identity);

		LogicalDocument document = host.AddDocument(PathOf("old.txt"), s_stampA);

		await host
			.Relocator.RenameAsync(
				new DocumentRenameRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA, PathOf("new.txt")),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreSame(identity, Assert.ContainsSingle(host.FileSystem.MoveIdentities));
	}

	[TestMethod]
	public async Task RenameAsync_ToTheDocumentsOwnId_ReportsUnchangedWithoutTakingTheGate()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument(PathOf("same.txt"), s_stampA);

		DocumentRenameResult result = await host
			.Relocator.RenameAsync(
				new DocumentRenameRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA, PathOf("same.txt")),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentRenameOutcome.Unchanged, result.Outcome);
		Assert.IsEmpty(host.FileSystem.Calls);
		Assert.AreEqual(1, document.DiskOperationGate.CurrentCount);
	}

	[TestMethod]
	public async Task RenameAsync_ToATrackedDestination_ReportsDestinationTracked()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument(PathOf("a.txt"), s_stampA);
		host.AddDocument(PathOf("b.txt"), s_stampB);

		DocumentRenameResult result = await host
			.Relocator.RenameAsync(
				new DocumentRenameRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA, PathOf("b.txt")),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentRenameOutcome.DestinationTracked, result.Outcome);
		Assert.AreEqual(PathOf("a.txt"), document.DocumentUri.LocalPath);
	}

	[TestMethod]
	public async Task RenameAsync_OfADocumentWhoseFileIsMissing_RetargetsWithoutMovingAndKeepsTheMissingStamp()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument(PathOf("draft.txt"));

		DocumentRenameResult result = await host
			.Relocator.RenameAsync(
				new DocumentRenameRequest(StoreCollaboratorsTestHost.IdentityOf(document), FileStamp.Missing, PathOf("final.txt")),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual(FileStamp.Missing, document.OnDiskStamp);
		Assert.DoesNotContain(call => call.StartsWith("Move", StringComparison.Ordinal), host.FileSystem.Calls);
	}

	[TestMethod]
	public async Task RenameAsync_WhenTheMoveThrows_ReportsMoveFailedAndReleasesTheReservation()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument(PathOf("old.txt"), s_stampA);
		host.FileSystem.OnMove = (_, _, _, _) => throw new IOException("locked");

		DocumentRenameResult result = await host
			.Relocator.RenameAsync(
				new DocumentRenameRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA, PathOf("new.txt")),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentRenameOutcome.MoveFailed, result.Outcome);
		Assert.AreEqual(PathOf("old.txt"), document.DocumentUri.LocalPath);

		AssertReleased(host, document, PathOf("new.txt"));
	}

	[TestMethod]
	public async Task SaveAsAsync_ToANewPath_WritesTheContentAndRetargetsTheDocument()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument(PathOf("a.txt"), s_stampA);
		host.Edit(document, "changed");
		host.FileSystem.OnCaptureStamp = (path, _) => Task.FromResult(path == PathOf("a.txt") ? s_stampA : FileStamp.Missing);

		host.FileSystem.OnWrite = (_, _, _, _) => Task.FromResult(new FileWriteResult(FileWriteOutcome.Replaced, s_stampB));

		DocumentSaveAsResult result = await host
			.Relocator.SaveAsAsync(
				new DocumentSaveAsRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA, PathOf("b.txt")),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, result.Outcome);
		Assert.AreEqual(PathOf("b.txt"), document.DocumentUri.LocalPath);
		Assert.AreEqual("changed", document.SavedContent);
		Assert.AreEqual(s_stampB, document.OnDiskStamp);

		AssertReleased(host, document, PathOf("b.txt"));
	}

	[TestMethod]
	public async Task SaveAsAsync_InPlace_ReservesNoDestinationAndWritesOverTheSourceStamp()
	{
		var host = new StoreCollaboratorsTestHost();

		LogicalDocument document = host.AddDocument(PathOf("a.txt"), s_stampA);
		FileStamp expectedByWrite = FileStamp.Missing;

		host.FileSystem.OnCaptureStamp = (_, _) => Task.FromResult(s_stampA);

		host.FileSystem.OnWrite = (_, _, expected, _) =>
		{
			expectedByWrite = expected;
			return Task.FromResult(new FileWriteResult(FileWriteOutcome.Replaced, s_stampB));
		};

		DocumentSaveAsResult result = await host
			.Relocator.SaveAsAsync(
				new DocumentSaveAsRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA, PathOf("a.txt")),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, result.Outcome);
		Assert.AreEqual(expectedByWrite, StoreCollaboratorsTestHost.StampOf("a"));
		Assert.AreEqual(PathOf("a.txt"), document.DocumentUri.LocalPath);
	}

	[TestMethod]
	public async Task SaveAsAsync_ToAnExistingFile_ReportsDestinationExistsWithoutWriting()
	{
		var host = new StoreCollaboratorsTestHost();
		LogicalDocument document = host.AddDocument(PathOf("a.txt"), s_stampA);
		host.FileSystem.OnCaptureStamp = (path, _) => Task.FromResult(path == PathOf("a.txt") ? s_stampA : s_stampB);

		DocumentSaveAsResult result = await host
			.Relocator.SaveAsAsync(
				new DocumentSaveAsRequest(StoreCollaboratorsTestHost.IdentityOf(document), s_stampA, PathOf("b.txt")),
				TestContext.CancellationToken
			)
			.ConfigureAwait(false);

		Assert.AreEqual(DocumentSaveAsOutcome.DestinationExists, result.Outcome);
		Assert.DoesNotContain(call => call.StartsWith("Write", StringComparison.Ordinal), host.FileSystem.Calls);

		AssertReleased(host, document, PathOf("b.txt"));
	}

	// Asserts that an exit released what the operation published: the gate, the destination reservation and the registration.
	private static void AssertReleased(StoreCollaboratorsTestHost host, LogicalDocument document, string destinationId)
	{
		Assert.AreEqual(1, document.DiskOperationGate.CurrentCount);
		Assert.IsFalse(host.Locked(tracker => tracker.IsDestinationUnavailable(TestDocumentUris.Of(destinationId))));
		Assert.IsEmpty(host.Stop());
	}
}
