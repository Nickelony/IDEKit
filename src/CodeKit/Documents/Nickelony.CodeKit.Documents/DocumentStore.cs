using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AsyncCoordination.Teardown;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>Serializes the file operations on the documents it tracks.</summary>
/// <remarks>
/// <para>
/// A document is named by the <c>file</c> <see cref="DocumentUri"/> of its normalized full path,
/// or by an <c>untitled</c> URI until a save-as gives it a file, and identity comparison uses
/// the <see cref="DocumentStoreOptions.IdentityPolicy"/> of the options passed to the constructor.
/// </para>
/// <para>
/// Public operations are safe to call concurrently: document mutations and snapshot creation
/// are serialized under the store state lock, and disk operations use per-document disk gates. A reload of a dirty
/// document is registered as an active operation like the others, so disposal waits for it as described
/// on <see cref="DisposeAsync"/>.
/// </para>
/// </remarks>
public sealed class DocumentStore : IDocumentStore
{
	private readonly object _stateLock = new();
	private readonly OperationGate _operationGate;
	private readonly DocumentOpener _opener;
	private readonly UntitledDocumentCreator _untitled;
	private readonly DocumentPersister _persister;
	private readonly DocumentReloader _reloader;
	private readonly DocumentRelocator _relocator;
	private readonly DocumentDeleter _deleter;
	private readonly FolderOperationRunner _folders;
	private readonly LogicalContentReplacer _replacer;
	private readonly DocumentCloser _closer;
	private readonly DocumentSnapshotReader _reader;
	private readonly StoreTeardown _teardown;

	/// <summary>Creates a store that performs its file operations through a file system.</summary>
	/// <param name="fileSystem">The file system that performs the reads, writes, moves, and deletes.</param>
	/// <param name="options">
	/// The options that the store shares with the components that compare document identities (the reload
	/// coordinator, the replacement applier, the draft store); the store passes the identity policy to each move of its
	/// file system. Defaults to <see cref="DocumentStoreOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="fileSystem"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default follows the operating system: case-insensitive on Windows and macOS, and ordinal on other platforms.
	/// The same value must reach every component when the file system's rules differ from the operating system's,
	/// as on a case-sensitive volume of macOS. Consumers that track the same identities read <see cref="Options"/>.
	/// </remarks>
	public DocumentStore(IDocumentFileSystem fileSystem, DocumentStoreOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);

		Options = options ?? DocumentStoreOptions.Default;
		TestHooks = new DocumentStoreTestHooks();

		StoreLifetime lifetime = new();
		StampedFileWorker io = new(fileSystem, lifetime);
		DocumentTracker tracker = new(_stateLock, Options);
		StopGate<OperationLease> stopGate = new(_stateLock, owner: this);

		_operationGate = new OperationGate(syncRoot: _stateLock, tracker, stopGate);
		AdmittedOperationRunner runner = new(_operationGate, lifetime);

		_opener = new DocumentOpener(syncRoot: _stateLock, tracker, operationGate: _operationGate, fileSystem, lifetime, TestHooks);
		_untitled = new UntitledDocumentCreator(syncRoot: _stateLock, tracker, operationGate: _operationGate);
		_persister = new DocumentPersister(syncRoot: _stateLock, runner, io);
		_reloader = new DocumentReloader(syncRoot: _stateLock, operationGate: _operationGate, runner, fileSystem, io, lifetime);

		_relocator = new DocumentRelocator(
			syncRoot: _stateLock,
			tracker,
			operationGate: _operationGate,
			runner,
			fileSystem,
			identityPolicy: Options.IdentityPolicy,
			io
		);

		_deleter = new DocumentDeleter(syncRoot: _stateLock, tracker, operationGate: _operationGate, runner, fileSystem);

		_folders = new FolderOperationRunner(
			syncRoot: _stateLock,
			tracker,
			operationGate: _operationGate,
			TestHooks,
			Options,
			fileSystem,
			io,
			lifetime
		);

		_replacer = new LogicalContentReplacer(_stateLock, tracker, _operationGate);
		_closer = new DocumentCloser(_stateLock, tracker, _operationGate);
		_reader = new DocumentSnapshotReader(syncRoot: _stateLock, tracker, operationGate: _operationGate, Options);
		_teardown = new StoreTeardown(syncRoot: _stateLock, tracker, stopGate, lifetime);
	}

	/// <inheritdoc/>
	public DocumentStoreOptions Options { get; }

	// Test accessor: groups the store's test-only seams. The type is internal and reachable only
	// through InternalsVisibleTo; production callers leave every hook null and skip its branches.
	internal DocumentStoreTestHooks TestHooks { get; }

	// Test accessor: whether the calling thread holds the state lock. A test reads it from a cancellation callback to observe whether
	// disposal canceled the lifetime token while holding the lock, which would deadlock a host callback that runs inline and needs the lock.
	internal bool IsStateLockHeldByCurrentThread => Monitor.IsEntered(_stateLock);

	/// <inheritdoc/>
	public async Task<DocumentOpenResult> OpenAsync(
		string? filePath,
		DocumentOpenOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		_operationGate.EnsureNotStopping();
		return await _opener.OpenAsync(filePath, options ?? Options.OpenDefaults, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public DocumentOpenResult CreateUntitled(string initialText = "", DocumentOpenOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(initialText);

		_operationGate.EnsureNotStopping();

		return _untitled.Create(initialText, options ?? Options.OpenDefaults);
	}

	/// <inheritdoc/>
	public async Task<DocumentSaveResult> SaveAsync(DocumentSaveRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();

		return await _persister.SaveAsync(request, forceWrite: false, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DocumentReloadResult> ReloadAsync(DocumentReloadRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();

		return await _reloader.ReloadAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DocumentConflictResolutionResult> ResolveExternalConflictAsync(
		DocumentConflictResolutionRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();

		return await _persister.ResolveExternalConflictAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DocumentRenameResult> RenameAsync(DocumentRenameRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();
		ArgumentNullException.ThrowIfNull(request.DestinationPath);

		return await _relocator.RenameAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DocumentSaveAsResult> SaveAsAsync(DocumentSaveAsRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();
		ArgumentNullException.ThrowIfNull(request.DestinationPath);

		return await _relocator.SaveAsAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DocumentDeleteResult> DeleteAsync(DocumentDeleteRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();

		return await _deleter.DeleteAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DocumentFolderRenameResult> RenameFolderAsync(
		DocumentFolderRenameRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();
		ArgumentNullException.ThrowIfNull(request.SourceFolderPath);
		ArgumentNullException.ThrowIfNull(request.DestinationFolderPath);

		return await _folders.RenameAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DocumentFolderDeleteResult> DeleteFolderAsync(
		DocumentFolderDeleteRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();
		ArgumentNullException.ThrowIfNull(request.FolderPath);

		return await _folders.DeleteAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public DocumentMutationResult Replace(DocumentReplaceRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();

		ArgumentNullException.ThrowIfNull(request.Identity.DocumentUri);
		ArgumentNullException.ThrowIfNull(request.Content);

		return _replacer.Replace(request);
	}

	/// <inheritdoc/>
	public DocumentMutationResult Discard(DocumentDiscardRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();
		ArgumentNullException.ThrowIfNull(request.Identity.DocumentUri);

		return _replacer.Discard(request);
	}

	/// <inheritdoc/>
	public DocumentCloseResult Close(DocumentCloseRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		_operationGate.EnsureNotStopping();
		ArgumentNullException.ThrowIfNull(request.Identity.DocumentUri);

		return _closer.Close(request);
	}

	/// <inheritdoc/>
	public bool TryGetSnapshot(DocumentUri? documentUri, [NotNullWhen(true)] out DocumentSnapshot? snapshot) =>
		_reader.TryGetSnapshot(documentUri, out snapshot);

	/// <inheritdoc/>
	public bool TryGetSnapshot(DocumentKey documentKey, [NotNullWhen(true)] out DocumentSnapshot? snapshot) =>
		_reader.TryGetSnapshot(documentKey, out snapshot);

	/// <inheritdoc/>
	public IReadOnlyList<DocumentSnapshot> GetSnapshots() => _reader.GetSnapshots();

	/// <inheritdoc/>
	public IReadOnlyList<DocumentSnapshot> GetSnapshotsUnderFolder(string? folderPath) => _reader.GetSnapshotsUnderFolder(folderPath);

	/// <summary>
	/// Releases all document resources after tracked open reservations and registered disk operations complete.
	/// </summary>
	/// <exception cref="InvalidOperationException">
	/// The call runs inside an operation, such as a file-system callback of one.
	/// </exception>
	/// <remarks>
	/// Disposal is idempotent: the first call
	/// marks the store disposed, cancels the lifetime token that in-flight operations observe, waits for open
	/// reservations and registered operations, and disposes the per-document disk gates; later calls observe
	/// the same disposal task. An operation in flight reports its canceled outcome, and only a member
	/// invoked after disposal throws <see cref="ObjectDisposedException"/>. A call from inside an operation,
	/// an open's file-system read included, throws, because disposal waits for that operation, which cannot finish
	/// while it waits for the disposal.
	/// </remarks>
	public ValueTask DisposeAsync() => _teardown.StopAsync();
}
