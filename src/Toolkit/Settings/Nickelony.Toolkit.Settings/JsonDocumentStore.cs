using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Win32.SafeHandles;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.Settings;

/// <summary>
/// Keeps one settings document in a JSON file: it reads the file, applies the defaults, and replaces the file atomically on a save.
/// </summary>
/// <typeparam name="T">The type of the settings document.</typeparam>
/// <remarks>
/// <para>
/// A file that exists but cannot be read as the document is rejected: the store reports the reason, holds the defaults, and refuses every save
/// until a load reads the file or finds it missing, so a hand edit survives until the user fixes or removes it. A save before the first
/// load loads first, so it cannot overwrite a file that would have been rejected.
/// </para>
/// <para>
/// A save also refuses to overwrite a hand edit made after the store last read or wrote the file: it compares the content of the file
/// with what the store last saw, ends as <see cref="JsonDocumentSaveOutcome.Conflict"/>, and reloads the file. An edit made between that check
/// and the replace is not detected, because nothing locks the file against other programs.
/// </para>
/// <para>
/// A load and a save never run at the same time. The members that wait for a file operation do not capture the calling context, so the synchronous
/// members are safe to call from a UI thread. The store is safe to use from several threads.
/// </para>
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The operation gate is never disposed on purpose; a load or a save still waiting on it must not fault with an ObjectDisposedException."
)]
public sealed class JsonDocumentStore<T>
	where T : class
{
	private const long MaxDocumentBytes = 64L * 1024 * 1024;

	private readonly AtomicFileWriter _writer;
	private readonly JsonTypeInfo<T> _typeInfo;
	private readonly Func<T> _createDefaults;
	private readonly Func<T, T>? _normalize;
	private readonly JsonDocumentStoreOptions _options;
	private readonly SemaphoreSlim _operationGate = new(1, 1);
	private readonly object _stateLock = new();

	private T _current;
	private string? _rejectionReason;
	private bool _loaded;

	// The SHA-256 of the bytes the file held when the store last read or wrote it, or null when it held none.
	private string? _fileHash;

	/// <summary>Creates a store over a file that is not read until the first load or save.</summary>
	/// <param name="filePath">The path of the settings file, which is made absolute and normalized.</param>
	/// <param name="typeInfo">The metadata that serializes the document; its options decide the layout of the file.</param>
	/// <param name="createDefaults">Creates the document that stands for a missing or rejected file; it runs once per load, on any thread.</param>
	/// <param name="normalize">
	/// Returns the canonical form of a document, such as one with every number clamped into its range, or <see langword="null"/> to keep
	/// each document as it is.
	/// </param>
	/// <param name="options">The optional behavior, or <see langword="null"/> for <see cref="JsonDocumentStoreOptions.Default"/>.</param>
	/// <exception cref="ArgumentException"><paramref name="filePath"/> is blank or names no local file.</exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="typeInfo"/> or <paramref name="createDefaults"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="createDefaults"/> or <paramref name="normalize"/> returns <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The store applies <paramref name="normalize"/> to the defaults, to every document it reads and to every document it saves.
	/// The function runs once per document and may return its argument. It runs on the calling thread when the store is created or saves a document,
	/// and on a thread-pool thread when a load reads a document or builds the defaults, so it does not depend on a thread. An exception it throws
	/// propagates to the caller.
	/// </remarks>
	public JsonDocumentStore(
		string filePath,
		JsonTypeInfo<T> typeInfo,
		Func<T> createDefaults,
		Func<T, T>? normalize = null,
		JsonDocumentStoreOptions? options = null
	)
		: this(
			filePath,
			typeInfo: typeInfo ?? throw new ArgumentNullException(nameof(typeInfo)),
			createDefaults: createDefaults ?? throw new ArgumentNullException(nameof(createDefaults)),
			normalize,
			options,
			writer: new AtomicFileWriter()
		) { }

	internal JsonDocumentStore(
		string filePath,
		JsonTypeInfo<T> typeInfo,
		Func<T> createDefaults,
		Func<T, T>? normalize,
		JsonDocumentStoreOptions? options,
		AtomicFileWriter writer
	)
	{
		FilePath = LocalPath.Normalize(filePath);

		_typeInfo = typeInfo;
		_createDefaults = createDefaults;
		_normalize = normalize;
		_options = options ?? JsonDocumentStoreOptions.Default;
		_writer = writer;
		_current = CreateNormalizedDefaults();
	}

	/// <summary>
	/// Raised after <see cref="Reload"/> or <see cref="ReloadAsync"/> replaced the current document, whatever the file held, and after a save
	/// that ended as <see cref="JsonDocumentSaveOutcome.Conflict"/> reloaded the file.
	/// </summary>
	/// <remarks>
	/// A save that succeeds does not raise it, because the caller of a save already holds the document. The store has released its operation gate
	/// when the event is raised, so a handler may load or save.
	/// </remarks>
	public event EventHandler<ChangedEventArgs<T>>? Changed;

	/// <summary>The normalized path of the settings file.</summary>
	public string FilePath { get; }

	/// <summary>The document that the last load or save produced, or the normalized defaults before the first load.</summary>
	public T Current
	{
		get
		{
			lock (_stateLock)
				return _current;
		}
	}

	/// <summary>Why the file is rejected, or <see langword="null"/> while the store accepts it.</summary>
	public string? RejectionReason
	{
		get
		{
			lock (_stateLock)
				return _rejectionReason;
		}
	}

	/// <summary>Reads the file and replaces the current document.</summary>
	/// <returns>The load, whose value is the document that the store now holds.</returns>
	public JsonDocumentLoadResult<T> Load() => LoadAsync(CancellationToken.None).GetAwaiter().GetResult();

	/// <summary>Reads the file and replaces the current document.</summary>
	/// <param name="cancellationToken">A token that can cancel the load.</param>
	/// <returns>The load; a canceled token ends it as <see cref="JsonDocumentLoadOutcome.Canceled"/> and keeps the current document.</returns>
	public async Task<JsonDocumentLoadResult<T>> LoadAsync(CancellationToken cancellationToken = default)
	{
		if (!await TryEnterAsync(cancellationToken).ConfigureAwait(false))
			return new JsonDocumentLoadResult<T>(JsonDocumentLoadOutcome.Canceled, Current);

		try
		{
			return await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_operationGate.Release();
		}
	}

	/// <summary>Reads the file, replaces the current document and raises <see cref="Changed"/>.</summary>
	/// <returns>The load, whose value is the document that the store now holds.</returns>
	public JsonDocumentLoadResult<T> Reload() => ReloadAsync(CancellationToken.None).GetAwaiter().GetResult();

	/// <summary>Reads the file, replaces the current document and raises <see cref="Changed"/> unless the token canceled the load.</summary>
	/// <param name="cancellationToken">A token that can cancel the reload.</param>
	/// <returns>The load, whose value is the document that the store now holds.</returns>
	public async Task<JsonDocumentLoadResult<T>> ReloadAsync(CancellationToken cancellationToken = default)
	{
		JsonDocumentLoadResult<T> load = await LoadAsync(cancellationToken).ConfigureAwait(false);

		if (load.Outcome is not JsonDocumentLoadOutcome.Canceled)
			RaiseChanged(load);

		return load;
	}

	/// <summary>Replaces the file with a document and makes it the current one.</summary>
	/// <param name="document">The document to save; the store keeps its normalized form.</param>
	/// <returns>How the save ended; the file is not written while it is rejected.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
	public JsonDocumentSaveResult Save(T document) => SaveAsync(document, CancellationToken.None).GetAwaiter().GetResult();

	/// <summary>Replaces the file with a document and makes it the current one.</summary>
	/// <param name="document">The document to save; the store keeps its normalized form.</param>
	/// <param name="cancellationToken">A token that can cancel the save.</param>
	/// <returns>
	/// How the save ended; the file is not written while it is rejected or when it changed since the store last saw it, and a failed write keeps
	/// the old file and the old document.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The write goes through <see cref="AtomicFileWriter"/>, and the store
	/// creates the folder of the file when it is missing. A file that another program changed, created or deleted since the last load or save ends
	/// the save as <see cref="JsonDocumentSaveOutcome.Conflict"/>: the store reloads the file, raises <see cref="Changed"/>, and rejects the file
	/// when it cannot be read as the document.
	/// </remarks>
	public async Task<JsonDocumentSaveResult> SaveAsync(T document, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(document);

		T normalized = Normalize(document);
		byte[] content = JsonSerializer.SerializeToUtf8Bytes(normalized, _typeInfo);

		if (!await TryEnterAsync(cancellationToken).ConfigureAwait(false))
			return new JsonDocumentSaveResult(JsonDocumentSaveOutcome.Canceled);

		SaveCoreResult saveResult;

		try
		{
			saveResult = await SaveCoreAsync(normalized, content, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_operationGate.Release();
		}

		if (saveResult.Reload is { } reload)
			RaiseChanged(reload);

		return saveResult.Result;
	}

	/// <summary>Rejects the file because the host refused its content, so the store refuses every save until a load reads the file again.</summary>
	/// <param name="reason">Why the host refused the content.</param>
	/// <exception cref="ArgumentException"><paramref name="reason"/> is blank.</exception>
	/// <remarks>
	/// A host calls it after it applied the document and found it invalid in a way the store cannot see, such as two commands on one key chord.
	/// </remarks>
	public void Reject(string reason)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reason);

		lock (_stateLock)
			_rejectionReason = reason;
	}

	private bool IsLoaded
	{
		get
		{
			lock (_stateLock)
				return _loaded;
		}
	}

	private async Task<SaveCoreResult> SaveCoreAsync(T normalized, byte[] content, CancellationToken cancellationToken)
	{
		if (!IsLoaded)
		{
			JsonDocumentLoadResult<T> load = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);

			if (load.Outcome is JsonDocumentLoadOutcome.Canceled)
				return new SaveCoreResult(new JsonDocumentSaveResult(JsonDocumentSaveOutcome.Canceled));
		}

		if (RejectionReason is { } reason)
			return new SaveCoreResult(new JsonDocumentSaveResult(JsonDocumentSaveOutcome.Rejected, reason));

		return await WriteAsync(normalized, content, cancellationToken).ConfigureAwait(false);
	}

	private async Task<SaveCoreResult> WriteAsync(T normalized, byte[] content, CancellationToken cancellationToken)
	{
		try
		{
			if (Path.GetDirectoryName(FilePath) is { } folder)
				Directory.CreateDirectory(folder);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new SaveCoreResult(new JsonDocumentSaveResult(JsonDocumentSaveOutcome.Failed, Exception: exception));
		}

		string? expectedHash;

		lock (_stateLock)
			expectedHash = _fileHash;

		var options = new AtomicWriteOptions { Precondition = token => FileMatchesAsync(expectedHash, token) };
		AtomicWriteResult written = await _writer.WriteAsync(destinationPath: FilePath, content, options, cancellationToken).ConfigureAwait(false);

		switch (written.Outcome)
		{
			case AtomicWriteOutcome.Written:
				lock (_stateLock)
				{
					_current = normalized;
					_fileHash = HashOf(content);
				}

				return new SaveCoreResult(new JsonDocumentSaveResult(JsonDocumentSaveOutcome.Saved));

			case AtomicWriteOutcome.Canceled:
				return new SaveCoreResult(new JsonDocumentSaveResult(JsonDocumentSaveOutcome.Canceled));

			case AtomicWriteOutcome.Rejected:
				return await ReloadAfterConflictAsync(cancellationToken).ConfigureAwait(false);

			default:
				return new SaveCoreResult(new JsonDocumentSaveResult(JsonDocumentSaveOutcome.Failed, Exception: written.Exception));
		}
	}

	// The file is not the one the store last saw, so the store takes over what the file holds, which also rejects it when it is unreadable.
	private async Task<SaveCoreResult> ReloadAfterConflictAsync(CancellationToken cancellationToken)
	{
		JsonDocumentLoadResult<T> reload = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);

		if (reload.Outcome is JsonDocumentLoadOutcome.Canceled)
			return new SaveCoreResult(new JsonDocumentSaveResult(JsonDocumentSaveOutcome.Conflict));

		return new SaveCoreResult(new JsonDocumentSaveResult(JsonDocumentSaveOutcome.Conflict, reload.RejectionReason, reload.Exception), reload);
	}

	// Runs once the content is staged, so a file that changed since the store last saw it ends the write before anything is published.
	private async Task<bool> FileMatchesAsync(string? expectedHash, CancellationToken cancellationToken)
	{
		try
		{
			byte[] bytes = await ReadFileAsync(cancellationToken).ConfigureAwait(false);
			return expectedHash is not null && string.Equals(HashOf(bytes), expectedHash, StringComparison.Ordinal);
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return expectedHash is null;
		}
	}

	private static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

	private async Task<JsonDocumentLoadResult<T>> LoadCoreAsync(CancellationToken cancellationToken)
	{
		(JsonDocumentLoadResult<T> load, string? fileHash) = await ReadAsync(cancellationToken).ConfigureAwait(false);

		if (load.Outcome is JsonDocumentLoadOutcome.Canceled)
			return load;

		lock (_stateLock)
		{
			_current = load.Value;
			_rejectionReason = load.RejectionReason;
			_fileHash = fileHash;
			_loaded = true;
		}

		return load;
	}

	// The hash is that of the bytes the load parsed, or null when the file held none or could not be read.
	private async Task<(JsonDocumentLoadResult<T> Load, string? FileHash)> ReadAsync(CancellationToken cancellationToken)
	{
		byte[] bytes;

		try
		{
			bytes = await ReadFileAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return (new JsonDocumentLoadResult<T>(JsonDocumentLoadOutcome.Canceled, Current), null);
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return (new JsonDocumentLoadResult<T>(JsonDocumentLoadOutcome.Missing, CreateNormalizedDefaults()), null);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return (RejectedLoad(exception.Message, exception), null);
		}

		string fileHash = HashOf(bytes);

		try
		{
			if (JsonSerializer.Deserialize(bytes, _typeInfo) is { } document)
				return (new JsonDocumentLoadResult<T>(JsonDocumentLoadOutcome.Read, Normalize(document)), fileHash);

			return (RejectedLoad("The file holds the JSON value null, not a settings document.", exception: null), fileHash);
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException)
		{
			return (RejectedLoad(exception.Message, exception), fileHash);
		}
	}

	private JsonDocumentLoadResult<T> RejectedLoad(string reason, Exception? exception) =>
		new(Outcome: JsonDocumentLoadOutcome.Rejected, Value: CreateNormalizedDefaults(), RejectionReason: reason, exception);

	// The file opens with write and delete sharing, so a read neither blocks nor fails a replace that happens meanwhile, and a sharing violation
	// from a program that holds the file without sharing is retried.
	private async Task<byte[]> ReadFileAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		SafeFileHandle? opened = null;

		await SharingViolationRetry
			.RunAsync(
				() =>
					opened = File.OpenHandle(
						path: FilePath,
						mode: FileMode.Open,
						access: FileAccess.Read,
						share: FileShare.ReadWrite | FileShare.Delete,
						options: FileOptions.Asynchronous
					),

				cancellationToken
			)
			.ConfigureAwait(false);

		using SafeFileHandle handle = opened ?? throw new InvalidOperationException("The retry ran the open without producing a handle.");

		long length = RandomAccess.GetLength(handle);

		if (length > MaxDocumentBytes)
			throw new IOException($"The file holds {length} bytes, which is past the {MaxDocumentBytes} bytes that a settings file may hold.");

		byte[] buffer = new byte[length];
		int total = 0;

		while (total < buffer.Length)
		{
			int read = await RandomAccess.ReadAsync(handle, buffer: buffer.AsMemory(total), fileOffset: total, cancellationToken).ConfigureAwait(false);

			if (read == 0)
				break;

			total += read;
		}

		return total == buffer.Length ? buffer : buffer[..total];
	}

	private async Task<bool> TryEnterAsync(CancellationToken cancellationToken)
	{
		try
		{
			await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
	}

	private T Normalize(T document)
	{
		if (_normalize is not { } normalize)
			return document;

		return normalize(document) ?? throw new InvalidOperationException("The normalize function returned null.");
	}

	private T CreateNormalizedDefaults() =>
		Normalize(_createDefaults() ?? throw new InvalidOperationException("The function that creates the defaults returned null."));

	private sealed record SaveCoreResult(JsonDocumentSaveResult Result, JsonDocumentLoadResult<T>? Reload = null);

	private void RaiseChanged(JsonDocumentLoadResult<T> load)
	{
		var args = new ChangedEventArgs<T>(load);

		if (_options.Dispatcher is { } dispatcher)
			dispatcher.Post(() => Changed?.Invoke(this, args));
		else
			Changed?.Invoke(this, args);
	}
}
