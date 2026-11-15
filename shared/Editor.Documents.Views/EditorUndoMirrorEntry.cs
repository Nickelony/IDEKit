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
/// A run of typing and a group that the engine continued join into one entry, which then owns several markers. The merge runs under the lock
/// of the tracker, so it reads its two entries and calls nothing else.
/// </para>
/// </remarks>
internal sealed class EditorUndoMirrorEntry : IUndoEntry, IDisposable
{
	private readonly List<EditorUndoStep> _markers = [];
	private readonly DocumentHistoryTracker _histories;
	private readonly UndoHistory _history;
	private readonly ITextSource _before;
	private readonly bool _continues;
	private readonly int _epoch;

	private EditorUndoRecorder? _recorder;
	private ITextSource _after;
	private EditorTypingChange? _typing;
	private long _lastTimestamp;
	private IUndoEntry? _textEntry;

	internal EditorUndoMirrorEntry(
		EditorUndoRecorder recorder,
		DocumentHistoryTracker histories,
		UndoHistory history,
		EditorUndoStep marker,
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

		Dispatcher = dispatcher;
		Description = typing is null ? "Edit" : "Typing";

		_markers.Add(marker);
	}

	public string Description { get; }

	public IUiDispatcher? Dispatcher { get; }

	internal IReadOnlyList<EditorUndoStep> Markers => _markers;

	/// <summary>Whether the engine can still play the groups of this entry.</summary>
	internal bool IsMirror => TryGetRecorder(out _);

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) =>
		TryGetRecorder(out EditorUndoRecorder? recorder) ? new ValueTask<UndoReadiness>(recorder.CheckPlayable()) : TextEntry.CheckUndoAsync(cancellationToken);

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) =>
		TryGetRecorder(out EditorUndoRecorder? recorder) ? new ValueTask<UndoReadiness>(recorder.CheckPlayable()) : TextEntry.CheckRedoAsync(cancellationToken);

	public ValueTask UndoAsync(CancellationToken cancellationToken) =>
		TryGetRecorder(out EditorUndoRecorder? recorder) ? recorder.PlayAsync(this, undo: true, cancellationToken) : TextEntry.UndoAsync(cancellationToken);

	public ValueTask RedoAsync(CancellationToken cancellationToken) =>
		TryGetRecorder(out EditorUndoRecorder? recorder) ? recorder.PlayAsync(this, undo: false, cancellationToken) : TextEntry.RedoAsync(cancellationToken);

	/// <summary>Absorbs the entry recorded next when the engine continued the group of this one, or the two are one run of typing.</summary>
	public bool TryMerge(IUndoEntry newer)
	{
		if (newer is not EditorUndoMirrorEntry next || !TryGetRecorder(out EditorUndoRecorder? recorder) || !next.TryGetRecorder(out EditorUndoRecorder? nextRecorder) || !ReferenceEquals(recorder, nextRecorder))
			return false;

		EditorTypingChange? joined =
			_typing is { } run && next._typing is { } nextRun && run.Continues(nextRun) && recorder.IsWithinTypingWindow(_lastTimestamp, next._lastTimestamp)
				? run.Join(nextRun)
				: null;

		if (!next._continues && joined is null)
			return false;

		if (joined is { } typing)
			_typing = typing;

		_markers.AddRange(next._markers);
		next._markers.Clear();

		_after = next._after;
		_lastTimestamp = next._lastTimestamp;

		return true;
	}

	/// <summary>Whether a playback in the given direction still has a group of this entry to play.</summary>
	internal bool NeedsPlayback(bool undo) => undo ? _markers.Exists(marker => !marker.IsUndone) : _markers.Exists(marker => marker.IsUndone);

	internal bool Owns(EditorUndoStep marker) => _markers.Contains(marker);

	/// <summary>
	/// Finds the recorder when the engine can still play the groups of this entry: it lives and serves the stack the entry was recorded in.
	/// </summary>
	private bool TryGetRecorder([NotNullWhen(true)] out EditorUndoRecorder? recorder)
	{
		recorder = _recorder;
		return recorder is { IsDisposed: false } && recorder.Epoch == _epoch;
	}

	public void Dispose() => _recorder?.Forget(this);

	private IUndoEntry TextEntry =>
		_textEntry ??= _histories.CreateTextEntry(documentUri: (DocumentUri)_history.Key, Description, textBefore: _before.Text, textAfter: _after.Text);
}
