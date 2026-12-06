using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed partial class DocumentStoreTests
{
	private static readonly TextFileFormat s_defaultFormat = TestSnapshots.FileFormat;

	private static readonly DocumentOpenOptions s_openOptions = new() { NoBomEncodings = [TextEncoding.Utf8], NewFileFormat = s_defaultFormat };

	// Store paths must be fully qualified; the scripted file-system double never touches disk, so a
	// stable per-run root is enough to give every test an absolute identity path.
	private static readonly string s_testRoot = Path.Combine(Path.GetTempPath(), $"documents-store-tests-{Guid.NewGuid():N}");

	private static string TestPath(params string[] segments) => Path.Combine([s_testRoot, .. segments]);

	private static DocumentSaveRequest CreateSaveRequest(DocumentSnapshot snapshot) =>
		new(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp);

	private static DocumentSnapshot RequireSnapshot(DocumentMutationResult result) =>
		result.Snapshot ?? throw new AssertFailedException("Expected a mutation snapshot.");

	[TestMethod]
	public async Task Open_TrailingSeparatorSpelling_ResolvesToTheSameDocumentIdentity()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		string filePath = TestPath("script.lua");

		DocumentSnapshot opened = (await store.OpenAsync(filePath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentOpenResult again = await store.OpenAsync(filePath + Path.DirectorySeparatorChar, s_openOptions, TestContext.CancellationToken);

		// The trailing separator is canonicalized away, so both spellings identify one document.
		Assert.AreEqual(DocumentOpenOutcome.AlreadyOpen, again.Outcome);
		Assert.AreEqual(opened.DocumentUri, again.Snapshot!.DocumentUri);
	}

	[TestMethod]
	public void OpenOptions_WithAnInvalidCandidateListOrAnUnencodableFormat_ThrowWhereTheValueIsSet()
	{
		var unencodable = new TextFileFormat(TextEncoding.Windows1252, true, LineTerminatorStyle.None);

		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentOpenOptions { NoBomEncodings = null! });
		Assert.ThrowsExactly<ArgumentException>(() => new DocumentOpenOptions { NoBomEncodings = [] });
		Assert.ThrowsExactly<ArgumentException>(() => new DocumentOpenOptions { NoBomEncodings = [TextEncoding.Utf8, TextEncoding.Utf8] });
		Assert.ThrowsExactly<ArgumentException>(() => new DocumentOpenOptions { NoBomEncodings = [TextEncoding.Utf8], NewFileFormat = unencodable });
		Assert.ThrowsExactly<ArgumentException>(() => DocumentOpenOptions.Default with { NoBomEncodings = [] });
		Assert.ThrowsExactly<ArgumentException>(() => DocumentOpenOptions.Default with { NewFileFormat = unencodable });

		DocumentOpenOptions utf16First = DocumentOpenOptions.Default with { NoBomEncodings = [TextEncoding.Utf16LittleEndian, TextEncoding.Utf8] };

		Assert.AreSequenceEqual([TextEncoding.Utf16LittleEndian, TextEncoding.Utf8], [.. utf16First.NoBomEncodings]);
		Assert.AreEqual(DocumentOpenOptions.Default.NewFileFormat, utf16First.NewFileFormat);
	}

	[TestMethod]
	public void OpenOptions_WithNothingSet_EqualDefaultAndCreateMissingFiles()
	{
		var options = new DocumentOpenOptions();

		Assert.AreSequenceEqual([TextEncoding.Utf8], [.. options.NoBomEncodings]);
		Assert.AreEqual(new TextFileFormat(TextEncoding.Utf8, false, LineTerminatorStyle.Lf), options.NewFileFormat);
		Assert.IsTrue(options.CreateIfMissing);
		Assert.AreSequenceEqual([.. DocumentOpenOptions.Default.NoBomEncodings], [.. options.NoBomEncodings]);
		Assert.AreEqual(DocumentOpenOptions.Default.NewFileFormat, options.NewFileFormat);
	}

	[TestMethod]
	public void OpenOptions_HoldACopyOfTheCandidateList()
	{
		List<TextEncoding> candidates = [TextEncoding.Utf8];
		var options = new DocumentOpenOptions { NoBomEncodings = candidates, NewFileFormat = s_defaultFormat };

		candidates.Add(TextEncoding.Utf16LittleEndian);

		Assert.HasCount(1, options.NoBomEncodings);
	}

	[TestMethod]
	public async Task Constructor_NullFileSystem_ThrowsAndDefaultComparisonFollowsThePlatform()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentStore(null!));

		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		// The default comparison is the operating-system assumption the document identity uses when the
		// caller does not supply one.
		Assert.AreEqual(LocalPathComparisonPolicy.ForCurrentPlatform.Comparison, store.Options.IdentityPolicy.DefaultPathComparison.Comparison);
	}

	[TestMethod]
	public async Task Requests_NullRequestArguments_AreArgumentErrors()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		Assert.ThrowsExactly<ArgumentNullException>(() => store.Replace(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.Discard(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => store.Close(null!));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.SaveAsync(null!, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.ReloadAsync(null!, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.ResolveExternalConflictAsync(null!, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.RenameAsync(null!, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.SaveAsAsync(null!, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.DeleteAsync(null!, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.RenameFolderAsync(null!, TestContext.CancellationToken));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.DeleteFolderAsync(null!, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task InvalidPaths_AreRejectedWithoutReading()
	{
		var fileSystem = new FakeFileSystem("unused", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentOpenResult nullPath = await store.OpenAsync(null, s_openOptions, TestContext.CancellationToken);
		DocumentOpenResult whitespacePath = await store.OpenAsync("  ", s_openOptions, TestContext.CancellationToken);

		bool found = store.TryGetSnapshot(null, out DocumentSnapshot? snapshot);

		Assert.AreEqual(DocumentOpenOutcome.InvalidPath, nullPath.Outcome);
		Assert.AreEqual(DocumentOpenOutcome.InvalidPath, whitespacePath.Outcome);
		Assert.IsFalse(found);
		Assert.IsNull(snapshot);
		Assert.AreEqual(0, fileSystem.ReadCount);
	}

	[TestMethod]
	public async Task GetSnapshotsUnderFolder_NullOrBlankPathOnALiveStore_ReturnsEmpty()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken);

		// Null and blank directory paths are invalid input and return no snapshots instead of throwing,
		// even with a tracked document present.
		Assert.IsEmpty(store.GetSnapshotsUnderFolder(null));
		Assert.IsEmpty(store.GetSnapshotsUnderFolder("   "));
	}

	[TestMethod]
	public async Task GetSnapshotsUnderFolder_ReturnsSnapshotsSortedByDocumentId()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);

		await using var store = new DocumentStore(
			fileSystem,
			new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive } }
		);

		await store.OpenAsync(TestPath("folder", "b.lua"), s_openOptions, TestContext.CancellationToken);
		await store.OpenAsync(TestPath("folder", "a.lua"), s_openOptions, TestContext.CancellationToken);
		await store.OpenAsync(TestPath("folder", "C.lua"), s_openOptions, TestContext.CancellationToken);

		IReadOnlyList<DocumentSnapshot> snapshots = store.GetSnapshotsUnderFolder(TestPath("folder"));

		// Case-sensitive ordinal order: an uppercase 'C' sorts before the lowercase names.
		Assert.AreSequenceEqual(
			[TestPath("folder", "C.lua"), TestPath("folder", "a.lua"), TestPath("folder", "b.lua")],
			[.. snapshots.Select(snapshot => snapshot.DocumentUri.LocalPath)]
		);
	}

	[TestMethod]
	public async Task Dispose_IsIdempotentAndRejectsSubsequentOperations()
	{
		var fileSystem = new FakeFileSystem("retained", s_defaultFormat);
		var store = new DocumentStore(fileSystem);

		DocumentSnapshot snapshot = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		await store.DisposeAsync();
		await store.DisposeAsync();

		ObjectDisposedException disposed = Assert.ThrowsExactly<ObjectDisposedException>(() =>
			store.TryGetSnapshot(TestDocumentUris.Of(TestPath("script.lua")), out _)
		);

		Assert.AreEqual(typeof(DocumentStore).FullName, disposed.ObjectName);

		Assert.ThrowsExactly<ObjectDisposedException>(() =>
			store.Replace(
				new DocumentReplaceRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), "after disposal", snapshot.FileFormat)
			)
		);

		Assert.ThrowsExactly<ObjectDisposedException>(() =>
			store.Discard(new DocumentDiscardRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version)))
		);

		Assert.ThrowsExactly<ObjectDisposedException>(() =>
			store.Close(new DocumentCloseRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version)))
		);

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			store.OpenAsync(TestPath("other.lua"), s_openOptions, TestContext.CancellationToken)
		);

		// Every reader member follows the disposed contract regardless of the supplied path.
		Assert.ThrowsExactly<ObjectDisposedException>(store.GetSnapshots);
		Assert.ThrowsExactly<ObjectDisposedException>(() => store.TryGetSnapshot(null, out _));
		Assert.ThrowsExactly<ObjectDisposedException>(() => store.GetSnapshotsUnderFolder("   "));
	}

	[TestMethod]
	public async Task UnnormalizablePaths_AreReportedAsInvalidAcrossMembers()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		// A fully qualified path with an embedded null character cannot be normalized by
		// Path.GetFullPath on any supported platform, so every path-accepting member reports invalid
		// input instead of throwing.
		string invalidPath = TestPath("invalid\0path.lua");

		DocumentOpenResult opened = await store.OpenAsync(invalidPath, s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.InvalidPath, opened.Outcome);
		Assert.IsEmpty(store.GetSnapshotsUnderFolder(invalidPath));

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult renamed = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, invalidPath),
			TestContext.CancellationToken
		);

		DocumentSaveAsResult savedAs = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, invalidPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.InvalidPath, renamed.Outcome);
		Assert.AreEqual(DocumentSaveAsOutcome.InvalidPath, savedAs.Outcome);

		DocumentFolderRenameResult directoryRenamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest(invalidPath, "destination"),
			TestContext.CancellationToken
		);

		DocumentFolderDeleteResult directoryDeleted = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest(invalidPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.InvalidPath, directoryRenamed.Outcome);
		Assert.AreEqual(DocumentFolderDeleteOutcome.InvalidPath, directoryDeleted.Outcome);
	}

	[TestMethod]
	public async Task NullPaths_AreAnArgumentErrorAtTheCallInsteadOfAnInvalidPathOutcome()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;
		DocumentRequestIdentity identity = new(initial.DocumentKey, initial.DocumentUri, initial.Version);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.RenameAsync(new DocumentRenameRequest(identity, initial.OnDiskStamp, null!), TestContext.CancellationToken)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.SaveAsAsync(new DocumentSaveAsRequest(identity, initial.OnDiskStamp, null!), TestContext.CancellationToken)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.RenameFolderAsync(new DocumentFolderRenameRequest(null!, TestPath("moved")), TestContext.CancellationToken)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.RenameFolderAsync(new DocumentFolderRenameRequest(TestPath("folder"), null!), TestContext.CancellationToken)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.DeleteFolderAsync(new DocumentFolderDeleteRequest(null!), TestContext.CancellationToken)
		);

		// The calls that threw touched no file: the one read is the open above, and nothing was written or moved.
		Assert.AreEqual(1, fileSystem.ReadCount);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
	}

	[TestMethod]
	public async Task RelativePaths_AreReportedAsInvalidWithoutResolvingThem()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		// Document identity is an absolute path; a relative path is rejected instead of being
		// resolved against the process current directory, so no read reaches the file system.
		DocumentOpenResult opened = await store.OpenAsync("script.lua", s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.InvalidPath, opened.Outcome);
		Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of("script.lua"), out _));

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentRenameResult renamed = await store.RenameAsync(
			new DocumentRenameRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, "renamed.lua"),
			TestContext.CancellationToken
		);

		DocumentSaveAsResult savedAs = await store.SaveAsAsync(
			new DocumentSaveAsRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), initial.OnDiskStamp, "copy.lua"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.InvalidPath, renamed.Outcome);
		Assert.AreEqual(DocumentSaveAsOutcome.InvalidPath, savedAs.Outcome);
		Assert.AreEqual(1, fileSystem.ReadCount);
		Assert.AreEqual(0, fileSystem.ReplaceCount);

		DocumentFolderRenameResult directoryRenamed = await store.RenameFolderAsync(
			new DocumentFolderRenameRequest("folder", TestPath("moved")),
			TestContext.CancellationToken
		);

		DocumentFolderDeleteResult directoryDeleted = await store.DeleteFolderAsync(
			new DocumentFolderDeleteRequest("folder"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.InvalidPath, directoryRenamed.Outcome);
		Assert.AreEqual(DocumentFolderDeleteOutcome.InvalidPath, directoryDeleted.Outcome);
		Assert.AreEqual(0, fileSystem.MoveDirectoryCount);
	}

	[TestMethod]
	public async Task MissingDocumentUri_IsAnArgumentErrorAcrossMembers()
	{
		var fileSystem = new FakeFileSystem("content", s_defaultFormat);
		await using var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		// A missing document URI must not reach the dictionary lookup; request identities come from a
		// snapshot, so a missing URI means the caller built the identity incorrectly and every member
		// reports it as an argument error.
		ArgumentNullException saveError = await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.SaveAsync(
				new DocumentSaveRequest(new(initial.DocumentKey, null!, initial.Version), initial.OnDiskStamp),
				TestContext.CancellationToken
			)
		);

		Assert.IsNotNull(saveError.ParamName);
		Assert.Contains("document URI", saveError.Message);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.ReloadAsync(new DocumentReloadRequest(new(initial.DocumentKey, null!, initial.Version)), TestContext.CancellationToken)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.ResolveExternalConflictAsync(
				new DocumentConflictResolutionRequest(
					new(initial.DocumentKey, null!, initial.Version),
					initial.OnDiskStamp,
					DocumentConflictResolutionMode.ResolveWithDisk
				),

				TestContext.CancellationToken
			)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.RenameAsync(
				new DocumentRenameRequest(new(initial.DocumentKey, null!, initial.Version), initial.OnDiskStamp, TestPath("renamed.lua")),
				TestContext.CancellationToken
			)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.SaveAsAsync(
				new DocumentSaveAsRequest(new(initial.DocumentKey, null!, initial.Version), initial.OnDiskStamp, TestPath("copy.lua")),
				TestContext.CancellationToken
			)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.DeleteAsync(
				new DocumentDeleteRequest(new(initial.DocumentKey, null!, initial.Version), initial.OnDiskStamp),
				TestContext.CancellationToken
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			store.Discard(new DocumentDiscardRequest(new(initial.DocumentKey, null!, initial.Version)))
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			store.Close(new DocumentCloseRequest(new(initial.DocumentKey, null!, initial.Version)))
		);

		// The identity is validated before the destination path, so the argument error is reported even
		// when the destination is also unnormalizable.
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.RenameAsync(
				new DocumentRenameRequest(new(initial.DocumentKey, null!, initial.Version), initial.OnDiskStamp, "invalid\0path.lua"),
				TestContext.CancellationToken
			)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.SaveAsAsync(
				new DocumentSaveAsRequest(new(initial.DocumentKey, null!, initial.Version), initial.OnDiskStamp, "invalid\0path.lua"),
				TestContext.CancellationToken
			)
		);

		// The guards run before any state or file-system work, so the tracked document is untouched.
		Assert.IsTrue(store.TryGetSnapshot(initial.DocumentUri, out DocumentSnapshot? snapshot));
		Assert.AreEqual(initial.Version, snapshot!.Version);
		Assert.AreEqual(1, fileSystem.ReadCount);
		Assert.AreEqual(0, fileSystem.ReplaceCount);
	}

	[TestMethod]
	[Timeout(15000, CooperativeCancellation = true)]
	public async Task Dispose_DuringPendingDirtyReload_WaitsForItAndReportsCanceled()
	{
		var fileSystem = new FakeFileSystem("original", s_defaultFormat);
		var store = new DocumentStore(fileSystem);

		DocumentSnapshot initial = (await store.OpenAsync(TestPath("script.lua"), s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentMutationResult edited = store.Replace(
			new DocumentReplaceRequest(new(initial.DocumentKey, initial.DocumentUri, initial.Version), "logical", initial.FileFormat)
		);

		var pendingStamp = new TaskCompletionSource<FileStamp>(TaskCreationOptions.RunContinuationsAsynchronously);
		fileSystem.PendingCapturedStamp = pendingStamp.Task;

		Task<DocumentReloadResult> reload = store.ReloadAsync(
			new DocumentReloadRequest(new(initial.DocumentKey, initial.DocumentUri, edited.Snapshot!.Version)),
			TestContext.CancellationToken
		);

		await fileSystem.Captures.WhenReachedAsync(1);

		// The capture ignores its token, so disposal can finish only after the reload does: the reload is a registered operation.
		ValueTask disposal = store.DisposeAsync();

		Assert.IsFalse(disposal.IsCompleted);

		pendingStamp.SetResult(new FileStamp(Exists: true, Length: 9, LastWriteTimeUtc: DateTime.UnixEpoch.AddMinutes(3), ContentHash: "external"));

		DocumentReloadResult result = await reload;
		await disposal;

		Assert.AreEqual(DocumentReloadOutcome.Canceled, result.Outcome);
	}

	// Shared plumbing for the two file-system doubles in this class: the content and file format they
	// both model, the read-result shape built from them, and the members a double deliberately does not
	// implement. The two dialects stay separate: FakeFileSystem scripts results through queues and
	// knobs, GatedReplacementFileSystem holds the replacement/read rendezvous open.
	private abstract class FakeStoreFileSystem(string content, TextFileFormat fileFormat) : IDocumentFileSystem
	{
		protected string Content { get; } = content;

		protected TextFileFormat FileFormat { get; } = fileFormat;

		protected FileReadResult CreateReadResult(FileStamp stamp) => FileReadResult.FromContent(Content, FileFormat, stamp);

		public virtual Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken) =>
			throw new NotSupportedException("This double does not script reads.");

		public virtual Task<FileStamp> CaptureStampAsync(string path, CancellationToken cancellationToken) =>
			throw new NotSupportedException("This double does not script stamp captures.");

		public virtual Task<FileWriteResult> WriteAsync(
			string path,
			ReadOnlyMemory<byte> content,
			FileStamp expectedStamp,
			CancellationToken cancellationToken
		)
		{
			throw new NotSupportedException("This double does not script replacements.");
		}

		public virtual Task<FileMoveResult> MoveAsync(
			string sourcePath,
			string destinationPath,
			FileStamp expectedSourceStamp,
			DocumentIdentityPolicy identityPolicy,
			CancellationToken cancellationToken
		)
		{
			throw new NotSupportedException("This double does not script file moves.");
		}

		public virtual Task<FileMoveResult> MoveDirectoryAsync(
			string sourcePath,
			string destinationPath,
			DocumentIdentityPolicy identityPolicy,
			CancellationToken cancellationToken
		)
		{
			throw new NotSupportedException("This double does not script directory moves.");
		}

		public virtual Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken) =>
			throw new NotSupportedException("This double does not script deletes.");

		public virtual Task<FileDirectoryCreationResult> CreateDirectoryAsync(string path, CancellationToken cancellationToken) =>
			throw new NotSupportedException("This double does not script directory creation.");

		public virtual Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken) =>
			throw new NotSupportedException("This double does not script directory deletes.");
	}

	// Scripted file-system double for the store tests: every operation returns a queued or
	// knob-selected result instead of touching disk, and TestSignal ordinals expose when an
	// operation starts. The file-system-only tests use GatedReplacementFileSystem, which holds the
	// replacement/read rendezvous open instead of scripting results; the two doubles stay separate
	// because those two dialects are genuinely different (results vs. rendezvous).
	private sealed class FakeFileSystem : FakeStoreFileSystem
	{
		public FakeFileSystem(string content, TextFileFormat fileFormat)
			: base(content, fileFormat) { }

		public int ReadCount => Reads.Count;

		public string? LastReadPath { get; private set; }

		public Task<FileReadResult>? PendingRead { get; set; }

		/// <summary>
		/// When set, returned as the read without observing the cancellation token, so a test can complete a read
		/// after the store was disposed instead of the read ending by cancellation.
		/// </summary>
		public Task<FileReadResult>? PendingReadIgnoringCancellation { get; set; }

		/// <summary>Signals that a read started; waiters name the one-based read ordinal.</summary>
		public TestSignal Reads { get; } = new();

		/// <summary>
		/// Runs inside each read before it observes the cancellation token, as a host callback of the operation
		/// that reads.
		/// </summary>
		public Action? ReadObserver { get; set; }

		public Queue<Task<FileReadResult>> ReadResults { get; } = new();

		public Queue<FileStamp> CapturedStamps { get; } = new();

		/// <summary>
		/// Captures that need a faulted or externally completed task instead of a queued stamp.
		/// Checked before <see cref="CapturedStamps"/>.
		/// </summary>
		public Queue<Task<FileStamp>> CaptureTasks { get; } = new();

		public bool OmitReplacementStamp { get; set; }

		public Task<FileWriteResult>? PendingReplacement { get; set; }

		/// <summary>
		/// Signals that a replacement (save or save-as) started; waiters name the one-based ordinal.
		/// </summary>
		public TestSignal Replacements { get; } = new();

		public FileWriteOutcome ReplacementOutcome { get; set; } = FileWriteOutcome.Replaced;

		public int ReplaceCount => Replacements.Count;

		public FileStamp? ReplacementStamp { get; set; }

		public FileStamp? LastReplacementExpectedStamp { get; private set; }

		public override async Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken)
		{
			Reads.Advance();
			LastReadPath = path;
			ReadObserver?.Invoke();
			cancellationToken.ThrowIfCancellationRequested();

			if (PendingReadIgnoringCancellation is not null)
				return await PendingReadIgnoringCancellation.ConfigureAwait(false);

			if (PendingRead is not null)
				return await PendingRead.WaitAsync(cancellationToken);

			if (ReadResults.Count > 0)
				return await ReadResults.Dequeue();

			return CreateReadResult();
		}

		/// <summary>Signals that a stamp capture started; waiters name the one-based ordinal.</summary>
		public TestSignal Captures { get; } = new();

		public Task<FileStamp>? PendingCapturedStamp { get; set; }

		/// <summary>
		/// When set, returned as the capture and abandoned when the capture's token is canceled, as a file system
		/// that honors the token would.
		/// </summary>
		public Task<FileStamp>? PendingCapturedStampObservingCancellation { get; set; }

		public override Task<FileStamp> CaptureStampAsync(string path, CancellationToken cancellationToken)
		{
			Captures.Advance();
			cancellationToken.ThrowIfCancellationRequested();

			// The pending-stamp trap deliberately returns the raw task without observing the
			// cancellation token so disposal cannot shortcut the path under test.
			if (PendingCapturedStamp is not null)
				return PendingCapturedStamp;

			if (PendingCapturedStampObservingCancellation is not null)
				return PendingCapturedStampObservingCancellation.WaitAsync(cancellationToken);

			if (CaptureTasks.Count > 0)
				return CaptureTasks.Dequeue();

			if (CapturedStamps.Count > 0)
				return Task.FromResult(CapturedStamps.Dequeue());

			return Task.FromResult(CreateReadResult().OnDiskStamp);
		}

		public override Task<FileWriteResult> WriteAsync(
			string path,
			ReadOnlyMemory<byte> content,
			FileStamp expectedStamp,
			CancellationToken cancellationToken
		)
		{
			Replacements.Advance();

			LastWriteDestination = path;
			LastReplacementExpectedStamp = expectedStamp;

			cancellationToken.ThrowIfCancellationRequested();

			if (PendingReplacement is not null)
				return PendingReplacement.WaitAsync(cancellationToken);

			return Task.FromResult(
				new FileWriteResult(
					ReplacementOutcome,

					OmitReplacementStamp
						? null
						: ReplacementStamp
							?? new FileStamp(Exists: true, Length: content.Length, LastWriteTimeUtc: DateTime.UnixEpoch, ContentHash: "logical")
				)
			);
		}

		public Task<FileDeleteResult>? PendingDelete { get; set; }

		/// <summary>Signals that a delete started; waiters name the one-based ordinal.</summary>
		public TestSignal Deletes { get; } = new();

		public FileStamp? LastDeleteExpectedStamp { get; private set; }

		public string? LastWriteDestination { get; private set; }

		public FileMoveResult MoveResult { get; set; } = new(FileMoveOutcome.Moved);

		public FileMoveResult MoveDirectoryResult { get; set; } = new(FileMoveOutcome.Moved);

		public Task<FileMoveResult>? PendingMove { get; set; }

		public Task<FileMoveResult>? PendingMoveDirectory { get; set; }

		/// <summary>
		/// When set, invoked with the cancellation token of a directory move so a test can observe the token the store
		/// linked to its lifetime token.
		/// </summary>
		public Action<CancellationToken>? MoveDirectoryCancellationObserver { get; set; }

		public Task<FileDeleteResult>? PendingDirectoryDelete { get; set; }

		/// <summary>
		/// When set, the matching file-system operation throws instead of returning a result, modeling a local file
		/// system whose platform call fails.
		/// </summary>
		public bool ThrowOnMove { get; set; }

		/// <summary>
		/// The exception that the throwing operations throw; an <see cref="IOException"/> when not set.
		/// </summary>
		public Exception? ThrownException { get; set; }

		public bool ThrowOnMoveDirectory { get; set; }

		public bool ThrowOnDelete { get; set; }

		public bool ThrowOnDirectoryDelete { get; set; }

		/// <summary>Signals that a file move started; waiters name the one-based ordinal.</summary>
		public TestSignal Moves { get; } = new();

		public FileStamp? LastMoveExpectedStamp { get; private set; }

		public string? LastMoveDestination { get; private set; }

		/// <summary>Signals that a directory move started; waiters name the one-based ordinal.</summary>
		public TestSignal MoveDirectories { get; } = new();

		/// <summary>Signals that a directory delete started; waiters name the one-based ordinal.</summary>
		public TestSignal DirectoryDeletes { get; } = new();

		public int MoveDirectoryCount { get; private set; }

		public string? LastMoveDirectorySource { get; private set; }

		public string? LastMoveDirectoryDestination { get; private set; }

		public FileDeleteOutcome DeleteOutcome { get; set; } = FileDeleteOutcome.Deleted;

		public FileDeleteOutcome DirectoryDeleteOutcome { get; set; } = FileDeleteOutcome.Deleted;

		public string? LastDirectoryDeletePath { get; private set; }

		public override Task<FileMoveResult> MoveAsync(
			string sourcePath,
			string destinationPath,
			FileStamp expectedSourceStamp,
			DocumentIdentityPolicy identityPolicy,
			CancellationToken cancellationToken
		)
		{
			Moves.Advance();

			LastMoveExpectedStamp = expectedSourceStamp;
			LastMoveDestination = destinationPath;

			cancellationToken.ThrowIfCancellationRequested();

			if (ThrowOnMove)
				throw ThrownException ?? new IOException("The move failed.");

			return PendingMove?.WaitAsync(cancellationToken) ?? Task.FromResult(MoveResult);
		}

		public override Task<FileMoveResult> MoveDirectoryAsync(
			string sourcePath,
			string destinationPath,
			DocumentIdentityPolicy identityPolicy,
			CancellationToken cancellationToken
		)
		{
			MoveDirectoryCount++;
			LastMoveDirectorySource = sourcePath;
			LastMoveDirectoryDestination = destinationPath;

			MoveDirectories.Advance();
			cancellationToken.ThrowIfCancellationRequested();

			if (ThrowOnMoveDirectory)
				throw new IOException("The directory move failed.");

			MoveDirectoryCancellationObserver?.Invoke(cancellationToken);

			return PendingMoveDirectory?.WaitAsync(cancellationToken) ?? Task.FromResult(MoveDirectoryResult);
		}

		public override Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken)
		{
			Deletes.Advance();
			LastDeleteExpectedStamp = expectedStamp;
			cancellationToken.ThrowIfCancellationRequested();

			if (ThrowOnDelete)
				throw ThrownException ?? new IOException("The delete failed.");

			return PendingDelete?.WaitAsync(cancellationToken) ?? Task.FromResult(new FileDeleteResult(DeleteOutcome));
		}

		public override Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken)
		{
			LastDirectoryDeletePath = path;
			DirectoryDeletes.Advance();
			cancellationToken.ThrowIfCancellationRequested();

			if (ThrowOnDirectoryDelete)
				throw new IOException("The directory delete failed.");

			return PendingDirectoryDelete?.WaitAsync(cancellationToken) ?? Task.FromResult(new FileDeleteResult(DirectoryDeleteOutcome));
		}

		public FileReadResult CreateReadResult() =>
			CreateReadResult(new FileStamp(Exists: true, Length: Content.Length, LastWriteTimeUtc: DateTime.UnixEpoch, ContentHash: "hash"));
	}
}
