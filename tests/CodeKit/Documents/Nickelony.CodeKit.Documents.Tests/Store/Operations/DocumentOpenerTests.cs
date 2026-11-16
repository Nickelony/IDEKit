using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the opener directly: the load, the join of a concurrent open, the rejected paths and the stop.
/// </summary>
[TestClass]
public sealed class DocumentOpenerTests
{
	private static readonly string s_path = Path.Combine(Path.GetTempPath(), "opener-tests", "a.txt");

	private static readonly DocumentOpenOptions s_options = new() { NoBomEncodings = [TextEncoding.Utf8], NewFileFormat = TestSnapshots.FileFormat };

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task OpenAsync_ForAnExistingFile_TracksTheDocumentWithTheFileContent()
	{
		var host = new StoreCollaboratorsTestHost();
		FileStamp stamp = StoreCollaboratorsTestHost.StampOf("a");
		host.FileSystem.OnRead = (_, _) => Task.FromResult(FileReadResult.FromContent("text", TestSnapshots.FileFormat, stamp));

		DocumentOpenResult result = await host.Opener.OpenAsync(s_path, s_options, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("text", result.Snapshot?.Content);
		Assert.AreEqual(stamp, result.Snapshot?.OnDiskStamp);
		Assert.IsTrue(host.Locked(tracker => tracker.TryGetDocument(result.Snapshot!.DocumentUri, out _)));
		Assert.IsEmpty(host.Stop());
	}

	[TestMethod]
	public async Task OpenAsync_ForAnOpenDocument_ReportsAlreadyOpenWithoutReadingAgain()
	{
		var host = new StoreCollaboratorsTestHost();

		await host.Opener.OpenAsync(s_path, s_options, TestContext.CancellationToken).ConfigureAwait(false);
		DocumentOpenResult second = await host.Opener.OpenAsync(s_path, s_options, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentOpenOutcome.AlreadyOpen, second.Outcome);
		Assert.HasCount(1, host.FileSystem.Calls);
	}

	[TestMethod]
	public async Task OpenAsync_ForAMissingFileThatMustExist_ReportsNotFoundAndTracksNothing()
	{
		var host = new StoreCollaboratorsTestHost();
		DocumentOpenOptions options = s_options with { CreateIfMissing = false };

		DocumentOpenResult result = await host.Opener.OpenAsync(s_path, options, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentOpenOutcome.NotFound, result.Outcome);
		Assert.IsEmpty(host.Locked(tracker => tracker.Documents.ToList()));
	}

	[TestMethod]
	public async Task OpenAsync_ForADirectory_ReportsIsDirectory()
	{
		var host = new StoreCollaboratorsTestHost();
		host.FileSystem.OnRead = (_, _) => Task.FromResult(FileReadResult.Directory);

		DocumentOpenResult result = await host.Opener.OpenAsync(s_path, s_options, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentOpenOutcome.IsDirectory, result.Outcome);
	}

	[TestMethod]
	public async Task OpenAsync_WhenTheReadFails_ReportsLoadFailedAndReleasesTheReservation()
	{
		var host = new StoreCollaboratorsTestHost();
		host.FileSystem.OnRead = (_, _) => throw new UnauthorizedAccessException("denied");

		DocumentOpenResult result = await host.Opener.OpenAsync(s_path, s_options, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure?.Code);
		Assert.IsEmpty(host.Locked(tracker => tracker.GetOpenReservationTasks()));
	}

	[TestMethod]
	public async Task OpenAsync_ForABlankPath_ReportsInvalidPath()
	{
		var host = new StoreCollaboratorsTestHost();

		DocumentOpenResult result = await host.Opener.OpenAsync(" ", s_options, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(DocumentOpenOutcome.InvalidPath, result.Outcome);
		Assert.IsEmpty(host.FileSystem.Calls);
	}

	[TestMethod]
	public async Task OpenAsync_AfterTheStopBegan_ThrowsObjectDisposed()
	{
		var host = new StoreCollaboratorsTestHost();
		host.Stop();

		await Assert
			.ThrowsExactlyAsync<ObjectDisposedException>(() => host.Opener.OpenAsync(s_path, s_options, TestContext.CancellationToken))
			.ConfigureAwait(false);
	}
}
