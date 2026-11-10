namespace Nickelony.Lsp.Provider;

/// <summary>
/// Stores the mirrored state of one tracked language-server document: its path, content, version, leases and cached server payloads.
/// </summary>
/// <remarks>
/// <para>
/// Individual property reads and mutations are atomic, but a multi-field view (for example the path/URI pair during a rename) is only consistent
/// through <see cref="CreateSnapshot"/>.
/// </para>
/// <para>
/// The payload caches are read and written only under the lock of the owning <see cref="MirroredDocumentTracker"/>, so they need no synchronization
/// of their own.
/// </para>
/// </remarks>
internal sealed class TrackedDocumentState
{
	// The number of tracked versions back from the current one that keep the host's number for their text.
	private const int HostVersionHistoryLength = 64;

	/// <summary>
	/// The host version that stands for a text whose host version is lost. The provider rejects the lowest <see langword="long"/> as a host version,
	/// so an edit that states it matches no version of any document.
	/// </summary>
	internal const long UnmappedHostVersion = long.MinValue;

	private readonly object _stateSyncRoot = new();

	private string _filePath;
	private string _uri;

	private DocumentUri _documentUri;
	private string _content;

	private int _version;
	private bool _isOpen;

	// Set while the server holds the document open but the tracker cannot vouch for the text it holds, because a send was canceled
	// after the tracked content was committed. Only a full-text change clears it.
	private bool _isServerContentUnknown;

	private long _lastAccessStamp;

	// One cache per feature slot, created on first use.
	private readonly Dictionary<object, IPayloadCache> _payloadCaches = [];

	// The host's version of the text each recent tracked version holds, so an edit the server computed for an earlier version still maps to the
	// host's number for that text. A version without an entry carries text the host stated no version for.
	private readonly Dictionary<int, long> _hostVersions = [];

	// The versions of _hostVersions, oldest first, because a version is recorded once and only a later one follows it.
	private readonly Queue<int> _hostVersionOrder = [];

	// Whether the host ever stated a version for this document, which tells a document the host numbers from one it does not.
	private bool _hostStatedVersion;

	/// <summary>Initializes a new instance of the <see cref="TrackedDocumentState"/> class from an initial-state payload.</summary>
	/// <param name="initialState">The initial tracked-document state.</param>
	internal TrackedDocumentState(TrackedDocumentDescriptor initialState)
	{
		_filePath = initialState.FilePath;
		_uri = initialState.Uri;
		_documentUri = initialState.DocumentUri ?? DocumentUri.FromLocalPath(initialState.FilePath);
		_content = initialState.Content;
		_version = initialState.Version;
		_isOpen = initialState.IsOpen;
		_lastAccessStamp = initialState.LastAccessStamp;

		Leases = new DocumentLeaseCounts(initialState.OpenLeaseCount, initialState.RequestLeaseCount);

		RecordHostVersion(initialState.HostVersion);
	}

	/// <summary>The normalized file path.</summary>
	internal string FilePath
	{
		get
		{
			lock (_stateSyncRoot)
				return _filePath;
		}
	}

	/// <summary>The file URI mirrored to the server.</summary>
	internal string Uri
	{
		get
		{
			lock (_stateSyncRoot)
				return _uri;
		}
	}

	/// <summary>The URI the host supplied when it created, last opened or renamed the record.</summary>
	internal DocumentUri DocumentUri
	{
		get
		{
			lock (_stateSyncRoot)
				return _documentUri;
		}
	}

	/// <summary>The latest synchronized content.</summary>
	internal string Content
	{
		get
		{
			lock (_stateSyncRoot)
				return _content;
		}
	}

	internal int Version
	{
		get
		{
			lock (_stateSyncRoot)
				return _version;
		}
	}

	/// <summary>Indicates whether the server currently considers the document open.</summary>
	internal bool IsOpen
	{
		get
		{
			lock (_stateSyncRoot)
				return _isOpen;
		}
	}

	/// <summary>Indicates whether the server holds the document open with text the tracker cannot vouch for.</summary>
	/// <remarks>
	/// The next synchronization sends the whole text, even when it equals the tracked text, because the server may or may not have received
	/// the canceled change.
	/// </remarks>
	internal bool IsServerContentUnknown
	{
		get
		{
			lock (_stateSyncRoot)
				return _isServerContentUnknown;
		}
	}

	/// <summary>The access stamp used for idle-document eviction ordering.</summary>
	internal long LastAccessStamp
	{
		get
		{
			lock (_stateSyncRoot)
				return _lastAccessStamp;
		}
	}

	/// <summary>The active ownership leases for the document.</summary>
	internal DocumentLeaseCounts Leases { get; }

	/// <summary>Creates a stable snapshot of the current tracked document state.</summary>
	/// <returns>The current document snapshot.</returns>
	internal MirroredDocumentSnapshot CreateSnapshot()
	{
		lock (_stateSyncRoot)
			return new(filePath: _filePath, uri: _uri, content: _content, version: _version, documentUri: _documentUri);
	}

	/// <summary>Takes the URI a host opened the document with, so the events raised for it from now on carry that URI.</summary>
	/// <param name="documentUri">The URI the host supplied to the open.</param>
	internal void AdoptDocumentUri(DocumentUri documentUri)
	{
		lock (_stateSyncRoot)
			_documentUri = documentUri;
	}

	/// <summary>Returns the payload cache a feature keeps in this document, creating it on first use.</summary>
	/// <typeparam name="TCache">The cache type of the slot.</typeparam>
	/// <param name="slot">The slot that names the feature's cache.</param>
	/// <returns>The cache of the slot.</returns>
	internal TCache GetPayloadCache<TCache>(PayloadSlot<TCache> slot)
		where TCache : class, IPayloadCache, new()
	{
		if (_payloadCaches.TryGetValue(slot, out IPayloadCache? existing))
			return (TCache)existing;

		var created = new TCache();
		_payloadCaches[slot] = created;

		return created;
	}

	/// <summary>Drops every cached payload because the cached payloads describe content that is gone.</summary>
	internal void ClearPayloadCaches()
	{
		foreach (IPayloadCache cache in _payloadCaches.Values)
			cache.Clear();
	}

	/// <summary>Drops the version stamp of every payload cache and keeps the payloads.</summary>
	internal void ResetPayloadVersionStamps()
	{
		foreach (IPayloadCache cache in _payloadCaches.Values)
			cache.ResetVersionStamp();
	}

	/// <summary>Updates the access stamp used for idle-document eviction ordering.</summary>
	/// <param name="lastAccessStamp">The new access stamp.</param>
	/// <remarks>
	/// Stamps must only advance while the tracker lock is held: idle documents are sorted by stamp under that lock during trimming,
	/// and out-of-lock advances can violate the sort's comparer contract.
	/// </remarks>
	internal void SetLastAccessStamp(long lastAccessStamp)
	{
		lock (_stateSyncRoot)
			_lastAccessStamp = lastAccessStamp;
	}

	/// <summary>Reopens the tracked server document with fresh content and a new version.</summary>
	/// <param name="content">The reopened content.</param>
	/// <param name="hostVersion">
	/// The host's version of <paramref name="content"/>, or <see langword="null"/> when the host stated none; the reopened text keeps the host
	/// version of the tracked text when the content is the same.
	/// </param>
	internal void ReopenDocument(string content, long? hostVersion = null)
	{
		lock (_stateSyncRoot)
		{
			AdvanceVersion(content, hostVersion);

			_isOpen = true;
			_isServerContentUnknown = false;
		}
	}

	/// <summary>Replaces the tracked content and advances the version.</summary>
	/// <param name="content">The replacement content.</param>
	/// <param name="hostVersion">
	/// The host's version of <paramref name="content"/>, or <see langword="null"/> when the host stated none; the replacement keeps the host version
	/// of the tracked text when the content is the same.
	/// </param>
	/// <returns>The content tracked before the replacement.</returns>
	/// <remarks>
	/// The replacement clears the unknown server content, because the caller sends the whole text when the server content was unknown.
	/// </remarks>
	internal string ReplaceContent(string content, long? hostVersion = null)
	{
		lock (_stateSyncRoot)
		{
			string previousContent = AdvanceVersion(content, hostVersion);

			_isServerContentUnknown = false;

			return previousContent;
		}
	}

	// Called under _stateSyncRoot. A caller that states no host version for the text it already tracked keeps the host version of that text.
	private string AdvanceVersion(string content, long? hostVersion)
	{
		string previousContent = _content;

		if (
			hostVersion is null
			&& string.Equals(previousContent, content, StringComparison.Ordinal)
			&& _hostVersions.TryGetValue(_version, out long kept)
		)
		{
			hostVersion = kept;
		}

		_content = content;
		_version++;

		RecordHostVersion(hostVersion);

		return previousContent;
	}

	/// <summary>Records the host's version of the text the tracked version holds now.</summary>
	/// <param name="hostVersion">The host's version of the tracked content.</param>
	/// <remarks>
	/// The host states a version for the text it already synchronized when its own numbering moved without the text, so the tracked version
	/// is not advanced.
	/// </remarks>
	internal void SetHostVersion(long hostVersion)
	{
		lock (_stateSyncRoot)
			RecordHostVersion(hostVersion);
	}

	/// <summary>Returns the host's version of the text that a tracked version held.</summary>
	/// <returns>
	/// The host's version; <see langword="null"/> when the host never stated a version for the document,
	/// so there is nothing to map to; otherwise, <see cref="UnmappedHostVersion"/> when the host stated none for that text or the version is older
	/// than the record remembers.
	/// </returns>
	/// <remarks>
	/// A document the host numbers answers every version it cannot map with <see cref="UnmappedHostVersion"/>, because an edit that addresses a text
	/// the host has not numbered, or one the record forgot, would otherwise plan unchecked against the text the document holds now.
	/// </remarks>
	internal long? GetHostVersion(int version)
	{
		lock (_stateSyncRoot)
		{
			if (_hostVersions.TryGetValue(version, out long hostVersion))
				return hostVersion;

			return _hostStatedVersion ? UnmappedHostVersion : null;
		}
	}

	// Called under _stateSyncRoot after the version advanced or when the host restates the current one.
	private void RecordHostVersion(long? hostVersion)
	{
		if (hostVersion is not { } value)
			return;

		_hostStatedVersion = true;

		if (_hostVersions.TryAdd(_version, value))
			_hostVersionOrder.Enqueue(_version);
		else
			_hostVersions[_version] = value;

		if (_hostVersions.Count <= HostVersionHistoryLength)
			return;

		while (_hostVersionOrder.Peek() <= _version - HostVersionHistoryLength)
			_hostVersions.Remove(_hostVersionOrder.Dequeue());
	}

	/// <summary>Replaces the tracked path, URI and host URI after a rename.</summary>
	/// <param name="filePath">The normalized replacement file path.</param>
	/// <param name="uri">The replacement file URI.</param>
	/// <param name="documentUri">
	/// The URI the host renamed the document to, or <see langword="null"/> when the document is named by <paramref name="filePath"/>.
	/// </param>
	/// <remarks>
	/// The server copy under the new identity is opened with the tracked text, so the rename ends an unknown server content.
	/// </remarks>
	internal void RenameDocument(string filePath, string uri, DocumentUri? documentUri = null)
	{
		lock (_stateSyncRoot)
		{
			_filePath = filePath;
			_uri = uri;
			_documentUri = documentUri ?? DocumentUri.FromLocalPath(filePath);
			_isServerContentUnknown = false;
		}
	}

	/// <summary>Marks the locally mirrored server state as closed without contacting the server.</summary>
	internal void MarkDocumentClosed()
	{
		lock (_stateSyncRoot)
		{
			_isOpen = false;
			_isServerContentUnknown = false;
		}
	}

	/// <summary>Marks the text the server holds as unknown while the document stays open on the server.</summary>
	/// <remarks>
	/// A document the server does not hold open keeps its closed state, because the next synchronization opens it with the tracked text.
	/// </remarks>
	internal void MarkServerContentUnknown()
	{
		lock (_stateSyncRoot)
		{
			if (_isOpen)
				_isServerContentUnknown = true;
		}
	}
}
