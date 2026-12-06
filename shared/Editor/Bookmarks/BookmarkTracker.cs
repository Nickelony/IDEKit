using System.Collections.ObjectModel;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.CodeKit.Editor.Notifications;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Text;

namespace Nickelony.CodeKit.Editor.Avalonia.Bookmarks;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Text;

namespace Nickelony.CodeKit.Editor.Wpf.Bookmarks;

#endif // AVALONIA

/// <summary>
/// Tracks the bookmarked lines of the editor's <see cref="TextDocument"/> with anchors that follow its edits.
/// </summary>
/// <remarks>
/// Bookmarks live in memory,
/// and the tracker runs on the document's owner thread; persistence is optional through <see cref="IBookmarkStore"/>,
/// with <see cref="BookmarkWorkspaceStore"/> and <see cref="BookmarkSidecarStore"/> ready-made.
/// The anchors bind to the document the provider returns. A different document reports no bookmarks, and a host
/// must restore bookmarks for a new document. A tracker built over a <see cref="TextArea"/> releases its anchors,
/// and with them the old document, when the text area shows another document. A tracker built over a provider
/// cannot see the swap, so it keeps its anchors until the next mutation, whose <see cref="Changed"/> notification
/// reports the discard. A bookmark follows its line's content, so a line break inserted at the start of the line moves
/// the bookmark down with that content.
/// </remarks>
public sealed class BookmarkTracker : IBookmarkSource, IBookmarkToggler, IChangeNotificationSource, IDisposable
{
	private readonly Func<TextDocument?> _getDocument;
	private readonly TextArea? _textArea;
	private readonly List<TextAnchor> _bookmarkAnchors = [];

	// Reused by every prune, which runs on each toggle, so the pass allocates no set.
	private readonly HashSet<int> _prunedLineNumbers = [];

	private TextDocument? _bookmarkDocument;

	// The latest asynchronous save, which the next one waits for, so the saves reach the store in the order of the calls,
	// and which a restore waits for too, so a load never reads what an earlier save has not written yet.
	private Task _latestSave = Task.CompletedTask;

	// Counts the toggles, clears and restores, so a restore that a load outlived can tell that the user changed the bookmarks meanwhile.
	private int _mutationCount;

	private readonly DocumentVersionCache<IReadOnlyList<int>> _bookmarkedLinesCache = new();

	// Returned on the unbound and absent-document paths, which a margin's render pass hits on every frame
	// while no document is bound; a shared instance avoids a per-render allocation.
	private static readonly IReadOnlyList<int> s_emptyLineNumbers = [];

	/// <summary>
	/// Raised after <see cref="ToggleBookmark"/>, <see cref="ClearBookmarks"/> (even when no bookmarks exist),
	/// or <see cref="RestoreBookmarks"/>.
	/// </summary>
	/// <remarks>
	/// Edits do not raise this event. An edit that merges bookmarked
	/// lines can change the resolved bookmark set without a notification. A subscriber that needs the resolved set
	/// after edits must re-read <see cref="GetMarkedLineNumbers"/>; a <see cref="BookmarkMargin"/> needs no such read,
	/// because it repaints through the editor's visual-line changes. While <see cref="RestoreBookmarks"/> raises the event,
	/// <see cref="IsRestoring"/> is <see langword="true"/>, so a handler that saves the bookmarks skips the echo of a restore,
	/// which would write the set that the document truncated back to the store.
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>
	/// Whether <see cref="RestoreBookmarks"/> is raising <see cref="Changed"/> now, which a host that saves on every change
	/// reads to skip the restore.
	/// </summary>
	/// <remarks>
	/// It is <see langword="true"/> only during that notification, and so also while <see cref="RestoreFrom"/> and
	/// <see cref="RestoreFromAsync"/> restore. A toggle and a clear leave it <see langword="false"/>.
	/// </remarks>
	public bool IsRestoring { get; private set; }

	/// <param name="getDocument">
	/// Provides the editor's <see cref="TextDocument"/> used for bookmark operations,
	/// or <see langword="null"/> when no document is current; reads report the absence of bookmarks in that state
	/// instead of throwing. It runs on the thread of the editor, inside a render pass when a margin reads the marked
	/// lines and from the members of the tracker, so it answers from data it holds and does not wait.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="getDocument"/> is <see langword="null"/>.
	/// </exception>
	public BookmarkTracker(Func<TextDocument?> getDocument)
	{
		ArgumentNullException.ThrowIfNull(getDocument);
		_getDocument = getDocument;
	}

	/// <param name="textArea">The text area whose document the bookmarks mark.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textArea"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The tracker releases its anchors, and the old document with them, when the text area shows another document,
	/// without a <see cref="Changed"/>.
	/// </remarks>
	public BookmarkTracker(TextArea textArea)
	{
		ArgumentNullException.ThrowIfNull(textArea);

		_textArea = textArea;
		_getDocument = () => textArea.Document;

		textArea.DocumentChanged += HandleDocumentChanged;
	}

	/// <summary>
	/// Stops listening to the text area and releases the anchors, which keep their document reachable.
	/// </summary>
	/// <remarks>
	/// Disposal is optional, because the editor typically owns the tracker; it releases an abandoned tracker
	/// from the text area's event.
	/// </remarks>
	public void Dispose()
	{
		if (_textArea is not null)
			_textArea.DocumentChanged -= HandleDocumentChanged;

		ReleaseAnchors();
	}

	/// <summary>
	/// Whether the bookmarks are bound to the document the provider currently returns, which is the state
	/// in which they can be persisted.
	/// </summary>
	/// <remarks>
	/// While it is <see langword="false"/>, a save would persist an empty set and delete
	/// the stored bookmarks, so <see cref="SaveTo(IBookmarkStore, DocumentUri)"/> fails instead. A host can query
	/// it to guard a save that runs from a <see cref="Changed"/> handler. Reading does not bind the tracker and reports
	/// <see langword="false"/> when the provider returns <see langword="null"/>.
	/// </remarks>
	public bool IsBoundToCurrentDocument
	{
		get
		{
			TextDocument? document = _getDocument();
			return document is not null && ReferenceEquals(_bookmarkDocument, document);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Reading does not modify the bookmarks or their anchors, and the returned read-only collection
	/// is cached while the document version and the bookmark set are unchanged. The numbers are one-based, ascending,
	/// and refer to the current document; reads never throw, so a provider that returns <see langword="null"/> yields
	/// an empty list and a margin's render pass cannot fail.
	/// </remarks>
	public IReadOnlyList<int> GetMarkedLineNumbers()
	{
		TextDocument? document = _getDocument();

		if (document is null)
			return s_emptyLineNumbers;

		return BookmarksApplyTo(document) ? GetMarkedLineNumbersCached(document) : s_emptyLineNumbers;
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">The document callback returns <see langword="null"/>.</exception>
	/// <remarks>
	/// A toggle adds a bookmark to an unmarked line and clears the bookmark on a marked line. Anchors that resolve
	/// to the same line, which can happen after edits merge bookmarked lines, are removed by the next toggle
	/// so the visible bookmarks and the anchors stay in sync.
	/// </remarks>
	public void ToggleBookmark(int offset)
	{
		TextDocument document = ReconcileDocument();

		PruneInvalidAnchors(document);

		DocumentLine currentLine = document.GetLineByOffset(document.ClampOffset(offset));
		TextAnchor? bookmarkAnchor = FindBookmarkAnchor(document, currentLine);

		if (bookmarkAnchor is null)
			AddBookmark(document, currentLine);
		else
			_bookmarkAnchors.Remove(bookmarkAnchor);

		_mutationCount++;

		RaiseChanged();
	}

	/// <summary>
	/// Returns the first bookmarked line after the line containing the offset, wrapping to the first bookmark
	/// in the document when necessary.
	/// </summary>
	/// <param name="offset">
	/// The zero-based document offset whose containing line is the starting point. Values outside the document
	/// are clamped.
	/// </param>
	/// <returns>
	/// The next bookmarked line, or <see langword="null"/> when none exist or the document callback
	/// returns <see langword="null"/>.
	/// </returns>
	public DocumentLine? GetNextBookmarkLine(int offset) => GetAdjacentBookmarkLine(offset, searchForward: true);

	/// <summary>
	/// Returns the last bookmarked line before the line containing the offset, wrapping to the last bookmark
	/// in the document when necessary.
	/// </summary>
	/// <param name="offset">
	/// The zero-based document offset whose containing line is the starting point. Values outside the document
	/// are clamped.
	/// </param>
	/// <returns>
	/// The previous bookmarked line, or <see langword="null"/> when none exist or the document callback
	/// returns <see langword="null"/>.
	/// </returns>
	public DocumentLine? GetPreviousBookmarkLine(int offset) => GetAdjacentBookmarkLine(offset, searchForward: false);

	/// <summary>Removes all bookmarks of the document the provider currently returns.</summary>
	/// <exception cref="InvalidOperationException">The document callback returns <see langword="null"/>.</exception>
	/// <remarks>
	/// The tracker is bound to that document first, so the clear covers the current document and a subsequent
	/// save persists an empty set for it, which deletes the persisted bookmarks. Raises <see cref="Changed"/>,
	/// even when no bookmarks exist.
	/// </remarks>
	public void ClearBookmarks()
	{
		// Resolve the current document first: a clear belongs to the document being edited, so a later
		// save persists the clear for that document instead of failing as unbound.
		_ = ReconcileDocument();

		_bookmarkAnchors.Clear();
		_mutationCount++;

		RaiseChanged();
	}

	/// <summary>Replaces the current bookmarks with bookmarks for the supplied one-based line numbers.</summary>
	/// <param name="lineNumbers">The one-based line numbers to bookmark.</param>
	/// <exception cref="ArgumentNullException"><paramref name="lineNumbers"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The document callback returns <see langword="null"/>.</exception>
	/// <remarks>
	/// Line numbers outside the document and duplicate entries are ignored. The document is resolved
	/// before the bookmarks are replaced, so a provider failure leaves the existing bookmarks intact.
	/// Line numbers are matched against the current document, so a restore re-creates bookmarks by number
	/// rather than by original content.
	/// </remarks>
	public void RestoreBookmarks(IEnumerable<int> lineNumbers)
	{
		ArgumentNullException.ThrowIfNull(lineNumbers);

		// Resolve the document first: a provider failure must not discard the current bookmarks.
		TextDocument document = ReconcileDocument();

		_bookmarkAnchors.Clear();
		_mutationCount++;

		// Each anchor created here sits at the start of its own line and the document does not change meanwhile,
		// so the line numbers already restored are exactly the lines the anchors resolve to.
		var restoredLineNumbers = new HashSet<int>();

		foreach (int lineNumber in lineNumbers)
		{
			if (lineNumber >= 1 && lineNumber <= document.LineCount && restoredLineNumbers.Add(lineNumber))
				AddBookmark(document, document.GetLineByNumber(lineNumber));
		}

		IsRestoring = true;

		try
		{
			RaiseChanged();
		}
		finally
		{
			IsRestoring = false;
		}
	}

	/// <summary>
	/// Finds the next or previous bookmarked line relative to the line containing the offset,
	/// wrapping around at the ends of the document.
	/// </summary>
	/// <param name="offset">The document offset whose line is the search origin.</param>
	/// <param name="searchForward">Whether to search toward the end of the document.</param>
	/// <returns>
	/// The adjacent bookmarked line, or <see langword="null"/> when no bookmarks are bound to the current document.
	/// </returns>
	private DocumentLine? GetAdjacentBookmarkLine(int offset, bool searchForward)
	{
		TextDocument? document = _getDocument();

		if (document is null || !BookmarksApplyTo(document))
			return null;

		IReadOnlyList<int> bookmarkedLineNumbers = GetMarkedLineNumbersCached(document);

		if (bookmarkedLineNumbers.Count == 0)
			return null;

		int currentLineNumber = document.GetLineByOffset(document.ClampOffset(offset)).LineNumber;

		return AdjacentBookmarkLineResolver.Resolve(bookmarkedLineNumbers, currentLineNumber, searchForward) is int lineNumber
			? document.GetLineByNumber(lineNumber)
			: null;
	}

	/// <summary>Returns the document currently returned by the provider.</summary>
	/// <returns>The current document.</returns>
	/// <exception cref="InvalidOperationException">The document callback returns <see langword="null"/>.</exception>
	private TextDocument GetCurrentDocument() => _getDocument() ?? throw new InvalidOperationException("The document callback returned null.");

	/// <summary>Saves the tracker's current one-based bookmark line numbers through the supplied store.</summary>
	/// <param name="store">The store that saves the bookmarks.</param>
	/// <param name="documentUri">The URI of the document the bookmarks belong to.</param>
	/// <returns><see langword="true"/> when the store reports success; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="store"/> or <paramref name="documentUri"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The tracker's document callback returns <see langword="null"/>,
	/// or <see cref="IsBoundToCurrentDocument"/> is <see langword="false"/>, for example after a document swap
	/// before bookmarks are restored for the new document. Saving would delete the persisted bookmarks, so the save
	/// fails instead.
	/// </exception>
	/// <remarks>
	/// A host that saves from the tracker's <see cref="Changed"/> event can query
	/// <see cref="IsBoundToCurrentDocument"/> to skip or defer the save in the unbound window.
	/// </remarks>
	public bool SaveTo(IBookmarkStore store, DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(documentUri);

		// The persistence target is resolved fail-fast: an unbound or mismatched tracker would
		// otherwise persist an empty set, which deletes the stored bookmarks instead of saving them.
		ThrowIfNotBoundToCurrentDocument();

		IReadOnlyList<int> bookmarkLineNumbers = GetMarkedLineNumbers();

		return store.TrySave(documentUri, bookmarkLineNumbers);
	}

	/// <summary>
	/// Saves the tracker's current bookmark line numbers through the store without blocking the calling thread
	/// on the I/O.
	/// </summary>
	/// <param name="store">The store that saves the bookmarks.</param>
	/// <param name="documentUri">The URI of the document the bookmarks belong to.</param>
	/// <param name="cancellationToken">A token that can cancel the save before it starts.</param>
	/// <returns>
	/// A task whose result is <see langword="true"/>
	/// when the store reports success; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="store"/> or <paramref name="documentUri"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The tracker is not bound to the current document,
	/// as <see cref="SaveTo(IBookmarkStore, DocumentUri)"/> describes; the call throws before it returns a task.
	/// </exception>
	/// <remarks>
	/// The line numbers are read when the method is called, on the thread that owns the document, and the store
	/// receives that snapshot. Saves reach the store one after the other, in the order of the calls, so a later save
	/// never lands before an earlier one. A save that was canceled or failed does not stop the saves behind it.
	/// </remarks>
	public Task<bool> SaveToAsync(IBookmarkStore store, DocumentUri documentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(documentUri);

		ThrowIfNotBoundToCurrentDocument();

		IReadOnlyList<int> bookmarkLineNumbers = [.. GetMarkedLineNumbers()];
		Task<bool> save = SaveAfterAsync(previous: _latestSave, store, documentUri, bookmarkLineNumbers, cancellationToken);

		_latestSave = save;

		return save;
	}

	/// <summary>
	/// Restores the stored bookmark line numbers into the tracker without blocking the calling thread on the I/O.
	/// </summary>
	/// <param name="store">The store that restores the bookmarks.</param>
	/// <param name="documentUri">The URI of the document the bookmarks belong to.</param>
	/// <param name="cancellationToken">A token that can cancel the load before it starts.</param>
	/// <returns>
	/// A task whose result is <see langword="true"/> when the load produced a result and the bookmarks were replaced;
	/// <see langword="false"/> when it failed, when the editor shows another document by the time it ends, or when
	/// <see cref="ToggleBookmark"/>, <see cref="ClearBookmarks"/> or <see cref="RestoreBookmarks"/> ran while the load was
	/// pending, in which case nothing changed.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="store"/> or <paramref name="documentUri"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The document callback returns <see langword="null"/> and the load produced a result to restore; the task faults.
	/// </exception>
	/// <remarks>
	/// The bookmarks are applied on the thread that called the method, so a caller on the document's
	/// owner thread awaits it there. The numbers describe the document the call started with, so the tracker drops
	/// them when the provider returns another document when the load ends, and they describe the bookmarks of that
	/// moment, so the tracker drops them too when the user toggled or cleared a bookmark meanwhile, rather than replace
	/// that change. A save that <see cref="SaveToAsync"/> started earlier finishes before the load starts, as the saves
	/// finish in the order of the calls, so the load reads what that save wrote. A canceled token ends the call with an
	/// <see cref="OperationCanceledException"/>.
	/// </remarks>
	public async Task<bool> RestoreFromAsync(IBookmarkStore store, DocumentUri documentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(documentUri);

		TextDocument? document = _getDocument();
		int mutationCount = _mutationCount;

		try
		{
			await _latestSave.ConfigureAwait(true);
		}
		catch (Exception)
		{
			// The earlier save reports its own failure to the caller that made it, and it must not stop this restore, as it does not stop the next save.
		}

		BookmarkLoadResult loaded = await store.LoadAsync(documentUri, cancellationToken).ConfigureAwait(true);

		// The numbers answer for the document and the bookmarks of the moment the call started, so a swap or a change of the user voids them.
		if (!loaded.Succeeded || !ReferenceEquals(_getDocument(), document) || mutationCount != _mutationCount)
			return false;

		RestoreBookmarks(loaded.LineNumbers);

		return true;
	}

	private static async Task<bool> SaveAfterAsync(
		Task previous,
		IBookmarkStore store,
		DocumentUri documentUri,
		IReadOnlyList<int> bookmarkLineNumbers,
		CancellationToken cancellationToken
	)
	{
		try
		{
			await previous.ConfigureAwait(true);
		}
		catch (Exception)
		{
			// The earlier save reports its own failure to the caller that made it, and it must not stop this one.
		}

		return await store.TrySaveAsync(documentUri, bookmarkLineNumbers, cancellationToken).ConfigureAwait(true);
	}

	/// <summary>Restores the stored one-based bookmark line numbers into the tracker.</summary>
	/// <param name="store">The store that restores the bookmarks.</param>
	/// <param name="documentUri">The URI of the document the bookmarks belong to.</param>
	/// <returns>
	/// <see langword="true"/> when the load produced a result and the bookmarks were replaced;
	/// <see langword="false"/> when it failed and nothing changed.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="store"/> or <paramref name="documentUri"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The tracker's document callback returns <see langword="null"/> and the load produced a result to restore.
	/// </exception>
	/// <remarks>
	/// Existing bookmarks are replaced, line numbers outside the document are ignored, and the tracker's
	/// <see cref="Changed"/> event is raised. A load that reports failure (see <see cref="IBookmarkStore.TryLoad"/>)
	/// leaves the tracker unchanged, so a tracker that has not bound yet stays unbound and a later
	/// <see cref="SaveTo(IBookmarkStore, DocumentUri)"/> fails instead of deleting the stored bookmarks.
	/// </remarks>
	public bool RestoreFrom(IBookmarkStore store, DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(documentUri);

		if (!store.TryLoad(documentUri, out IReadOnlyList<int> bookmarkLineNumbers))
			return false;

		RestoreBookmarks(bookmarkLineNumbers);
		return true;
	}

	/// <summary>
	/// Refuses to persist when the tracker's bookmarks are not bound to the document the provider currently returns.
	/// </summary>
	/// <exception cref="InvalidOperationException">
	/// The document callback returns <see langword="null"/>, or the bookmarks are not bound to the current document.
	/// Restore bookmarks for the current document before saving.
	/// </exception>
	private void ThrowIfNotBoundToCurrentDocument()
	{
		TextDocument document = GetCurrentDocument();

		if (_bookmarkDocument is null || !ReferenceEquals(_bookmarkDocument, document))
		{
			throw new InvalidOperationException(
				"Bookmarks are not bound to the current document. Restore bookmarks for the current document before saving."
			);
		}
	}

	/// <summary>Reports whether the tracker's bookmarks belong to the supplied document.</summary>
	/// <param name="document">The document to test.</param>
	/// <returns>
	/// <see langword="true"/> when the bookmarks are bound to the document or no document
	/// has been bound yet; otherwise, <see langword="false"/>.
	/// </returns>
	private bool BookmarksApplyTo(TextDocument document) => _bookmarkDocument is null || ReferenceEquals(_bookmarkDocument, document);

	/// <summary>
	/// Rebinds the tracker to the document currently returned by the provider, discarding the anchors
	/// when that document differs from the one that holds them.
	/// </summary>
	/// <remarks>
	/// A tracker built over a provider reaches this only at a mutation, so until then its stale anchors keep
	/// the previous document alive.
	/// </remarks>
	private TextDocument ReconcileDocument()
	{
		TextDocument document = GetCurrentDocument();

		if (ReferenceEquals(_bookmarkDocument, document))
			return document;

		// The provider now returns a different document than the one holding the anchors.
		// Discard the anchors instead of reinterpreting their offsets in the new document.
		if (_bookmarkDocument is not null)
			_bookmarkAnchors.Clear();

		_bookmarkDocument = document;
		return document;
	}

	/// <summary>Releases the anchors when the text area shows a document other than the one that holds them.</summary>
	private void HandleDocumentChanged(object? sender, EventArgs e)
	{
		if (_bookmarkDocument is not null && !ReferenceEquals(_bookmarkDocument, _getDocument()))
			ReleaseAnchors();
	}

	/// <summary>
	/// Drops the anchors and the document reference, so the document they belong to can be collected.
	/// </summary>
	private void ReleaseAnchors()
	{
		_bookmarkAnchors.Clear();
		_bookmarkDocument = null;
		_bookmarkedLinesCache.Invalidate();
	}

	private void RaiseChanged()
	{
		// Bookmark mutations always invalidate the cached result.
		_bookmarkedLinesCache.Invalidate();
		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Returns the cached line numbers for the supplied document, collecting them when the document version
	/// or the bookmark set changed.
	/// </summary>
	/// <param name="document">The document to read.</param>
	/// <returns>The cached or freshly collected line numbers.</returns>
	private IReadOnlyList<int> GetMarkedLineNumbersCached(TextDocument document) =>
		_bookmarkedLinesCache.GetOrCreate(document, CollectBookmarkedLineNumbers);

	/// <summary>
	/// Resolves every anchor to its current line and collects the de-duplicated, ascending line numbers.
	/// </summary>
	/// <param name="document">The document the anchors resolve against.</param>
	/// <returns>The read-only ascending line numbers.</returns>
	private ReadOnlyCollection<int> CollectBookmarkedLineNumbers(TextDocument document)
	{
		var lineNumbers = new List<int>();
		var seenLineNumbers = new HashSet<int>();

		foreach (TextAnchor anchor in _bookmarkAnchors)
		{
			int lineNumber = GetBookmarkedLine(document, anchor).LineNumber;

			if (!seenLineNumbers.Add(lineNumber))
				continue;

			lineNumbers.Add(lineNumber);
		}

		lineNumbers.Sort();
		return lineNumbers.AsReadOnly();
	}

	/// <summary>
	/// Removes anchors that collapsed onto a line that another anchor already resolves to, so the anchor list matches
	/// the de-duplicated bookmarked lines.
	/// </summary>
	private void PruneInvalidAnchors(TextDocument document)
	{
		// The first anchor of each line stays. The set is reused and the anchors are compacted in place, so a toggle
		// allocates neither a set nor a delegate.
		_prunedLineNumbers.Clear();

		int keptCount = 0;

		for (int index = 0; index < _bookmarkAnchors.Count; index++)
		{
			TextAnchor anchor = _bookmarkAnchors[index];

			if (_prunedLineNumbers.Add(GetBookmarkedLine(document, anchor).LineNumber))
				_bookmarkAnchors[keptCount++] = anchor;
		}

		_bookmarkAnchors.RemoveRange(keptCount, _bookmarkAnchors.Count - keptCount);
	}

	/// <summary>
	/// Creates a bookmark anchor for the supplied line and binds the tracker to that line's document.
	/// </summary>
	/// <param name="document">The document that holds the new anchor.</param>
	/// <param name="line">The line to mark.</param>
	private void AddBookmark(TextDocument document, DocumentLine line)
	{
		// The anchor marks the start of the line and follows its content: the default movement moves
		// the anchor behind text inserted at the line start (for example a line break), so the bookmark
		// stays on the content, not the inserted text.
		//
		// SurviveDeletion is set because a bookmark marks a line position that outlives the deletion of its
		// text.
		TextAnchor anchor = document.CreateAnchor(line.Offset);

		anchor.MovementType = AnchorMovementType.Default;
		anchor.SurviveDeletion = true;

		_bookmarkAnchors.Add(anchor);
		_bookmarkDocument = document;
	}

	/// <summary>Finds the anchor that currently resolves to the supplied line.</summary>
	/// <param name="document">The document the anchors resolve against.</param>
	/// <param name="line">The line to look up.</param>
	/// <returns>The matching anchor, or <see langword="null"/> when the line is not bookmarked.</returns>
	private TextAnchor? FindBookmarkAnchor(TextDocument document, DocumentLine line)
	{
		foreach (TextAnchor anchor in _bookmarkAnchors)
		{
			if (GetBookmarkedLine(document, anchor).LineNumber == line.LineNumber)
				return anchor;
		}

		return null;
	}

	/// <summary>Resolves an anchor to the line it currently marks.</summary>
	/// <remarks>
	/// Anchors are created with <see cref="TextAnchor.SurviveDeletion"/> set, so they are never flagged as deleted;
	/// the offset is clamped because a surviving anchor can sit one position past the end of the document
	/// after a deletion.
	/// </remarks>
	private static DocumentLine GetBookmarkedLine(TextDocument document, TextAnchor anchor)
	{
		int offset = document.ClampOffset(anchor.Offset);
		return document.GetLineByOffset(offset);
	}
}
