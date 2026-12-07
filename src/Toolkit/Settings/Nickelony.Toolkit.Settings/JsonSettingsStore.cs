using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Win32.SafeHandles;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.Settings;

/// <summary>
/// Keeps one settings document in a JSON file: it reads the file, applies the defaults, and replaces the file
/// atomically on a save.
/// </summary>
/// <typeparam name="T">The type of the settings document.</typeparam>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A file that exists but cannot be read as the document is rejected: the store reports why, holds the defaults,
/// and refuses every save until a load reads the file or finds it missing, so a hand edit survives until the user fixes
/// or removes it. A file that cannot be opened or read now ends the load as <see cref="JsonSettingsLoadOutcome.Failed"/>,
/// and the store refuses saves the same way until a load reads the file.
/// </description>
/// </item>
/// <item>
/// <description>
/// A save before the first load loads first, so it cannot overwrite a file that would have been rejected.
/// </description>
/// </item>
/// <item>
/// <description>
/// A save refuses
/// to overwrite a hand edit made after the store last read or wrote the file. It compares the content of the file
/// with what the store last saw, ends as <see cref="JsonSettingsSaveOutcome.Conflict"/>, and reloads the file.
/// With <see cref="JsonSettingsStoreOptions.ConflictPolicy"/> set to <see cref="JsonSettingsConflictPolicy.Merge"/>,
/// it merges instead, and still ends as <see cref="JsonSettingsSaveOutcome.Conflict"/> when the file cannot be read,
/// holds a value the document cannot take, or is replaced by another writer on every attempt of the merge. An edit made
/// between that check and the replace goes undetected, because nothing locks the file against other programs.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="JsonSettingsStoreOptions"/> adds three behaviors that are off by default: upgrade steps that bring a file
/// written by an older build up to the document, a default for a property of the wrong kind, and a merge with the file
/// on a conflict.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="UpdateAsync"/> builds the new document from the current one inside the same gate as a save, so two
/// updates that start at once both land. That holds within one store instance only: nothing locks the file against
/// another process or another store, and under <see cref="JsonSettingsConflictPolicy.Merge"/> a change built from a
/// stale document wins property by property, so a value computed from the old one, such as an increment or a list
/// append, can still drop the other writer's change. The gate is the guarantee; the conflict policy only detects or
/// merges.
/// </description>
/// </item>
/// <item>
/// <description>
/// A load, a save and an update never run at the same time. The store is safe from several threads, and its members
/// that wait for a file operation do not capture the calling context, so the synchronous members are safe from a UI
/// thread. They still block it: <see cref="Reload"/>, <see cref="Save"/> and <see cref="Update"/> return after the file
/// operation and, without a dispatcher in the options, after the handlers of <see cref="Changed"/>. A UI host passes
/// <see cref="JsonSettingsStoreOptions.Dispatcher"/>, and a handler never waits for the thread that called one of them.
/// </description>
/// </item>
/// </list>
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The operation gate is never disposed on purpose; a load or a save still waiting on it must not fault with an ObjectDisposedException."
)]
public sealed class JsonSettingsStore<T>
	where T : class
{
	private const long MaxDocumentBytes = 64L * 1024 * 1024;

	// A merge reads the file, merges and publishes with the precondition that the file is still the one it read; another writer that
	// wins that race makes the merge start over, and this many starts end it as a conflict.
	private const int MaxMergeAttempts = 3;

	private readonly AtomicFileWriter _writer;
	private readonly JsonSettingsStoreTestHooks _testHooks;
	private readonly JsonSettingsCodec<T> _codec;
	private readonly IReadOnlySet<string> _setValuedProperties;
	private readonly Func<T> _createDefaults;
	private readonly Func<T, T>? _normalize;
	private readonly JsonSettingsStoreOptions _options;
	private readonly SemaphoreSlim _operationGate = new(1, 1);
	private readonly object _stateLock = new();
	private readonly Action<Exception>? _reportFault;

	private T _current;
	private string? _rejectionReason;
	private bool _loaded;

	// The object form of the document as the store last read or wrote it, which a merge compares the document it saves with. Null unless
	// the options ask for a merge.
	private JsonObject? _knownObject;

	// The SHA-256 of the bytes the file held when the store last read or wrote it, or null when it held none.
	private string? _fileHash;

	/// <summary>Creates a store over a file that is not read until the first load or save.</summary>
	/// <param name="filePath">The path of the settings file, which is made absolute and normalized.</param>
	/// <param name="typeInfo">
	/// The metadata that serializes the document; its options decide the layout of the file.
	/// </param>
	/// <param name="createDefaults">
	/// Creates the document that stands for a missing or rejected file; it runs when the store is created
	/// and for each load that finds such a file, on any thread. The store publishes a serializer copy of the document, so a
	/// member that the serializer skips and that this function sets reads its constructor value in <see cref="Current"/>.
	/// </param>
	/// <param name="normalize">
	/// Returns the canonical form of a document, such as one with every number clamped into its range;
	/// the function must not return <see langword="null"/>. A <see langword="null"/> function keeps each document
	/// as it is. The store publishes a serializer copy of the result in <see cref="Current"/> and in the arguments of
	/// <see cref="Changed"/>, so a member that the serializer skips, such as a <c>[JsonIgnore]</c> member or a value that an
	/// ignore condition drops, holds its constructor value there, including one that this function sets.
	/// </param>
	/// <param name="options">
	/// The optional behavior, or <see langword="null"/> for <see cref="JsonSettingsStoreOptions.Default"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of a handler of <see cref="Changed"/> that threw, on the thread that raised the event, or
	/// <see langword="null"/> to drop it.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="filePath"/> is blank or names no local file.</exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="typeInfo"/> or <paramref name="createDefaults"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="createDefaults"/> or <paramref name="normalize"/> returns <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The store applies <paramref name="normalize"/> to the defaults, to every document
	/// it reads and to every document it saves. The function runs once per document and may return its argument.
	/// It runs on the calling thread when the store is created or saves a document, and on a thread-pool thread
	/// when a load reads a document or builds the defaults, so it does not depend on a thread. During an update it
	/// runs inside the gate, on the calling thread or a thread-pool thread. An exception it throws propagates to the
	/// caller.
	/// </remarks>
	public JsonSettingsStore(
		string filePath,
		JsonTypeInfo<T> typeInfo,
		Func<T> createDefaults,
		Func<T, T>? normalize = null,
		JsonSettingsStoreOptions? options = null,
		Action<Exception>? reportFault = null
	)
		: this(
			filePath,
			typeInfo: typeInfo ?? throw new ArgumentNullException(nameof(typeInfo)),
			createDefaults: createDefaults ?? throw new ArgumentNullException(nameof(createDefaults)),
			normalize,
			options,
			writer: new AtomicFileWriter(),
			reportFault: reportFault
		) { }

	internal JsonSettingsStore(
		string filePath,
		JsonTypeInfo<T> typeInfo,
		Func<T> createDefaults,
		Func<T, T>? normalize,
		JsonSettingsStoreOptions? options,
		AtomicFileWriter writer,
		JsonSettingsStoreTestHooks? testHooks = null,
		Action<Exception>? reportFault = null
	)
	{
		FilePath = LocalPath.Normalize(filePath);

		_createDefaults = createDefaults;
		_normalize = normalize;
		_options = options ?? JsonSettingsStoreOptions.Default;
		_codec = new JsonSettingsCodec<T>(typeInfo, _options);
		_setValuedProperties = new HashSet<string>(_options.SetValuedProperties, StringComparer.Ordinal);
		_writer = writer;
		_testHooks = testHooks ?? JsonSettingsStoreTestHooks.None;
		_reportFault = reportFault;
		_current = CreateNormalizedDefaults();
	}

	/// <summary>
	/// Raised after <see cref="Reload"/> or <see cref="ReloadAsync"/> replaced the current document,
	/// whatever the file held, and after a save that ended as <see cref="JsonSettingsSaveOutcome.Conflict"/>
	/// or <see cref="JsonSettingsSaveOutcome.Merged"/> replaced it; a reload that its token canceled raises nothing.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A save or an update that ends as <see cref="JsonSettingsSaveOutcome.Saved"/> raises no
	/// <see cref="Changed"/>, because the caller already holds that document. The store has released its operation
	/// gate when the event is raised, so a handler may load, save or update. The document that a handler reads from
	/// <see cref="ChangedEventArgs{T}.Load"/> is the store's own copy, the instance that <see cref="Current"/> returned when
	/// the event was raised, shared with every other handler, and must not be changed.
	/// </para>
	/// <para>
	/// Without <see cref="JsonSettingsStoreOptions.Dispatcher"/> the event runs on the thread that completed the load
	/// or the save that replaced the document, usually a thread-pool thread, and a synchronous <see cref="Reload"/>,
	/// <see cref="Save"/> or <see cref="Update"/> blocks its caller until the handlers return. A handler must not wait for
	/// the thread that called one of them, and a UI host passes the dispatcher of its UI, which raises the event there.
	/// </para>
	/// <para>
	/// A handler that throws is contained and reported to <c>reportFault</c> of the constructor, so it reaches neither
	/// the caller of the load or the save nor the handlers after it.
	/// </para>
	/// </remarks>
	public event EventHandler<ChangedEventArgs<T>>? Changed;

	/// <summary>The normalized path of the settings file.</summary>
	public string FilePath { get; }

	/// <summary>
	/// The document that the last load or save produced, or the normalized defaults before the first load.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The returned document is the store's own copy, shared with every handler of <see cref="Changed"/> and every
	/// reader of this property, and it must not be changed: a change reaches the store without a save, and the next
	/// <see cref="UpdateAsync"/> writes it. A caller that changes settings calls <see cref="UpdateAsync"/>, or saves a
	/// document of its own.
	/// </para>
	/// <para>
	/// After a load or a save the store holds a copy that the serializer made, never the instance that the caller of a
	/// load received or passed to <see cref="SaveAsync"/>. A member that the serializer skips, such as a <c>[JsonIgnore]</c>
	/// member or a value that an ignore condition drops (<c>WhenWritingNull</c>, <c>WhenWritingDefault</c>), holds its
	/// constructor value in it, including one that the normalize function or the function that creates the defaults set, so a
	/// host that keeps runtime-only state on the document moves it off the document or recomputes it from this property.
	/// </para>
	/// </remarks>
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

	/// <summary>Reads the file and replaces the current document, and raises no <see cref="Changed"/>.</summary>
	/// <returns>
	/// The load, whose value is the document that the store read. The store keeps a copy of it, so the caller owns the
	/// returned document.
	/// </returns>
	/// <exception cref="System.Text.Json.JsonException">The serializer failed while it copied the document.</exception>
	/// <exception cref="NotSupportedException">The serializer failed while it copied the document.</exception>
	/// <exception cref="InvalidOperationException">
	/// The normalize function or the function that creates the defaults returned <see langword="null"/>, the document serializes
	/// to the JSON value <see langword="null"/>, or a document that merges on a conflict serializes to no JSON object.
	/// </exception>
	/// <remarks>
	/// A host that loads once at startup calls this member. A host that reloads after the first load, because the file
	/// changed on disk, calls <see cref="Reload"/> or <see cref="ReloadAsync"/>, which raise <see cref="Changed"/> for the
	/// handlers that apply the new document.
	/// </remarks>
	public JsonSettingsLoadResult<T> Load() => LoadAsync(CancellationToken.None).GetAwaiter().GetResult();

	/// <summary>Reads the file and replaces the current document, and raises no <see cref="Changed"/>.</summary>
	/// <param name="cancellationToken">A token that can cancel the load.</param>
	/// <returns>
	/// The load, whose value is the document that the store read, which the caller owns because the store keeps a copy; a
	/// canceled token ends it as <see cref="JsonSettingsLoadOutcome.Canceled"/>, keeps the current document, and returns it
	/// as the value.
	/// </returns>
	/// <exception cref="System.Text.Json.JsonException">The serializer failed while it copied the document.</exception>
	/// <exception cref="NotSupportedException">The serializer failed while it copied the document.</exception>
	/// <exception cref="InvalidOperationException">
	/// The normalize function or the function that creates the defaults returned <see langword="null"/>, the document serializes
	/// to the JSON value <see langword="null"/>, or a document that merges on a conflict serializes to no JSON object.
	/// </exception>
	/// <remarks>
	/// A host that loads once at startup calls this member. A host that reloads after the first load, because the file
	/// changed on disk, calls <see cref="Reload"/> or <see cref="ReloadAsync"/>, which raise <see cref="Changed"/> for the
	/// handlers that apply the new document.
	/// </remarks>
	public async Task<JsonSettingsLoadResult<T>> LoadAsync(CancellationToken cancellationToken = default)
		=> (await LoadGatedAsync(cancellationToken).ConfigureAwait(false)).Load;

	/// <summary>Reads the file, replaces the current document and raises <see cref="Changed"/>.</summary>
	/// <returns>
	/// The load, whose value is the document that the store read. The store keeps a copy of it, so the caller owns the
	/// returned document.
	/// </returns>
	/// <exception cref="System.Text.Json.JsonException">The serializer failed while it copied the document.</exception>
	/// <exception cref="NotSupportedException">The serializer failed while it copied the document.</exception>
	/// <exception cref="InvalidOperationException">
	/// The normalize function or the function that creates the defaults returned <see langword="null"/>, the document serializes
	/// to the JSON value <see langword="null"/>, or a document that merges on a conflict serializes to no JSON object.
	/// </exception>
	/// <remarks>
	/// The call blocks until the file operation and, without a dispatcher in the options, the handlers of
	/// <see cref="Changed"/> finished, so a handler must not wait for the calling thread.
	/// </remarks>
	public JsonSettingsLoadResult<T> Reload() => ReloadAsync(CancellationToken.None).GetAwaiter().GetResult();

	/// <summary>
	/// Reads the file, replaces the current document and raises <see cref="Changed"/> unless the token canceled
	/// the load.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the reload.</param>
	/// <returns>
	/// The load, whose value is the document that the store read, which the caller owns because the store keeps a copy; a
	/// canceled token ends it as <see cref="JsonSettingsLoadOutcome.Canceled"/>, keeps the current document, and raises
	/// nothing.
	/// </returns>
	/// <exception cref="System.Text.Json.JsonException">The serializer failed while it copied the document.</exception>
	/// <exception cref="NotSupportedException">The serializer failed while it copied the document.</exception>
	/// <exception cref="InvalidOperationException">
	/// The normalize function or the function that creates the defaults returned <see langword="null"/>, the document serializes
	/// to the JSON value <see langword="null"/>, or a document that merges on a conflict serializes to no JSON object.
	/// </exception>
	public async Task<JsonSettingsLoadResult<T>> ReloadAsync(CancellationToken cancellationToken = default)
	{
		LoadCoreResult loaded = await LoadGatedAsync(cancellationToken).ConfigureAwait(false);

		if (loaded.Load.Outcome is not JsonSettingsLoadOutcome.Canceled)
			RaiseChanged(loaded.Announced);

		return loaded.Load;
	}

	/// <summary>Replaces the file with a document and makes a copy of it the current one.</summary>
	/// <param name="document">The document to save; the store keeps a copy of its normalized form.</param>
	/// <returns>How the save ended; the file is not written while it is rejected.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The normalize function returned <see langword="null"/>, the document serializes to the JSON value
	/// <see langword="null"/>, or a document that carries a version or merges on a conflict serializes to no JSON object.
	/// </exception>
	/// <exception cref="System.Text.Json.JsonException">The serializer failed while it serialized the document.</exception>
	/// <exception cref="NotSupportedException">The serializer failed while it serialized the document.</exception>
	/// <remarks>
	/// The call blocks until the file operation and, for a save that ends as <see cref="JsonSettingsSaveOutcome.Conflict"/>
	/// or <see cref="JsonSettingsSaveOutcome.Merged"/> without a dispatcher in the options, the handlers of
	/// <see cref="Changed"/> finished, so a handler must not wait for the calling thread.
	/// </remarks>
	public JsonSettingsSaveResult Save(T document) => SaveAsync(document, CancellationToken.None).GetAwaiter().GetResult();

	/// <summary>Replaces the file with a document and makes a copy of it the current one.</summary>
	/// <param name="document">The document to save; the store keeps a copy of its normalized form.</param>
	/// <param name="cancellationToken">A token that can cancel the save.</param>
	/// <returns>
	/// How the save ended; the file is not written while it is rejected or when it changed since the store
	/// last saw it, and a failed write keeps the old file and the old document. A task that faults carries the
	/// exceptions listed below.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The normalize function returned <see langword="null"/>, the document serializes to the JSON value
	/// <see langword="null"/>, or a document that carries a version or merges on a conflict serializes to no JSON object.
	/// </exception>
	/// <exception cref="System.Text.Json.JsonException">The serializer failed while it serialized the document.</exception>
	/// <exception cref="NotSupportedException">The serializer failed while it serialized the document.</exception>
	/// <remarks>
	/// The call faults its task with the exceptions above, and nothing is written. The store keeps a copy of the
	/// document that the serializer made, so <see cref="Current"/> never is the instance that the caller passed, and a
	/// member that the serializer skips holds its constructor value in it. The write
	/// goes through <see cref="AtomicFileWriter"/>, and the store creates the folder of the file when it is missing.
	/// A file that another program changed, created or deleted since the last load or save ends the save
	/// as <see cref="JsonSettingsSaveOutcome.Conflict"/> under <see cref="JsonSettingsConflictPolicy.Refuse"/>,
	/// and is merged under <see cref="JsonSettingsConflictPolicy.Merge"/>,
	/// unless the merge cannot read the file, finds a value the document cannot take, or keeps losing
	/// to another writer, which also ends the save as <see cref="JsonSettingsSaveOutcome.Conflict"/>. On a conflict,
	/// the store reloads the file, raises <see cref="Changed"/>, and rejects the file when it cannot be read
	/// as the document; a reload that the token canceled raises nothing and keeps <see cref="Current"/>. A save writes
	/// the form of the document, not an edit of the file, so a comment that the file
	/// held is lost when the serializer skips comments, and so is the layout of a hand edit. A document built from
	/// <see cref="Current"/> can overwrite a change that another caller of this store saved meanwhile, without
	/// a conflict, so a caller that changes the current document uses <see cref="UpdateAsync"/> instead.
	/// </remarks>
	public async Task<JsonSettingsSaveResult> SaveAsync(T document, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(document);

		T normalized = Normalize(document);

		// The caller may change the document once this call returns, so the call serializes it before it waits for the gate.
		SavePayload payload = CreatePayload(normalized);

		// The store keeps a copy of its own, so a later change of the caller's document never reaches Current.
		// A store of the plain form copies from the bytes it wrote, which spares a second serialization.
		T held = payload.Content is { } written && !_codec.UsesObjectForm ? _codec.CloneFrom(written) : _codec.Clone(normalized);

		if (!await TryEnterAsync(cancellationToken).ConfigureAwait(false))
			return new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Canceled);

		SaveCoreResult saveResult;

		try
		{
			saveResult = await SaveCoreAsync(held, payload, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_operationGate.Release();
		}

		if (saveResult.Reload is { } reload)
			RaiseChanged(reload);

		return saveResult.Result;
	}

	/// <summary>
	/// Builds a document from the current one and replaces the file with it, without losing a change that another
	/// caller of this store saved meanwhile.
	/// </summary>
	/// <param name="update">
	/// Receives a copy of the current document and returns the document to save; it may change the copy and return
	/// it. It runs once inside the gate, on the calling thread or a thread-pool thread, so it must not touch the UI.
	/// </param>
	/// <returns>How the save ended, as <see cref="SaveAsync"/> reports it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="update"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="update"/> returns <see langword="null"/>, or the document serializes to the JSON value
	/// <see langword="null"/>.
	/// </exception>
	/// <exception cref="System.Text.Json.JsonException">
	/// The serializer failed while it copied the current document or serialized the result.
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// The serializer failed while it copied the current document or serialized the result.
	/// </exception>
	/// <remarks>
	/// It waits for the gate of the store, so calling it from the update function of the same store waits forever. It
	/// also blocks until the handlers of <see cref="Changed"/> finished for an update that ends as
	/// <see cref="JsonSettingsSaveOutcome.Conflict"/> or <see cref="JsonSettingsSaveOutcome.Merged"/> without a dispatcher
	/// in the options, so a handler must not wait for the calling thread. See <see cref="UpdateAsync"/> for the rules of
	/// the update function.
	/// </remarks>
	public JsonSettingsSaveResult Update(Func<T, T> update) => UpdateAsync(update, CancellationToken.None).GetAwaiter().GetResult();

	/// <summary>
	/// Builds a document from the current one and replaces the file with it, without losing a change that another
	/// caller of this store saved meanwhile.
	/// </summary>
	/// <param name="update">
	/// Receives a copy of the current document and returns the document to save; it may change the copy and return
	/// it. It runs once inside the gate, on the calling thread or a thread-pool thread, so it must not touch the UI.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the update.</param>
	/// <returns>
	/// How the save ended, as <see cref="SaveAsync"/> reports it. A token canceled before the write is published
	/// ends it as <see cref="JsonSettingsSaveOutcome.Canceled"/> and writes nothing.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="update"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="update"/> returns <see langword="null"/>, or the document serializes to the JSON value
	/// <see langword="null"/>.
	/// </exception>
	/// <exception cref="System.Text.Json.JsonException">
	/// The serializer failed while it copied the current document or serialized the result.
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// The serializer failed while it copied the current document or serialized the result.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A caller that copies <see cref="Current"/>, changes the copy and calls <see cref="SaveAsync"/> builds its document
	/// before the save of another caller lands, and the file then still matches what the store last wrote, so the save
	/// succeeds and drops the other change without a conflict. This method closes that gap: it takes the gate, loads
	/// first when the store has not loaded, runs <paramref name="update"/> on the current document, and writes the
	/// result before it releases the gate. Use it for every change that depends on the document as it is now.
	/// </para>
	/// <para>
	/// The guarantee covers the callers of one store instance, and no more. It is not a lock on the file. Another
	/// process, or another store over the same file, ends the call as <see cref="JsonSettingsSaveOutcome.Conflict"/>
	/// or <see cref="JsonSettingsSaveOutcome.Merged"/>. A <see cref="JsonSettingsSaveOutcome.Conflict"/> means the
	/// store reloaded the file and raised <see cref="Changed"/>, unless the token canceled the reload, in which case
	/// <see cref="Current"/> stays as it was and nothing is raised; the caller calls again, so the function runs on
	/// the reloaded document. A <see cref="JsonSettingsSaveOutcome.Merged"/> means the update was written merged with
	/// the other writer's change; the caller must not call again, and <see cref="Current"/> holds the merged
	/// document. Under <see cref="JsonSettingsConflictPolicy.Merge"/> a property that the update changed wins over
	/// the other writer's value, so a value computed from the document the store held, such as an increment or a
	/// list append, can still drop the other writer's change. The gate is the guarantee; the policy only detects or
	/// merges.
	/// </para>
	/// <para>
	/// <paramref name="update"/> runs once inside the gate, on the calling thread or a thread-pool thread, so it does
	/// not depend on a thread and must not touch the UI. It must be quick. It must not load, reload, save or update
	/// through this store, because those wait for the gate forever; reading <see cref="Current"/> or
	/// <see cref="RejectionReason"/> is fine.
	/// </para>
	/// <para>
	/// The function receives a copy that the serializer makes, and its changes reach <see cref="Current"/> only when
	/// the write lands: a throw or a failed write keeps <see cref="Current"/>, and a conflict replaces it with the
	/// reloaded file. A member that the serializer skips, such as one marked <c>[JsonIgnore]</c>, a non-public member
	/// without <c>[JsonInclude]</c>, a read-only member, or a field while <c>IncludeFields</c> is off, holds its
	/// constructor value in the copy, not the value it has in <see cref="Current"/>. After an update that ends as
	/// <see cref="JsonSettingsSaveOutcome.Saved"/>, <see cref="Current"/> holds that constructor value unless the
	/// function sets the member. After <see cref="JsonSettingsSaveOutcome.Merged"/>, <see cref="Current"/> is read
	/// back from the merged JSON, so the member holds its constructor value either way, and a save that ends as
	/// <see cref="JsonSettingsSaveOutcome.Merged"/> does the same. A save that ends as
	/// <see cref="JsonSettingsSaveOutcome.Saved"/> holds a copy that the serializer made of the document, never the
	/// caller's instance, so the member holds its constructor value there too.
	/// </para>
	/// <para>
	/// An exception that <paramref name="update"/> throws propagates and nothing is written, and so does an exception
	/// of the serializer while it copies the current document or serializes the result, and the
	/// <see cref="InvalidOperationException"/> for a document that serializes to the JSON value
	/// <see langword="null"/>. The store applies the normalize function to the result, and a result that is
	/// <see langword="null"/> throws <see cref="InvalidOperationException"/>. A token canceled before the write is
	/// published writes nothing. A rejected file ends the call as <see cref="JsonSettingsSaveOutcome.Rejected"/>
	/// without running <paramref name="update"/>. An update that ends as <see cref="JsonSettingsSaveOutcome.Saved"/>
	/// raises no <see cref="Changed"/>.
	/// </para>
	/// </remarks>
	public async Task<JsonSettingsSaveResult> UpdateAsync(Func<T, T> update, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(update);

		if (!await TryEnterAsync(cancellationToken).ConfigureAwait(false))
			return new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Canceled);

		SaveCoreResult saveResult;

		try
		{
			saveResult = await UpdateCoreAsync(update, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_operationGate.Release();
		}

		if (saveResult.Reload is { } reload)
			RaiseChanged(reload);

		return saveResult.Result;
	}

	/// <summary>
	/// Rejects the file because the host refused its content, so the store refuses every save until a load reads
	/// the file again.
	/// </summary>
	/// <param name="reason">Why the host refused the content.</param>
	/// <exception cref="ArgumentException"><paramref name="reason"/> is blank.</exception>
	/// <remarks>
	/// A host calls it after it applied the document and found it invalid in a way the store cannot see, such as two
	/// commands on one key chord.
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

	private async Task<SaveCoreResult> SaveCoreAsync(T held, SavePayload payload, CancellationToken cancellationToken)
	{
		if (await PrepareSaveAsync(cancellationToken).ConfigureAwait(false) is { } stop)
			return stop;

		return await PublishAsync(held, payload, cancellationToken).ConfigureAwait(false);
	}

	private async Task<SaveCoreResult> UpdateCoreAsync(Func<T, T> update, CancellationToken cancellationToken)
	{
		if (await PrepareSaveAsync(cancellationToken).ConfigureAwait(false) is { } stop)
			return stop;

		if (cancellationToken.IsCancellationRequested)
			return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Canceled));

		T working = _codec.Clone(Current);
		T normalized = Normalize(update(working) ?? throw new InvalidOperationException("The update function returned null."));

		return await PublishAsync(normalized, CreatePayload(normalized), cancellationToken).ConfigureAwait(false);
	}

	// Loads the file when the store has not, and returns the end of the save when that was canceled or the file is rejected.
	private async Task<SaveCoreResult?> PrepareSaveAsync(CancellationToken cancellationToken)
	{
		if (!IsLoaded)
		{
			LoadCoreResult loaded = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);

			if (loaded.Load.Outcome is JsonSettingsLoadOutcome.Canceled)
				return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Canceled));
		}

		if (RejectionReason is { } reason)
			return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Rejected, reason));

		return null;
	}

	private SavePayload CreatePayload(T normalized) =>
		_options.ConflictPolicy is JsonSettingsConflictPolicy.Merge
			? new SavePayload(Object: _codec.ToObject(normalized))
			: new SavePayload(Content: _codec.Encode(normalized));

	private async Task<SaveCoreResult> PublishAsync(T held, SavePayload payload, CancellationToken cancellationToken)
	{
		if (CreateFolder() is { } failure)
			return failure;

		return payload.Object is { } saved
			? await MergeAsync(held, saved, cancellationToken).ConfigureAwait(false)
			: await WriteAsync(held, payload.Content ?? [], cancellationToken).ConfigureAwait(false);
	}

	private SaveCoreResult? CreateFolder()
	{
		try
		{
			if (Path.GetDirectoryName(FilePath) is { } folder)
				Directory.CreateDirectory(folder);

			return null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Failed, Exception: exception));
		}
	}

	private async Task<SaveCoreResult> WriteAsync(T held, byte[] content, CancellationToken cancellationToken)
	{
		string? expectedHash;

		lock (_stateLock)
			expectedHash = _fileHash;

		var options = new AtomicWriteOptions { CheckPreconditionAsync = token => FileMatchesAsync(expectedHash, token) };
		AtomicWriteResult written = await _writer.WriteAsync(destinationPath: FilePath, content, options, cancellationToken).ConfigureAwait(false);

		switch (written.Outcome)
		{
			case AtomicWriteOutcome.Written:
				lock (_stateLock)
				{
					_current = held;
					_fileHash = HashOf(content);
				}

				return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Saved));

			case AtomicWriteOutcome.Canceled:
				return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Canceled));

			case AtomicWriteOutcome.Rejected:
				return await ReloadAfterConflictAsync(cancellationToken).ConfigureAwait(false);

			case AtomicWriteOutcome.PublishStateUnknown:
				switch (await ReadBackAsync(content, replacedHash: expectedHash).ConfigureAwait(false))
				{
					case ReadBackOutcome.HoldsNewBytes:
						lock (_stateLock)
						{
							_current = held;
							_fileHash = HashOf(content);
						}

						return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Saved));

					case ReadBackOutcome.HoldsReplacedBytes:
						return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Failed, Exception: written.Exception));

					default:
						return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.PublishStateUnknown, Exception: written.Exception));
				}

			default:
				return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Failed, Exception: written.Exception));
		}
	}

	// Merges the document with the file as it is now and publishes the merge, starting over when another writer replaced the file in between.
	private async Task<SaveCoreResult> MergeAsync(T held, JsonObject saved, CancellationToken cancellationToken)
	{
		JsonObject known;
		string? knownHash;

		lock (_stateLock)
		{
			known = _knownObject ?? [];
			knownHash = _fileHash;
		}

		for (int attempt = 1; ; attempt++)
		{
			(byte[]? fileBytes, SaveCoreResult? stop) = await ReadFileForMergeAsync(cancellationToken).ConfigureAwait(false);

			if (stop is not null)
				return stop;

			if (_testHooks.AfterMergeRead is { } afterRead)
				await afterRead(attempt).ConfigureAwait(false);

			string? fileHash = fileBytes is null ? null : HashOf(fileBytes);
			JsonObject file = [];
			int fileVersion = 0;

			if (fileBytes is not null)
			{
				JsonSettingsParseResult parse = _codec.Parse(fileBytes);

				// A file that cannot be read is the other writer's, so the save ends as a conflict and the store rejects the file.
				if (parse.Node is not JsonObject parsed)
					return await ReloadAfterConflictAsync(cancellationToken).ConfigureAwait(false);

				file = parsed;
				fileVersion = parse.FileVersion;
			}

			JsonObject merged = JsonSettingsMerger.Merge(file, known, saved, sets: _setValuedProperties);
			JsonSettingsDecodeResult<T> decoding = _codec.Decode(merged);

			// A merge that no document can be read from means the file holds a value the document cannot take, which a conflict rejects.
			if (decoding.Document is not { } mergedDocument)
				return await ReloadAfterConflictAsync(cancellationToken).ConfigureAwait(false);

			byte[] content = _codec.Encode(merged, Math.Max(_codec.Version, fileVersion));
			var options = new AtomicWriteOptions { CheckPreconditionAsync = token => FileMatchesAsync(fileHash, token) };

			AtomicWriteResult written = await _writer
				.WriteAsync(destinationPath: FilePath, content, options, cancellationToken)
				.ConfigureAwait(false);

			switch (written.Outcome)
			{
				case AtomicWriteOutcome.Written:
					return CommitMerge(
						held,
						saved,
						mergedDocument,
						issues: decoding.Issues,
						content,
						tookFromFile: !string.Equals(fileHash, knownHash, StringComparison.Ordinal)
					);

				case AtomicWriteOutcome.Canceled:
					return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Canceled));

				case AtomicWriteOutcome.Rejected when attempt < MaxMergeAttempts:
					continue;

				case AtomicWriteOutcome.Rejected:
					return await ReloadAfterConflictAsync(cancellationToken).ConfigureAwait(false);

				case AtomicWriteOutcome.PublishStateUnknown:
					switch (await ReadBackAsync(content, replacedHash: fileHash).ConfigureAwait(false))
					{
						case ReadBackOutcome.HoldsNewBytes:
							return CommitMerge(
								held,
								saved,
								mergedDocument,
								issues: decoding.Issues,
								content,
								tookFromFile: !string.Equals(fileHash, knownHash, StringComparison.Ordinal)
							);

						case ReadBackOutcome.HoldsReplacedBytes:
							return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Failed, Exception: written.Exception));

						default:
							return new SaveCoreResult(
								new JsonSettingsSaveResult(JsonSettingsSaveOutcome.PublishStateUnknown, Exception: written.Exception)
							);
					}

				default:
					return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Failed, Exception: written.Exception));
			}
		}
	}

	// A merge over a file that did not change since the store saw it leaves the document the caller passed as the current one. Otherwise, the
	// store holds the merged document and announces it, because the caller's copy is out of date.
	private SaveCoreResult CommitMerge(
		T held,
		JsonObject saved,
		T mergedDocument,
		IReadOnlyList<JsonSettingsPropertyIssue> issues,
		byte[] content,
		bool tookFromFile
	)
	{
		T current = tookFromFile ? Normalize(mergedDocument) : held;
		JsonObject known = tookFromFile ? _codec.ToObject(current) : saved;

		lock (_stateLock)
		{
			_current = current;
			_knownObject = known;
			_fileHash = HashOf(content);
		}

		if (!tookFromFile)
			return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Saved));

		var reload = new JsonSettingsLoadResult<T>(JsonSettingsLoadOutcome.Read, current) { PropertyIssues = issues };

		return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Merged), reload);
	}

	// The bytes of the file, or none when it does not exist; the result carries the end of the save when the file cannot be read.
	private async Task<(byte[]? Bytes, SaveCoreResult? Stop)> ReadFileForMergeAsync(CancellationToken cancellationToken)
	{
		try
		{
			return (await ReadFileAsync(cancellationToken).ConfigureAwait(false), null);
		}
		catch (OperationCanceledException)
		{
			return (null, new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Canceled)));
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return (null, null);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return (null, new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Failed, Exception: exception)));
		}
	}

	// The file is not the one the store last saw, so the store takes over what the file holds, which also rejects it when it is unreadable.
	private async Task<SaveCoreResult> ReloadAfterConflictAsync(CancellationToken cancellationToken)
	{
		LoadCoreResult reload = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);

		if (reload.Load.Outcome is JsonSettingsLoadOutcome.Canceled)
			return new SaveCoreResult(new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Conflict));

		return new SaveCoreResult(
			new JsonSettingsSaveResult(JsonSettingsSaveOutcome.Conflict, reload.Load.RejectionReason, reload.Load.Exception),
			reload.Announced
		);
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

	// Learns what a write whose final replace raised an error of unknown effect left in the file. The write is over, so the read ignores any token:
	// the answer must not depend on a cancel that arrives late. A file that cannot be read, or that holds neither document, stays unknown.
	private async Task<ReadBackOutcome> ReadBackAsync(byte[] content, string? replacedHash)
	{
		try
		{
			byte[] bytes = await ReadFileAsync(CancellationToken.None).ConfigureAwait(false);
			string hash = HashOf(bytes);

			if (string.Equals(hash, HashOf(content), StringComparison.Ordinal))
				return ReadBackOutcome.HoldsNewBytes;

			return string.Equals(hash, replacedHash, StringComparison.Ordinal) ? ReadBackOutcome.HoldsReplacedBytes : ReadBackOutcome.Unknown;
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return replacedHash is null ? ReadBackOutcome.HoldsReplacedBytes : ReadBackOutcome.Unknown;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
		{
			return ReadBackOutcome.Unknown;
		}
	}

	private static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

	private async Task<LoadCoreResult> LoadGatedAsync(CancellationToken cancellationToken)
	{
		if (!await TryEnterAsync(cancellationToken).ConfigureAwait(false))
		{
			var canceled = new JsonSettingsLoadResult<T>(JsonSettingsLoadOutcome.Canceled, Current);

			return new LoadCoreResult(canceled, canceled);
		}

		try
		{
			return await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_operationGate.Release();
		}
	}

	private async Task<LoadCoreResult> LoadCoreAsync(CancellationToken cancellationToken)
	{
		(JsonSettingsLoadResult<T> load, string? fileHash) = await ReadAsync(cancellationToken).ConfigureAwait(false);

		if (load.Outcome is JsonSettingsLoadOutcome.Canceled)
			return new LoadCoreResult(load, load);

		// The store keeps a copy of its own: the caller of the load owns load.Value, and the handlers of Changed share the copy that
		// Current returns.
		T held = _codec.Clone(load.Value);
		JsonObject? known = _options.ConflictPolicy is JsonSettingsConflictPolicy.Merge ? _codec.ToObject(held) : null;

		lock (_stateLock)
		{
			_current = held;
			_knownObject = known;
			_rejectionReason = load.RejectionReason;
			_fileHash = fileHash;
			_loaded = true;
		}

		return new LoadCoreResult(load, load with { Value = held });
	}

	// The hash is that of the bytes the load parsed, or null when the file held none or could not be read.
	private async Task<(JsonSettingsLoadResult<T> Load, string? FileHash)> ReadAsync(CancellationToken cancellationToken)
	{
		byte[] bytes;

		try
		{
			bytes = await ReadFileAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return (new JsonSettingsLoadResult<T>(JsonSettingsLoadOutcome.Canceled, Current), null);
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return (new JsonSettingsLoadResult<T>(JsonSettingsLoadOutcome.Missing, CreateNormalizedDefaults()), null);
		}
		catch (InvalidDataException exception)
		{
			return (RejectedLoad(exception.Message, exception), null);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return (new JsonSettingsLoadResult<T>(JsonSettingsLoadOutcome.Failed, CreateNormalizedDefaults(), exception.Message, exception), null);
		}

		string fileHash = HashOf(bytes);
		JsonSettingsParseResult parse = _codec.Parse(bytes);

		if (parse.Node is null)
			return (RejectedLoad(parse.RejectionReason ?? "The file could not be read.", parse.Exception), fileHash);

		JsonSettingsDecodeResult<T> decoding = _codec.Decode(parse.Node);

		if (decoding.Document is null)
			return (RejectedLoad(decoding.RejectionReason ?? "The file could not be read.", decoding.Exception), fileHash);

		var load = new JsonSettingsLoadResult<T>(JsonSettingsLoadOutcome.Read, Normalize(decoding.Document)) { PropertyIssues = decoding.Issues };

		return (load, fileHash);
	}

	private JsonSettingsLoadResult<T> RejectedLoad(string reason, Exception? exception) =>
		new(Outcome: JsonSettingsLoadOutcome.Rejected, Value: CreateNormalizedDefaults(), RejectionReason: reason, exception);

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
			throw new InvalidDataException($"The file holds {length} bytes, which is past the {MaxDocumentBytes} bytes that a settings file may hold.");

		byte[] buffer = new byte[length];
		int total = 0;

		while (total < buffer.Length)
		{
			int read = await RandomAccess
				.ReadAsync(handle, buffer: buffer.AsMemory(total), fileOffset: total, cancellationToken)
				.ConfigureAwait(false);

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

	// What the file holds after a write whose final replace raised an error of unknown effect.
	private enum ReadBackOutcome
	{
		Unknown,
		HoldsNewBytes,
		HoldsReplacedBytes,
	}

	private sealed record SaveCoreResult(JsonSettingsSaveResult Result, JsonSettingsLoadResult<T>? Reload = null);

	// What a load produced for its caller, and the same load carrying the store's own copy, which Changed announces.
	private sealed record LoadCoreResult(JsonSettingsLoadResult<T> Load, JsonSettingsLoadResult<T> Announced);

	// What a save writes: the finished bytes, or the object form of the document that a merge composes the bytes from.
	private sealed record SavePayload(byte[]? Content = null, JsonObject? Object = null);

	private void RaiseChanged(JsonSettingsLoadResult<T> load)
	{
		var args = new ChangedEventArgs<T>(load);

		if (_options.Dispatcher is { } dispatcher)
			dispatcher.Post(() => RaiseChangedNow(args));
		else
			RaiseChangedNow(args);
	}

	// Each handler is contained on its own, so one that throws neither reaches the caller of the load or the save, whose file operation
	// finished, nor the dispatcher, nor hides the change from the next handler.
	private void RaiseChangedNow(ChangedEventArgs<T> args)
	{
		if (Changed is not { } subscribers)
			return;

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler<ChangedEventArgs<T>>)subscriber;
			_ = CallbackContainment.TryRun(() => handler(this, args), ReportFault);
		}
	}

	private void ReportFault(Exception exception)
	{
		if (_reportFault is not { } reportFault)
			return;

		try
		{
			reportFault(exception);
		}
		catch (Exception)
		{
			// A reporter that throws has nowhere left to report to, and a fault of a handler must not reach the thread that raised the event.
		}
	}
}
