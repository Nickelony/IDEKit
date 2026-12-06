using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>Reads what an agent or a tool may know of the open documents and announces when it changed.</summary>
/// <remarks>
/// <para>
/// The host hands the service the documents it has open with <see cref="SetDocuments"/> whenever a tab opens,
/// closes or takes the focus. The service captures a snapshot on request and raises <see cref="Changed"/>
/// once after a burst of changes settles, so a consumer that follows the caret does not read the editor
/// for each keystroke.
/// </para>
/// <para>
/// The service belongs to the thread of its dispatcher, except that a diagnostics source may raise its change
/// from any thread. The options decide what a snapshot exposes.
/// </para>
/// </remarks>
public sealed class EditorContextService : IDisposable
{
	private readonly IUiDispatcher _dispatcher;
	private readonly EditorContextOptions _options;
	private readonly IContextDiagnosticsSource? _diagnostics;
	private readonly DispatcherDebouncer _debouncer;

	private IReadOnlyList<IEditorContextDocument> _documents = [];
	private bool _isDisposed;

	/// <param name="dispatcher">The dispatcher of the thread that owns the open documents.</param>
	/// <param name="diagnostics">
	/// The source of the diagnostics of the open documents, or <see langword="null"/> when the host has none.
	/// </param>
	/// <param name="options">
	/// The options, or <see langword="null"/> to use <see cref="EditorContextOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="dispatcher"/> is <see langword="null"/>.</exception>
	public EditorContextService(IUiDispatcher dispatcher, IContextDiagnosticsSource? diagnostics = null, EditorContextOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);

		_dispatcher = dispatcher;
		_diagnostics = diagnostics;
		_options = options ?? EditorContextOptions.Default;
		_debouncer = new DispatcherDebouncer(_options.DebounceDelay, dispatcher);

		if (_diagnostics is not null)
			_diagnostics.Changed += HandleDiagnosticsChanged;
	}

	/// <summary>
	/// Raised on the dispatcher thread once after the active document, the selection, the visible lines,
	/// the diagnostics or the open documents stopped changing.
	/// </summary>
	public event EventHandler? Changed;

	/// <summary>Replaces the open documents the service reads and watches.</summary>
	/// <param name="documents">The open documents in the order a snapshot lists them.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documents"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the dispatcher thread.</exception>
	/// <remarks>
	/// The service stops watching the documents it replaced and schedules a change notice. It never disposes a
	/// document: the caller owns each document it hands over, such as an <see cref="EditorContextDocument"/> it created,
	/// and disposes it. After <see cref="Dispose"/> the call does nothing.
	/// </remarks>
	public void SetDocuments(IReadOnlyList<IEditorContextDocument> documents)
	{
		ArgumentNullException.ThrowIfNull(documents);

		_dispatcher.VerifyAccess();

		if (_isDisposed)
			return;

		foreach (IEditorContextDocument document in _documents)
			document.Changed -= HandleDocumentChanged;

		_documents = [.. documents];

		foreach (IEditorContextDocument document in _documents)
			document.Changed += HandleDocumentChanged;

		RaiseChanged();
	}

	/// <summary>
	/// Schedules a change notice, for a host whose active document or exposure changed without a document raising
	/// its own change.
	/// </summary>
	/// <exception cref="InvalidOperationException">The caller is not on the dispatcher thread.</exception>
	public void RaiseChanged()
	{
		_dispatcher.VerifyAccess();

		if (!_isDisposed)
			_debouncer.Arm(InvokeChanged);
	}

	/// <summary>Reads the context of the editor now.</summary>
	/// <returns>The snapshot, shaped by the options.</returns>
	/// <exception cref="InvalidOperationException">The caller is not on the dispatcher thread.</exception>
	/// <remarks>
	/// <para>
	/// A document the options leave out appears nowhere, and the first exposed document that reports itself active
	/// is the active one. The snapshot of a service with no documents has no active document and no open documents.
	/// A service that was disposed returns that empty snapshot.
	/// </para>
	/// <para>
	/// The call copies the text of the active document and, when the options collect diagnostics and the service has a
	/// diagnostics source, the text of every exposed open document, and builds a line map for each. It is meant for one
	/// request, not for each firing of <see cref="Changed"/>: a consumer that only needs the active document sets
	/// <see cref="EditorContextOptions.IncludeDiagnostics"/> to <see langword="false"/>, or creates the service with no
	/// diagnostics source, which is the cheap mode.
	/// </para>
	/// </remarks>
	public EditorContextSnapshot Capture()
	{
		_dispatcher.VerifyAccess();

		var exposed = _documents.Where(document => _options.IsDocumentExposed?.Invoke(document.DocumentUri) ?? true).ToList();

		ActiveEditorContext? active = null;
		List<OpenDocumentContext> open = [];

		bool wantsDiagnostics = _options.IncludeOpenDocuments && _options.IncludeDiagnostics && _diagnostics is not null;

		foreach (IEditorContextDocument document in exposed)
		{
			bool isActive = active is null && document.IsActive;

			// Only a document that is active or that lists diagnostics needs its text read.
			EditorViewSnapshot? view = isActive || wantsDiagnostics ? document.CaptureView() : null;
			TextLineMap? lines = view is null ? null : TextLineMap.Build(view.Text);

			if (isActive && view is not null && lines is not null)
				active = CaptureActive(document, view, lines);

			if (_options.IncludeOpenDocuments)
				open.Add(CaptureOpen(document, isActive, wantsDiagnostics ? lines : null));
		}

		return new EditorContextSnapshot(active, open);
	}

	/// <summary>Stops watching the documents and the diagnostics, and drops a pending change notice.</summary>
	/// <remarks>
	/// The service does not dispose the documents it was given; their owner does. Later calls do nothing:
	/// <see cref="SetDocuments"/> and <see cref="RaiseChanged"/> return without effect, and <see cref="Capture"/> returns
	/// an empty snapshot, because a tab event of the host can reach the service while the host shuts down.
	/// </remarks>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		foreach (IEditorContextDocument document in _documents)
			document.Changed -= HandleDocumentChanged;

		_documents = [];

		if (_diagnostics is not null)
			_diagnostics.Changed -= HandleDiagnosticsChanged;

		_debouncer.Dispose();
	}

	private ActiveEditorContext CaptureActive(IEditorContextDocument document, EditorViewSnapshot view, TextLineMap lines)
	{
		int length = lines.TextLength;
		int caret = Math.Clamp(view.CaretOffset, 0, length);
		int selectionLength = Math.Clamp(view.Selection.Length, 0, length);
		int selectionStart = selectionLength == 0 ? caret : Math.Clamp(view.Selection.Offset, 0, length - selectionLength);

		string selected = string.Empty;
		bool truncated = false;

		if (_options.IncludeSelectedText && selectionLength > 0)
		{
			int take = Math.Min(selectionLength, _options.MaxSelectedTextCharacters);

			// A cut never splits a surrogate pair, so the text stays valid.
			if (take > 0 && take < selectionLength && char.IsHighSurrogate(view.Text[selectionStart + take - 1]))
				take--;

			selected = view.Text.Substring(selectionStart, take);
			truncated = take < selectionLength;
		}

		return new ActiveEditorContext(
			DocumentUri: document.DocumentUri,
			LanguageId: document.LanguageId,
			IsDirty: document.IsDirty,
			LineCount: lines.LineCount,
			CaretOffset: caret,
			Caret: lines.GetPosition(caret),
			Selection: new TextRange(selectionStart, selectionLength),
			SelectionPositionRange: lines.GetPositionRange(new TextRange(selectionStart, selectionLength)),
			SelectedText: selected,
			SelectedTextTruncated: truncated,
			FirstVisibleLineIndex: view.FirstVisibleLineIndex,
			LastVisibleLineIndex: view.LastVisibleLineIndex
		);
	}

	private OpenDocumentContext CaptureOpen(IEditorContextDocument document, bool isActive, TextLineMap? lines)
	{
		IReadOnlyList<ContextDiagnostic> diagnostics = [];
		int? count = null;

		if (lines is not null && _diagnostics is not null)
		{
			IReadOnlyList<ContextDiagnostic> all = _diagnostics.GetDiagnostics(document.DocumentUri, lines);

			count = all.Count;
			diagnostics = all.Count <= _options.MaxDiagnosticsPerDocument ? all : [.. all.Take(_options.MaxDiagnosticsPerDocument)];
		}

		return new OpenDocumentContext(
			DocumentUri: document.DocumentUri,
			LanguageId: document.LanguageId,
			isActive,
			IsDirty: document.IsDirty,
			diagnostics,
			DiagnosticCount: count
		);
	}

	private void InvokeChanged() => Changed?.Invoke(this, EventArgs.Empty);

	private void HandleDocumentChanged(object? sender, EventArgs e) => RaiseChanged();

	// A source may raise its change on any thread, and the debouncer belongs to the dispatcher thread.
	private void HandleDiagnosticsChanged(object? sender, EventArgs e)
	{
		if (_dispatcher.CheckAccess())
			RaiseChanged();
		else
			_dispatcher.Post(RaiseChanged);
	}
}
