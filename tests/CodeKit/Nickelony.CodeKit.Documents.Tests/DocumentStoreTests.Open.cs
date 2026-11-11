using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class DocumentStoreTests
{
	[TestMethod]
	public async Task OpenEquivalentPaths_UsesOneDocumentAndFirstDisplayPath()
	{
		var fileSystem = new FakeFileSystem("source", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		string firstPath = TestPath("documents", "scripts", "main.lua");
		string equivalentPath = TestPath("documents", "scripts", ".", "main.lua");

		DocumentOpenResult first = await store.OpenAsync(firstPath, s_openOptions, TestContext.CancellationToken);
		DocumentOpenResult second = await store.OpenAsync(equivalentPath, s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, first.Outcome);
		Assert.AreEqual(DocumentOpenOutcome.AlreadyOpen, second.Outcome);
		Assert.IsNotNull(first.Snapshot);
		Assert.IsNotNull(second.Snapshot);
		Assert.AreEqual(first.Snapshot.DocumentKey, second.Snapshot.DocumentKey);
		Assert.AreEqual(first.Snapshot.DocumentUri, second.Snapshot.DocumentUri);
		Assert.AreEqual(Path.GetFullPath(firstPath), first.Snapshot.DocumentUri.LocalPath);
		Assert.AreEqual(firstPath, first.Snapshot.DisplayPath);
		Assert.AreEqual(first.Snapshot.DocumentUri.LocalPath, fileSystem.LastReadPath);
		Assert.AreEqual(1, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task OpenCaseVariantPaths_FollowConfiguredPathComparison()
	{
		var sensitiveFileSystem = new FakeFileSystem("content", s_defaultFormat);

		await using (
			var sensitive = new DocumentStore(
				sensitiveFileSystem,
				new DocumentStoreOptions { DocumentIdentity = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseSensitive } }
			)
		)
		{
			DocumentOpenResult first = await sensitive.OpenAsync(TestPath("folder", "main.lua"), s_openOptions, TestContext.CancellationToken);

			DocumentOpenResult second = await sensitive.OpenAsync(TestPath("folder", "MAIN.lua"), s_openOptions, TestContext.CancellationToken);

			Assert.AreEqual(DocumentOpenOutcome.Opened, first.Outcome);
			Assert.AreEqual(DocumentOpenOutcome.Opened, second.Outcome);
			Assert.AreNotEqual(first.Snapshot!.DocumentKey, second.Snapshot!.DocumentKey);
			Assert.AreEqual(2, sensitiveFileSystem.ReadCount);
		}

		var insensitiveFileSystem = new FakeFileSystem("content", s_defaultFormat);

		await using (
			var insensitive = new DocumentStore(
				insensitiveFileSystem,
				new DocumentStoreOptions { DocumentIdentity = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseInsensitive } }
			)
		)
		{
			DocumentOpenResult first = await insensitive.OpenAsync(TestPath("folder", "main.lua"), s_openOptions, TestContext.CancellationToken);

			DocumentOpenResult second = await insensitive.OpenAsync(TestPath("folder", "MAIN.lua"), s_openOptions, TestContext.CancellationToken);

			Assert.AreEqual(DocumentOpenOutcome.Opened, first.Outcome);
			Assert.AreEqual(DocumentOpenOutcome.AlreadyOpen, second.Outcome);
			Assert.AreEqual(first.Snapshot!.DocumentKey, second.Snapshot!.DocumentKey);
			Assert.AreEqual(1, insensitiveFileSystem.ReadCount);
		}
	}

	[TestMethod]
	public async Task Options_ExposesConfiguredValue()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);

		await using var caseSensitiveStore = new DocumentStore(
			fileSystem,
			new DocumentStoreOptions { DocumentIdentity = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseSensitive } }
		);

		await using var caseInsensitiveStore = new DocumentStore(
			fileSystem,
			new DocumentStoreOptions { DocumentIdentity = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseInsensitive } }
		);

		// The explicitly supplied policy is exposed; the case-variant open test pins the behavioral
		// difference between the two policies.
		Assert.AreEqual(LocalPathComparisonPolicy.CaseSensitive, caseSensitiveStore.Options.DocumentIdentity.FileDefault);
		Assert.AreEqual(LocalPathComparisonPolicy.CaseInsensitive, caseInsensitiveStore.Options.DocumentIdentity.FileDefault);
	}

	[TestMethod]
	public async Task Open_MissingPathWithoutCreateIfMissing_ReportsNotFound()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.FromContent(string.Empty, s_defaultFormat, FileStamp.Missing)));
		await using var store = new DocumentStore(fileSystem);

		DocumentOpenOptions options = new()
		{
			NoBomEncodings = [TextEncoding.Utf8],
			NewFileFormat = s_defaultFormat,
			CreateIfMissing = false,
		};

		DocumentOpenResult result = await store.OpenAsync(TestPath("missing.lua"), options, TestContext.CancellationToken);

		// The read reports a missing file and the options forbid creating one, so the open is a
		// not-found outcome instead of a new empty document.
		Assert.AreEqual(DocumentOpenOutcome.NotFound, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("missing.lua")), out _));
	}

	[TestMethod]
	public async Task Open_NullOptions_IsAnArgumentError()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		ArgumentNullException exception = await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.OpenAsync(TestPath("script.lua"), options: null!, TestContext.CancellationToken)
		);

		Assert.AreEqual("options", exception.ParamName);
	}

	[TestMethod]
	public async Task Open_DefaultOptions_OpensAMissingPathAsANewDocument()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		fileSystem.ReadResults.Enqueue(Task.FromResult(FileReadResult.FromContent(string.Empty, s_defaultFormat, FileStamp.Missing)));
		await using var store = new DocumentStore(fileSystem);

		DocumentOpenResult result = await store.OpenAsync(TestPath("new.lua"), DocumentOpenOptions.Default, TestContext.CancellationToken);

		Assert.IsTrue(DocumentOpenOptions.Default.CreateIfMissing);
		Assert.AreSequenceEqual([TextEncoding.Utf8], DocumentOpenOptions.Default.NoBomEncodings);
		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.IsNotNull(result.Snapshot);
		Assert.AreEqual(string.Empty, result.Snapshot.Content);
	}

	[TestMethod]
	public async Task ConcurrentFirstOpen_UsesOneReadAndFollowerCancellationIsIndependent()
	{
		var fileSystem = new FakeFileSystem("loaded", s_defaultFormat);
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = pendingRead.Task;
		await using var store = new DocumentStore(fileSystem);

		Task<DocumentOpenResult> loader = store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);
		await fileSystem.Reads.WhenReachedAsync(1);

		using var followerCancellation = new CancellationTokenSource();
		Task<DocumentOpenResult> follower = store.OpenAsync(TestPath("script.lua"), s_openOptions, followerCancellation.Token);
		followerCancellation.Cancel();

		DocumentOpenResult followerResult = await follower;
		pendingRead.SetResult(fileSystem.CreateReadResult());

		DocumentOpenResult loaderResult = await loader;

		Assert.AreEqual(DocumentOpenOutcome.Canceled, followerResult.Outcome);
		Assert.AreEqual(DocumentOpenOutcome.Opened, loaderResult.Outcome);
		Assert.AreEqual(1, fileSystem.ReadCount);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Open_WaitingBehindAnInFlightDelete_ReportsCanceled()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);
		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		using var cancellation = new CancellationTokenSource();
		Task<DocumentOpenResult> waitingOpen = store.OpenAsync(TestPath("script.lua"), s_openOptions, cancellation.Token);
		cancellation.Cancel();

		DocumentOpenResult openResult = await waitingOpen;
		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));
		await delete;

		// Canceling while the open waits for the delete to resolve reports Canceled without starting a
		// second read; the initial open in this test is the only read.
		Assert.AreEqual(DocumentOpenOutcome.Canceled, openResult.Outcome);
		Assert.AreEqual(1, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task ConcurrentFirstOpen_ServesTheFollowerFromTheCompletedFirstRead()
	{
		var fileSystem = new FakeFileSystem("loaded", s_defaultFormat);
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = pendingRead.Task;
		await using var store = new DocumentStore(fileSystem);

		Task<DocumentOpenResult> leader = store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);
		await fileSystem.Reads.WhenReachedAsync(1);
		Task<DocumentOpenResult> follower = store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		pendingRead.SetResult(fileSystem.CreateReadResult());

		DocumentOpenResult leaderResult = await leader;
		DocumentOpenResult followerResult = await follower;

		// The follower is served from the leader's completed read instead of starting a second one,
		// and it receives the same tracked instance.
		Assert.AreEqual(DocumentOpenOutcome.Opened, leaderResult.Outcome);
		Assert.AreEqual(DocumentOpenOutcome.AlreadyOpen, followerResult.Outcome);
		Assert.AreEqual(1, fileSystem.ReadCount);
		Assert.AreEqual(leaderResult.Snapshot!.DocumentKey, followerResult.Snapshot!.DocumentKey);
		Assert.AreEqual(leaderResult.Snapshot.DocumentUri, followerResult.Snapshot.DocumentUri);
		Assert.AreEqual(leaderResult.Snapshot.Version, followerResult.Snapshot.Version);
		Assert.AreEqual(leaderResult.Snapshot.Content, followerResult.Snapshot.Content);
	}

	[TestMethod]
	public async Task FailedOpen_RemovesReservationAndAllowsRetry()
	{
		var fileSystem = new FakeFileSystem("retry", s_defaultFormat);
		var failedRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = failedRead.Task;
		fileSystem.ReadResults.Enqueue(Task.FromResult(fileSystem.CreateReadResult()));
		await using var store = new DocumentStore(fileSystem);

		Task<DocumentOpenResult> loader = store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);
		await fileSystem.Reads.WhenReachedAsync(1);
		Task<DocumentOpenResult> follower = store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);
		fileSystem.PendingRead = null;
		failedRead.SetException(new IOException("read failed"));

		DocumentOpenResult failed = await loader;
		DocumentOpenResult retried = await follower;

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, failed.Outcome);
		Assert.IsNotNull(failed.Failure);
		Assert.AreEqual(DocumentOperationFailureCodes.LoadFailed, failed.Failure.Code);
		Assert.AreEqual(DocumentOpenOutcome.Opened, retried.Outcome);
		Assert.AreEqual(2, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task CanceledOpen_RemovesReservationAndAllowsRetry()
	{
		var fileSystem = new FakeFileSystem("canceled", s_defaultFormat);
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingRead = pendingRead.Task;
		await using var store = new DocumentStore(fileSystem);

		using var cancellation = new CancellationTokenSource();
		Task<DocumentOpenResult> canceledOpen = store.OpenAsync(TestPath("script.lua"), s_openOptions, cancellation.Token);
		await fileSystem.Reads.WhenReachedAsync(1);
		cancellation.Cancel();

		DocumentOpenResult canceled = await canceledOpen;
		fileSystem.PendingRead = null;

		DocumentOpenResult retried = await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Canceled, canceled.Outcome);
		Assert.AreEqual(DocumentOpenOutcome.Opened, retried.Outcome);
		Assert.AreEqual(2, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task PreCanceledOpen_DoesNotTrackTheDocumentAndAllowsRetry()
	{
		var fileSystem = new FakeFileSystem("retry", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		DocumentOpenResult canceled = await store.OpenAsync(TestPath("script.lua"), s_openOptions, cancellation.Token);

		// A token that is already canceled when the load starts must leave no trace: nobody is
		// tracked, and the released reservation lets a later open load the document normally instead
		// of waiting for the canceled attempt. The file-system call itself is the file system's
		// responsibility to observe; real implementations reject a canceled token before touching disk.
		Assert.AreEqual(DocumentOpenOutcome.Canceled, canceled.Outcome);
		Assert.IsNull(canceled.Snapshot);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("script.lua")), out _));

		DocumentOpenResult retried = await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, retried.Outcome);
		Assert.AreEqual("retry", retried.Snapshot!.Content);
	}

	[TestMethod]
	public async Task Open_WaitsForSaveAsDestinationReservationAndReturnsRetargetedDocument()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		var pendingReplacement = new TaskCompletionSource<FileReplacementResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingReplacement = pendingReplacement.Task;

		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("source.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		string destinationPath = Path.Combine(Path.GetDirectoryName(initial.DocumentUri.LocalPath)!, "destination.lua");

		fileSystem.CapturedStamps.Enqueue(initial.OnDiskStamp);
		fileSystem.CapturedStamps.Enqueue(FileStamp.Missing);

		Task<DocumentSaveAsResult> saveAs = store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		await fileSystem.Replacements.WhenReachedAsync(1);

		Task<DocumentOpenResult> open = store.OpenAsync(destinationPath, s_openOptions, TestContext.CancellationToken);
		Assert.IsFalse(open.IsCompleted);

		pendingReplacement.SetResult(
			new FileReplacementResult(
				FileReplacementOutcome.Replaced,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(1), ContentHash: "saved")
			)
		);

		DocumentSaveAsResult saved = await saveAs;
		DocumentOpenResult opened = await open;

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.Outcome);
		Assert.AreEqual(DocumentOpenOutcome.AlreadyOpen, opened.Outcome);
		Assert.AreEqual(saved.Snapshot!.DocumentKey, opened.Snapshot!.DocumentKey);
		Assert.AreEqual(saved.Snapshot.DocumentUri, opened.Snapshot.DocumentUri);
	}

	[TestMethod]
	public async Task Open_DuringInFlightDelete_WaitsForDeleteAndLoadsFreshDocument()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);
		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		// The delete is in flight, so the open must not return the instance that is about to be removed.
		Task<DocumentOpenResult> open = store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);
		Assert.IsFalse(open.IsCompleted);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentDeleteResult deleted = await delete;
		DocumentOpenResult opened = await open;

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.Outcome);
		Assert.AreEqual(DocumentOpenOutcome.Opened, opened.Outcome);
		Assert.AreNotEqual(initial.DocumentKey, opened.Snapshot!.DocumentKey);
	}

	[TestMethod]
	public async Task Open_DuringInFlightDeleteThatFails_ReturnsAlreadyOpen()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		fileSystem.PendingDelete = pendingDelete.Task;
		await using var store = new DocumentStore(fileSystem);
		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		Task<DocumentDeleteResult> delete = store.DeleteAsync(
			new DocumentDeleteRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.Deletes.WhenReachedAsync(1);

		Task<DocumentOpenResult> open = store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);
		Assert.IsFalse(open.IsCompleted);

		// A failed delete leaves the document tracked, so the open resolves to the same instance.
		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.ExternalFileConflict));

		DocumentDeleteResult deleted = await delete;
		DocumentOpenResult opened = await open;

		Assert.AreEqual(DocumentDeleteOutcome.ExternalFileConflict, deleted.Outcome);
		Assert.AreEqual(DocumentOpenOutcome.AlreadyOpen, opened.Outcome);
		Assert.AreEqual(initial.DocumentKey, opened.Snapshot!.DocumentKey);
	}

	[TestMethod]
	public async Task InvalidSelectedEncoding_ReturnsInvalidEncodingFailure()
	{
		using var temp = new TemporaryDirectory();

		string directory = temp.Path;
		string path = Path.Combine(directory, "invalid.lua");

		File.WriteAllBytes(path, [0xC3, 0x28]);
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(path, s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
		Assert.IsNotNull(result.Failure);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, result.Failure.Code);
		Assert.IsNull(result.Snapshot);
	}

	[TestMethod]
	public async Task UndefinedWindows1252Byte_ReturnsInvalidEncodingFailure()
	{
		using var temp = new TemporaryDirectory();

		string directory = temp.Path;
		string path = Path.Combine(directory, "invalid.txt");

		File.WriteAllBytes(path, [0x81]);

		DocumentOpenOptions options = new()
		{
			NoBomEncodings = [TextEncoding.Windows1252],
			NewFileFormat = new TextFileFormat(TextEncoding.Windows1252, false, LineTerminatorStyle.None),
		};

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentOpenResult result = await store.OpenAsync(path, options, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.InvalidEncoding, result.Failure!.Code);
		Assert.IsNull(result.Snapshot);
	}

	[TestMethod]
	public async Task MissingFile_UsesNewFileFormatAndCommitCreatesEmptyFile()
	{
		using var temp = new TemporaryDirectory();

		string directory = temp.Path;
		string path = Path.Combine(directory, "new.lua");

		TextFileFormat newFileFormat = new(TextEncoding.Utf16LittleEndian, true, LineTerminatorStyle.CrLf);
		DocumentOpenOptions options = new() { NoBomEncodings = [TextEncoding.Utf8], NewFileFormat = newFileFormat };

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, options, TestContext.CancellationToken)).Snapshot!;
		DocumentCommitResult committed = await store.CommitAsync(CreateCommitRequest(opened), TestContext.CancellationToken);

		Assert.IsFalse(opened.ExistsOnDisk);
		Assert.AreEqual(string.Empty, opened.Content);
		Assert.AreEqual(newFileFormat, opened.FileFormat);
		Assert.IsFalse(opened.IsDirty);
		Assert.IsNull(opened.OnDiskStamp.Length);
		Assert.IsNull(opened.OnDiskStamp.LastWriteTimeUtc);
		Assert.IsNull(opened.OnDiskStamp.ContentHash);
		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
		Assert.IsTrue(File.Exists(path));
		Assert.AreEqual(2, new FileInfo(path).Length);
		Assert.AreSequenceEqual(new byte[] { 0xFF, 0xFE }, File.ReadAllBytes(path));
		Assert.IsFalse(committed.Snapshot!.IsDirty);
		Assert.AreEqual(newFileFormat, committed.Snapshot.FileFormat);
	}

	[TestMethod]
	public async Task Windows1252Document_PreservesEncodingForLaterNonAsciiEdit()
	{
		using var temp = new TemporaryDirectory();

		string directory = temp.Path;
		string path = Path.Combine(directory, "strings.txt");

		File.WriteAllBytes(path, [0x6E, 0x61, 0x6D, 0x65]);

		TextFileFormat classicScriptFormat = new(TextEncoding.Windows1252, false, LineTerminatorStyle.None);
		DocumentOpenOptions options = new() { NoBomEncodings = [TextEncoding.Windows1252], NewFileFormat = classicScriptFormat };

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(path, options, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult replaced = store.Replace(
			new DocumentReplaceRequest(new(opened.DocumentKey, opened.DocumentUri, opened.Version), "café", opened.FileFormat)
		);

		DocumentCommitResult committed = await store.CommitAsync(CreateCommitRequest(replaced.Snapshot!), TestContext.CancellationToken);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.Outcome);
		Assert.AreSequenceEqual(new byte[] { 0x63, 0x61, 0x66, 0xE9 }, File.ReadAllBytes(path));
		Assert.IsFalse(committed.Snapshot!.IsDirty);
	}

	[TestMethod]
	public async Task Open_PermissionFailure_ReportsAccessDenied()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		fileSystem.ReadResults.Enqueue(Task.FromException<FileReadResult>(new UnauthorizedAccessException("The file could not be read.")));
		await using var store = new DocumentStore(fileSystem);

		// The open read maps a permission failure to AccessDenied like the reload and
		// conflict-resolution reads, so the host sees one permission vocabulary across operations.
		DocumentOpenResult result = await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(TestPath("script.lua")), out _));
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Open_WaiterWhoseOwnerLoadedTheDocument_ReEvaluatesWhenADeleteStartsBeforeItResumes()
	{
		var pendingRead = new TaskCompletionSource<FileReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		var pendingDelete = new TaskCompletionSource<FileDeleteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		var deleteStarted = new TaskCompletionSource<Task<DocumentDeleteResult>>(TaskCreationOptions.RunContinuationsAsynchronously);

		var fileSystem = new FakeFileSystem("content", s_defaultFormat) { PendingRead = pendingRead.Task, PendingDelete = pendingDelete.Task };

		await using var store = new DocumentStore(fileSystem);
		string path = TestPath("script.lua");

		Task<DocumentOpenResult> owner = store.OpenAsync(path, s_openOptions, TestContext.CancellationToken);

		await fileSystem.Reads.WhenReachedAsync(1);

		Task<DocumentOpenResult> waiter = store.OpenAsync(path, s_openOptions, TestContext.CancellationToken);

		// The waiter resumes with the owner's document, and a delete of that document starts before the waiter re-checks it.
		store.TestHooks.OpenWaiterBeforeRecheck = () =>
		{
			store.TestHooks.OpenWaiterBeforeRecheck = null;

			if (!store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? tracked) || tracked is null)
			{
				deleteStarted.SetException(new InvalidOperationException("The owner's document was not tracked when the waiter resumed."));
				return;
			}

			deleteStarted.SetResult(
				store.DeleteAsync(
					new DocumentDeleteRequest(new(tracked.DocumentKey, tracked.DocumentUri, tracked.Version), tracked.OnDiskStamp),
					TestContext.CancellationToken
				)
			);
		};

		pendingRead.SetResult(
			FileReadResult.FromContent(
				"content",
				s_defaultFormat,
				new FileStamp(Exists: true, Length: 7, LastWriteTimeUtc: DateTime.UnixEpoch, ContentHash: "loaded")
			)
		);

		Task<DocumentDeleteResult> delete = await deleteStarted.Task.WaitAsync(TestContext.CancellationToken);

		await fileSystem.Deletes.WhenReachedAsync(1);

		pendingDelete.SetResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

		DocumentOpenResult ownerResult = await owner;
		DocumentOpenResult waiterResult = await waiter;

		DocumentDeleteResult deleted = await delete;

		Assert.AreEqual(DocumentOpenOutcome.Opened, ownerResult.Outcome);
		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.Outcome);

		// The waiter must not hand out the instance that the delete removed: it re-evaluates the path and loads it again.
		Assert.AreEqual(DocumentOpenOutcome.Opened, waiterResult.Outcome);
		Assert.AreNotEqual(ownerResult.Snapshot!.DocumentKey, waiterResult.Snapshot!.DocumentKey);
	}
}
