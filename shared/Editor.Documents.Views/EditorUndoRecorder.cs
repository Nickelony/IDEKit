using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Editing;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Editing;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>
/// Mirrors the undo stack of one editor into the undo history of its document, and routes the undo and redo gestures
/// of the editor to the history.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>The engine keeps recording typing and restoring the caret and the selection.</description></item>
/// <item>
/// <description>
/// The recorder pushes a marker into the group of every update and records one entry for the update in the history.
/// </description>
/// </item>
/// <item>
/// <description>
/// The recorder plays the engine groups back when the history undoes or redoes the entry, so typing,
/// a replacement from the store, and a command sit in one order.
/// </description>
/// </item>
/// <item>
/// <description>
/// A run of single characters joins into one step within <see cref="EditorUndoRecorderOptions.TypingMergeWindow"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A document with several views is recorded by one recorder, the one that joined its line first.
/// The typing in another view is recorded when the store refreshes the recording view with it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The other recorders only route the gestures, and the next in line takes the recording over when the first recorder
/// is disposed.
/// </description>
/// </item>
/// <item>
/// <description>
/// An entry whose group the engine cannot play degrades to a text entry that puts the text back through the store.
/// That holds when the stack was replaced or cleared, when the recorder was disposed, or when the group of an entry
/// that left the history stands above it.
/// </description>
/// </item>
/// <item>
/// <description>
/// Call every member on the thread that owns the editor, and dispose the recorder when the view closes.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class EditorUndoRecorder : IDisposable
{
	private readonly TextEditor _editor;
	private readonly EditorDocumentView _view;
	private readonly DocumentHistoryTracker _histories;
	private readonly DocumentRecordingLease _recording;
	private readonly EditorUndoRecorderOptions _options;
	private readonly TimeProvider _clock;
	private readonly HashSet<EditorUndoMirrorEntry> _mirrors = [];
	private readonly List<EditorUndoStep> _flipped = [];
	private readonly List<(int Offset, int Removed, int Inserted)> _changes = [];

	private TextDocument? _document;
	private UndoStack? _stack;
	private ITextSourceVersion? _head;
	private ITextSource? _headText;

	private ITextSource? _before;
	private EditorUndoStep? _marker;

	private bool _isContinued;
	private bool _isUpdating;
	private bool _isPlayback;
	private bool _isForeign;

	private int _epoch;
	private long _sequence;
	private EditorUndoMirrorEntry? _topOwner;

	/// <param name="view">
	/// The view of the document, which is attached already; the recorder records the edits of its
	/// <see cref="EditorDocumentView.Editor"/>.
	/// </param>
	/// <param name="histories">Holds the history of the document and the store that the entries fall back on.</param>
	/// <param name="options">
	/// The recorder options, or <see langword="null"/> for <see cref="EditorUndoRecorderOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="view"/> or <paramref name="histories"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The view shows no document.</exception>
	public EditorUndoRecorder(EditorDocumentView view, DocumentHistoryTracker histories, EditorUndoRecorderOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(view);
		ArgumentNullException.ThrowIfNull(histories);

		_editor = view.Editor;
		_view = view;
		_histories = histories;
		_options = options ?? EditorUndoRecorderOptions.Default;
		_clock = _options.TimeProvider ?? TimeProvider.System;

		_recording = histories.JoinRecording(
			view.DocumentUri ?? throw new InvalidOperationException("The view shows no document."),
			view,
			granted: StartRecording,
			resolveAuthor: _options.ResolveAuthor
		);

		History = _recording.History;
		RouteGestures();

		_editor.DocumentChanged += HandleEditorDocumentChanged;

		StartRecording();
	}

	/// <summary>The history of the document of the view.</summary>
	public UndoHistory History { get; }

	/// <summary>
	/// Whether this recorder is the one that records the document, and not one that only routes the gestures
	/// of another view.
	/// </summary>
	public bool IsRecording { get; private set; }

	internal bool IsDisposed { get; private set; }

	/// <summary>
	/// A number that changes whenever the engine groups of the entries recorded so far stop being playable.
	/// </summary>
	internal int Epoch => Volatile.Read(ref _epoch);

	private DocumentUri Uri => (DocumentUri)History.Key;

	/// <summary>
	/// Stops recording, gives the recording to another recorder of the document and degrades its entries
	/// to text entries.
	/// </summary>
	public void Dispose()
	{
		if (IsDisposed)
			return;

		IsDisposed = true;

		_editor.DocumentChanged -= HandleEditorDocumentChanged;

		StopRecording();
		_recording.Release(expectedText: _headText?.Text);
	}

	internal void NoteFlipped(EditorUndoStep marker)
	{
		if (_isPlayback)
			_flipped.Add(marker);
	}

	internal void Forget(EditorUndoMirrorEntry entry)
	{
		if (!_mirrors.Remove(entry))
			return;

		// A group that stays on the engine stack above the group of a live entry hides that entry from the engine, so the entries left degrade.
		// The oldest group of the stack and a whole redo list leave nothing below them.
		if (HasLiveMirrorBelow(entry))
			BumpEpoch();
		else
			UpdateSizeLimit();
	}

	internal bool IsWithinTypingWindow(long earlier, long later) =>
		_options.TypingMergeWindow > TimeSpan.Zero && _clock.GetElapsedTime(earlier, later) <= _options.TypingMergeWindow;

	/// <summary>
	/// Tells whether the editor still holds the state that an entry of this recorder left, so a playback reaches
	/// the right groups.
	/// </summary>
	internal UndoReadiness CheckPlayable()
	{
		if (_document is null || _stack is null || _head is null)
			return UndoReadiness.Obsolete("The editor has no document.");

		return _document.Version.CompareAge(_head) == 0 ? UndoReadiness.Ready : UndoReadiness.Blocked("The text changed while the undo started.");
	}

	/// <summary>
	/// Plays the engine groups of an entry back, so the engine restores the text, the caret and the selection,
	/// and waits for the store.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the engine played the groups, or the entry
	/// has none left; <see langword="false"/> when the engine stack and the history disagree. The call puts the stack
	/// back and degrades the entries, so the caller runs the text entry.
	/// </returns>
	/// <exception cref="UndoRefusedException">The editor changed since the check, or has no document.</exception>
	internal async ValueTask<bool> PlayAsync(EditorUndoMirrorEntry entry, bool undo, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// The check ran before the run took the entry, so the text may have changed in between.
		UndoReadiness readiness = CheckPlayable();

		if (readiness.Kind != UndoReadinessKind.Ready || _document is null || _stack is null)
		{
			throw new UndoRefusedException(
				readiness.Kind == UndoReadinessKind.Ready ? UndoReadiness.Obsolete("The editor has no document.") : readiness
			);
		}

		// An entry that shared its group with another entry finds the group played when the other one ran first.
		if (!entry.NeedsPlayback(undo))
			return true;

		UndoStack stack = _stack;
		int ran = 0;

		_flipped.Clear();
		_isPlayback = true;

		try
		{
			while (entry.NeedsPlayback(undo) && ran < entry.Markers.Count && (undo ? stack.CanUndo : stack.CanRedo))
			{
				if (undo)
					stack.Undo();
				else
					stack.Redo();

				ran++;
			}

			if (ran == 0 || entry.NeedsPlayback(undo) || _flipped.Exists(marker => !entry.Owns(marker)))
			{
				// The engine played a group of another entry or none, so the text may differ from what the history holds. Playing it back restores it.
				for (int index = 0; index < ran; index++)
				{
					if (undo)
						stack.Redo();
					else
						stack.Undo();
				}

				ran = -1;
			}
		}
		finally
		{
			_isPlayback = false;
		}

		_head = _document.Version;
		_headText = _document.CreateSnapshot();
		_topOwner = null;

		if (ran < 0)
		{
			BumpEpoch();
			return false;
		}

		_editor.TextArea.Caret.BringCaretToView();

		// The views publish what the replay changed, so the store and every other view follow before the run completes.
		_ = await _histories.PublishAndReadTextAsync(Uri, CancellationToken.None).ConfigureAwait(false);
		return true;
	}

	// Starts recording when the tracker holds the recording for this recorder: at the start, or when the recorder that held it gave it up.
	private void StartRecording(string? expectedText = null)
	{
		if (IsDisposed || IsRecording || !_recording.IsRecording)
			return;

		IsRecording = true;
		AttachDocument(_editor.Document);

		// The view held typing that it had not published when the recording came to it, and the engine groups of that typing carry no marker,
		// so a text entry records the difference and takes it back through the store.
		if (expectedText is not null && _document is { } document && !string.Equals(expectedText, document.Text, StringComparison.Ordinal))
			RecordText(beforeText: expectedText, afterText: document.Text);
	}

	private void StopRecording()
	{
		if (!IsRecording)
			return;

		IsRecording = false;

		DetachDocument();
		BumpEpoch();
	}

	private void AttachDocument(TextDocument? document)
	{
		_document = document;
		_stack = document?.UndoStack;

		if (document is null || _stack is null)
			return;

		_head = document.Version;
		_headText = document.CreateSnapshot();

		document.UpdateStarted += HandleUpdateStarted;
		document.UpdateFinished += HandleUpdateFinished;
		document.Changed += HandleDocumentChanged;
		document.PropertyChanged += HandleDocumentPropertyChanged;
		_stack.PropertyChanged += HandleStackPropertyChanged;
	}

	private void DetachDocument()
	{
		if (_document is { } document)
		{
			document.UpdateStarted -= HandleUpdateStarted;
			document.UpdateFinished -= HandleUpdateFinished;
			document.Changed -= HandleDocumentChanged;
			document.PropertyChanged -= HandleDocumentPropertyChanged;
		}

		if (_stack is { } stack)
			stack.PropertyChanged -= HandleStackPropertyChanged;

		_document = null;
		_stack = null;
		_isUpdating = false;
		_marker = null;
		_topOwner = null;
	}

	private void HandleUpdateStarted(object? sender, EventArgs e)
	{
		if (_isPlayback || _document is not { } document || _stack is not { } stack)
			return;

		if (!stack.AcceptChanges)
		{
			// Code of the host called the stack itself, so the history cannot follow what the engine does.
			_isForeign = true;
			return;
		}

		_changes.Clear();

		_before = document.CreateSnapshot();
		_isContinued = ReferenceEquals(stack.LastGroupDescriptor, UndoGroupDescriptor.Continuation);
		_marker = new EditorUndoStep(this, ++_sequence);

		stack.PushOptional(_marker);
		_isUpdating = true;
	}

	private void HandleDocumentChanged(object? sender, DocumentChangeEventArgs e)
	{
		if (_isUpdating)
			_changes.Add((e.Offset, e.RemovalLength, e.InsertionLength));
	}

	private void HandleUpdateFinished(object? sender, EventArgs e)
	{
		if (_isPlayback || _document is not { } document)
			return;

		if (_isForeign)
		{
			_isForeign = false;

			_head = document.Version;
			_headText = document.CreateSnapshot();

			BumpEpoch();
			History.RecordBarrier("an undo outside the history");

			return;
		}

		if (!_isUpdating)
			return;

		_isUpdating = false;

		EditorUndoStep? marker = _marker;
		ITextSource? before = _before;

		_marker = null;
		_before = null;

		if (marker is null || before is null)
			return;

		// The group of a continued update is the engine group before it, so its marker belongs to the entry that owns that group.
		EditorUndoMirrorEntry? owner = _isContinued ? FindLiveTopOwner() : null;

		// An update that changed no text leaves a group of optional operations, which the engine discards, unless it continued a group.
		if (_changes.Count == 0)
		{
			owner?.Adopt(marker, after: null);
			return;
		}

		ITextSource after = document.CreateSnapshot();

		_head = document.Version;
		_headText = after;

		// A change that an undo or a redo made, such as the replacement that a text entry puts through the store, belongs to the running entry,
		// and its engine group clears the redo stack, so the engine cannot redo the entries recorded before it.
		// Typing that the check of an entry published from another view is no change of that entry.
		if (_histories.UndoTracker.RunningEntry is not null && !_recording.IsTakingTyping)
		{
			BumpEpoch();
			return;
		}

		if (_isContinued)
		{
			RecordContinuation(owner, marker, before, after);
			return;
		}

		_recording.Record(author =>
		{
			var entry = new EditorUndoMirrorEntry(
				recorder: this,
				histories: _histories,
				History,
				marker,
				before,
				after,
				typing: FindTypingChange(),
				timestamp: _clock.GetTimestamp(),
				dispatcher: _view.Dispatcher,
				author
			);

			_ = _mirrors.Add(entry);
			_topOwner = entry;

			return entry;
		});

		UpdateSizeLimit();
	}

	private void RecordText(string beforeText, string afterText) =>
		_recording.Record(author => _histories.CreateTextEntry(History, description: "Edit", beforeText, afterText, author));

	// A continued update puts its marker into the engine group before it, so one playback plays both and only the entry that owns that group can own the marker.
	private void RecordContinuation(EditorUndoMirrorEntry? owner, EditorUndoStep marker, ITextSource before, ITextSource after)
	{
		// The history extends the step that holds the group, and the continuation adds none.
		if (owner is not null && History.TryAmendNewest(owner, () => owner.Adopt(marker, after)))
			return;

		// The engine cannot play a group in halves, so a save, a later step or a spanning step between the owner and the continuation degrades the owner,
		// and the epoch degrades every earlier entry of this recorder with it. When no owner is left, its group is gone from the history and nothing degrades.
		if (owner is not null)
			BumpEpoch();

		_topOwner = null;

		RecordText(beforeText: before.Text, afterText: after.Text);
	}

	/// <summary>
	/// Finds the entry that owns the newest group of the engine stack, when the history still holds it and the engine
	/// can play it.
	/// </summary>
	private EditorUndoMirrorEntry? FindLiveTopOwner()
	{
		EditorUndoMirrorEntry? owner = _topOwner?.Resolve();
		return owner is not null && _mirrors.Contains(owner) && owner.IsMirror ? owner : null;
	}

	/// <summary>
	/// Tells whether an entry that left the history had its group above the group of an entry that stays.
	/// </summary>
	private bool HasLiveMirrorBelow(EditorUndoMirrorEntry entry)
	{
		if (!entry.TryGetSpan(out long oldest, out long newest))
			return false;

		bool onRedoStack = entry.IsOnRedoStack;

		foreach (EditorUndoMirrorEntry other in _mirrors)
		{
			if (!other.IsMirror || !other.TryGetSpan(out long otherOldest, out long otherNewest) || other.IsOnRedoStack != onRedoStack)
				continue;

			// The undo stack holds the groups from the oldest, the redo stack from the entry that was undone first, which is the newest.
			if (onRedoStack ? otherOldest > newest : otherNewest < oldest)
				return true;
		}

		return false;
	}

	private EditorTypingChange? FindTypingChange()
	{
		if (_changes.Count != 1)
			return null;

		(int offset, int removed, int inserted) = _changes[0];

		if (removed == 0 && inserted == 1)
			return new EditorTypingChange(IsInsertion: true, offset, Length: 1);

		return removed == 1 && inserted == 0 ? new EditorTypingChange(IsInsertion: false, offset, Length: 1) : null;
	}

	private void HandleDocumentPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		if (e.PropertyName != "UndoStack" || _document is not { } document || ReferenceEquals(document.UndoStack, _stack))
			return;

		// The engine cleared the old stack when it was replaced, so the entries cannot play their groups.
		if (_stack is { } old)
			old.PropertyChanged -= HandleStackPropertyChanged;

		_stack = document.UndoStack;
		_stack.PropertyChanged += HandleStackPropertyChanged;

		BumpEpoch();
	}

	private void HandleStackPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		if (_isPlayback || e.PropertyName != "CanUndo" || _stack is not { CanUndo: false } || (History.NextUndo ?? History.NextRedo) is null)
			return;

		// The undo list went empty with no playback: the editor cleared its stack, as a diff editor does when it loads a text.
		BumpEpoch();
		History.RecordBarrier("the editor cleared its undo stack");
	}

	private void HandleEditorDocumentChanged(object? sender, EventArgs e)
	{
		if (!IsRecording || ReferenceEquals(_editor.Document, _document))
			return;

		ITextSource? expected = _headText;

		DetachDocument();
		BumpEpoch();
		AttachDocument(_editor.Document);

		// A new document with the text the history expects keeps the history through its text entries, and any other text ends it.
		if (expected is not null && _document is { } document && !string.Equals(expected.Text, document.Text, StringComparison.Ordinal))
			History.RecordBarrier("the editor showed another document");
	}

	private void BumpEpoch()
	{
		_ = Interlocked.Increment(ref _epoch);

		// The entries of an earlier epoch are text entries now, so none of them counts toward the engine stack or waits to be forgotten.
		_mirrors.Clear();
		_topOwner = null;

		UpdateSizeLimit();
	}

	// The engine keeps as many top-level groups as the history keeps markers, so the groups of an entry that left the history leave the engine too.
	// The limit holds one group more, because the group of an update closes before the recorder counts its marker.
	private void UpdateSizeLimit()
	{
		if (_stack is not { } stack || !IsRecording)
			return;

		int markers = 0;

		foreach (EditorUndoMirrorEntry entry in _mirrors)
		{
			if (entry.IsMirror)
				markers += entry.Markers.Count;
		}

		stack.SizeLimit = markers + 1;
	}

	private void RouteGestures()
	{
		TextArea textArea = _editor.TextArea;

#if AVALONIA
		foreach (
			RoutedCommandBinding existing in textArea
				.CommandBindings.Where(binding => binding.Command == ApplicationCommands.Undo || binding.Command == ApplicationCommands.Redo)
				.ToList()
		)
		{
			_ = textArea.CommandBindings.Remove(existing);
		}

		textArea.CommandBindings.Add(
			new RoutedCommandBinding(ApplicationCommands.Undo, (_, e) => ExecuteGesture(redo: false, e), (_, e) => CanExecuteGesture(redo: false, e))
		);

		textArea.CommandBindings.Add(
			new RoutedCommandBinding(ApplicationCommands.Redo, (_, e) => ExecuteGesture(redo: true, e), (_, e) => CanExecuteGesture(redo: true, e))
		);
#else
		foreach (
			CommandBinding existing in textArea
				.CommandBindings.Cast<CommandBinding>()
				.Where(binding => binding.Command == ApplicationCommands.Undo || binding.Command == ApplicationCommands.Redo)
				.ToList()
		)
		{
			textArea.CommandBindings.Remove(existing);
		}

		textArea.CommandBindings.Add(
			new CommandBinding(ApplicationCommands.Undo, (_, e) => ExecuteGesture(redo: false, e), (_, e) => CanExecuteGesture(redo: false, e))
		);

		textArea.CommandBindings.Add(
			new CommandBinding(ApplicationCommands.Redo, (_, e) => ExecuteGesture(redo: true, e), (_, e) => CanExecuteGesture(redo: true, e))
		);
#endif // AVALONIA
	}

	private void CanExecuteGesture(bool redo, CanExecuteRoutedEventArgs e)
	{
		e.CanExecute = !IsDisposed && CanRunNext(redo);
		e.Handled = true;
	}

	private void ExecuteGesture(bool redo, ExecutedRoutedEventArgs e)
	{
		e.Handled = true;

		if (!IsDisposed)
			_ = RunGestureAsync(redo);
	}

	// The history reports its result through the RunCompleted event of the tracker, so a gesture that nothing awaits loses nothing.
	private async Task RunGestureAsync(bool redo)
	{
		// The author is the one of the gesture, whoever is the current one once the views published.
		Func<CancellationToken, ValueTask<UndoResult>> runNextAsync = ChooseRun(redo);

		// An entry with no dispatcher runs on the thread of the caller, so the wait comes back to it.
		await _histories.PublishAsync(History).ConfigureAwait(true);
		_ = await runNextAsync(CancellationToken.None).ConfigureAwait(false);
	}

	// What another view holds back is recorded before the run, where it is the next step to undo and ends the redo list.
	private bool CanRunNext(bool redo) => _histories.HasPendingChanges(History) ? !redo : HasNext(redo);

	private bool HasNext(bool redo)
	{
		if (_options.ResolveAuthor is not { } resolveAuthor)
			return redo ? History.CanRedo : History.CanUndo;

		UndoAuthorHistory own = History.ForAuthor(resolveAuthor());
		return redo ? own.CanRedo : own.CanUndo;
	}

	private Func<CancellationToken, ValueTask<UndoResult>> ChooseRun(bool redo)
	{
		if (_options.ResolveAuthor is not { } resolveAuthor)
			return redo ? History.RedoAsync : History.UndoAsync;

		UndoAuthorHistory own = History.ForAuthor(resolveAuthor());
		return redo ? own.RedoAsync : own.UndoAsync;
	}
}
