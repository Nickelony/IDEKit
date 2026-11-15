using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;
#if AVALONIA
using AvaloniaEdit.Document;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
using ICSharpCode.AvalonEdit.Document;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>The entry that mirrors one step of the undo stack of an editor into the history of its document.</summary>
/// <remarks>
/// <para>
/// While the recorder that made the entry still serves the same stack, an undo and a redo play the engine groups that hold the markers of the entry,
/// so the engine restores the caret and the selection. Once the stack was replaced, cleared or outgrown by a change that the history did not make,
/// or the recorder was disposed, the entry degrades to a text entry that puts the text before or after back through the store.
/// </para>
/// <para>
/// One engine group has one owner. A run of typing and a group that the engine continued join into one entry, which then owns several markers.
/// When the history cannot merge a continuation into the entry before it, the continuation is an entry of its own that owns no marker and delegates
/// to the owner, so whichever of the two runs first plays the group and the other finds it played. The merge runs under the lock of the tracker,
/// so it reads its two entries and calls nothing else.
/// </para>
/// </remarks>
internal sealed class EditorUndoMirrorEntry : IUndoEntry, IDisposable
{
	private readonly object _gate = new();
	private readonly DocumentHistoryTracker _histories;
	private readonly UndoHistory _history;
	private readonly ITextSource _before;
	private readonly bool _continues;
	private readonly int _epoch;
	private readonly EditorUndoMirrorEntry? _owner;

	private EditorUndoStep[] _markers;
	private EditorUndoRecorder? _recorder;
	private ITextSource _after;
	private EditorTypingChange? _typing;
	private long _lastTimestamp;
	private IUndoEntry? _textEntry;
	private EditorUndoMirrorEntry? _absorber;

	internal EditorUndoMirrorEntry(
		EditorUndoRecorder recorder,
		DocumentHistoryTracker histories,
		UndoHistory history,
		EditorUndoStep? marker,
		EditorUndoMirrorEntry? owner,
		ITextSource before,
		ITextSource after,
		EditorTypingChange? typing,
		bool continues,
		long timestamp,
		IUiDispatcher dispatcher
	)
	{
		_recorder = recorder;
		_histories = histories;
		_history = history;
		_before = before;
		_after = after;
		_typing = typing;
		_continues = continues;
		_lastTimestamp = timestamp;
		_epoch = recorder.Epoch;
		_owner = owner;
		_markers = marker is null ? [] : [marker];

		Dispatcher = dispatcher;
		Description = typing is null ? "Edit" : "Typing";
	}

	public string Description { get; }

	public IUiDispatcher? Dispatcher { get; }

	/// <summary>The markers of the engine groups that this entry plays, which are none for an entry that delegates to its owner.</summary>
	internal IReadOnlyList<EditorUndoStep> Markers
	{
		get
		{
			lock (_gate)
				return _markers;
		}
	}

	/// <summary>Whether the engine can still play the groups of this entry.</summary>
	internal bool IsMirror => TryGetRecorder(out _);

	/// <summary>Whether every marker of this entry was undone last, so its groups lie on the redo stack of the engine.</summary>
	internal bool IsOnRedoStack
	{
		get
		{
			lock (_gate)
				return _markers.Length > 0 && Array.TrueForAll(_markers, marker => marker.IsUndone);
		}
	}

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) =>
		TryGetRecorder(out EditorUndoRecorder? recorder) ? new ValueTask<UndoReadiness>(recorder.CheckPlayable()) : TextEntry.CheckUndoAsync(cancellationToken);

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) =>
		TryGetRecorder(out EditorUndoRecorder? recorder) ? new ValueTask<UndoReadiness>(recorder.CheckPlayable()) : TextEntry.CheckRedoAsync(cancellationToken);

	public ValueTask UndoAsync(CancellationToken cancellationToken) => RunAsync(undo: true, cancellationToken);

	public ValueTask RedoAsync(CancellationToken cancellationToken) => RunAsync(undo: false, cancellationToken);

	/// <summary>Absorbs the entry recorded next when the engine continued the group of this one, or the two are one run of typing.</summary>
	public bool TryMerge(IUndoEntry newer)
	{
		if (newer is not EditorUndoMirrorEntry next || !TryGetRecorder(out EditorUndoRecorder? recorder) || !next.TryGetRecorder(out EditorUndoRecorder? nextRecorder) || !ReferenceEquals(recorder, nextRecorder))
			return false;

		lock (_gate)
		{
			EditorTypingChange? joined =
				_typing is { } run && next._typing is { } nextRun && run.Continues(nextRun) && recorder.IsWithinTypingWindow(_lastTimestamp, next._lastTimestamp)
					? run.Join(nextRun)
					: null;

			if (!next._continues && joined is null)
				return false;

			if (joined is { } typing)
				_typing = typing;

			lock (next._gate)
			{
				_markers = [.. _markers, .. next._markers];
				next._markers = [];
				next._absorber = this;

				_after = next._after;
				_lastTimestamp = next._lastTimestamp;
			}
		}

		return true;
	}

	/// <summary>Takes over the marker of an update that the engine continued into the group of this entry.</summary>
	internal void Adopt(EditorUndoStep marker)
	{
		lock (_gate)
			_markers = [.. _markers, marker];
	}

	/// <summary>Finds the entry that holds the groups of this one now: the entry that absorbed it, or this entry.</summary>
	internal EditorUndoMirrorEntry Resolve()
	{
		EditorUndoMirrorEntry current = this;

		while (true)
		{
			EditorUndoMirrorEntry? next;

			lock (current._gate)
				next = current._absorber;

			if (next is null)
				return current;

			current = next;
		}
	}

	/// <summary>Whether a playback in the given direction still has a group of this entry to play.</summary>
	internal bool NeedsPlayback(bool undo)
	{
		lock (_gate)
			return Array.Exists(_markers, marker => marker.IsUndone == !undo);
	}

	internal bool Owns(EditorUndoStep marker)
	{
		lock (_gate)
			return Array.IndexOf(_markers, marker) >= 0;
	}

	/// <summary>Finds the sequence numbers of the oldest and the newest marker of this entry.</summary>
	/// <returns><see langword="true"/> when the entry owns a marker; otherwise, <see langword="false"/>.</returns>
	internal bool TryGetSpan(out long oldest, out long newest)
	{
		lock (_gate)
		{
			oldest = long.MaxValue;
			newest = long.MinValue;

			foreach (EditorUndoStep marker in _markers)
			{
				oldest = Math.Min(oldest, marker.Sequence);
				newest = Math.Max(newest, marker.Sequence);
			}

			return _markers.Length > 0;
		}
	}

	public void Dispose() => _recorder?.Forget(this);

	private IUndoEntry TextEntry => _textEntry ??= _histories.CreateTextEntry(documentUri: (DocumentUri)_history.Key, Description, textBefore: _before.Text, textAfter: AfterText);

	// A merge that runs on the thread of a record that waited for a run changes the text after the entry, so the text is read under the lock.
	private string AfterText
	{
		get
		{
			lock (_gate)
				return _after.Text;
		}
	}

	/// <summary>
	/// Finds the recorder when the engine can still play the groups of this entry: it lives and serves the stack the entry was recorded in.
	/// </summary>
	private bool TryGetRecorder([NotNullWhen(true)] out EditorUndoRecorder? recorder)
	{
		recorder = _recorder;
		return recorder is { IsDisposed: false } && recorder.Epoch == _epoch;
	}

	private async ValueTask RunAsync(bool undo, CancellationToken cancellationToken)
	{
		if (TryGetRecorder(out EditorUndoRecorder? recorder) && await recorder.PlayAsync(_owner?.Resolve() ?? this, undo, cancellationToken).ConfigureAwait(false))
			return;

		// The recorder found the engine stack out of step with the history and degraded the entries, so the text entry takes the run.
		UndoReadiness readiness = undo
			? await TextEntry.CheckUndoAsync(cancellationToken).ConfigureAwait(false)
			: await TextEntry.CheckRedoAsync(cancellationToken).ConfigureAwait(false);

		if (readiness.Kind != UndoReadinessKind.Ready)
			throw new UndoRefusedException(readiness);

		if (undo)
			await TextEntry.UndoAsync(cancellationToken).ConfigureAwait(false);
		else
			await TextEntry.RedoAsync(cancellationToken).ConfigureAwait(false);
	}
}
