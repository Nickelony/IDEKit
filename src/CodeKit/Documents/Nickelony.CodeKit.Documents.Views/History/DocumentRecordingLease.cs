using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>
/// The place of one editor recorder in the line of recorders that wait to record the history of a document.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="DocumentHistoryTracker.JoinRecording"/> hands one to a recorder. The first recorder
/// of a document records it, and the others wait. The tracker hands the recording to the next one in line
/// when the recorder that holds it calls <see cref="Release"/>.
/// </para>
/// <para>
/// The recorders of the editor bindings call it. So does a host view with no editor engine: it records its changes with
/// <see cref="Record"/> and <see cref="DocumentHistoryTracker.CreateTextEntry"/> only while <see cref="IsRecording"/>
/// is <see langword="true"/>, and it disposes the lease when the view closes. A host whose editor has a binding leaves
/// the recording to that recorder.
/// </para>
/// </remarks>
public sealed class DocumentRecordingLease : IDisposable
{
	private readonly DocumentHistoryTracker _tracker;
	private readonly Action<string?> _granted;
	private readonly Func<string?>? _resolveAuthor;
	private readonly Func<DocumentTypingContext> _resolveTyping;

	private DocumentTypingContext? _lastTyping;
	private bool _isGranting;

	internal DocumentRecordingLease(
		DocumentHistoryTracker tracker,
		UndoHistory history,
		IDocumentView view,
		Action<string?> granted,
		Func<string?>? resolveAuthor
	)
	{
		_tracker = tracker;
		_granted = granted;
		_resolveAuthor = resolveAuthor;
		_resolveTyping = NoteTyping;

		History = history;
		View = view;

		if (view is DocumentTextViewBase textView)
		{
			textView.TypingResolver = _resolveTyping;
			textView.ConflictChanged += HandleConflictChanged;
		}
		else if (view is IDocumentPublishingView publishingView)
		{
			publishingView.Edited += HandleEdited;
		}
	}

	/// <summary>The history of the document that the recorder records when it holds the recording.</summary>
	public UndoHistory History { get; }

	/// <summary>
	/// Whether the recorder holds the recording now, so the changes of its document reach the history through it.
	/// </summary>
	public bool IsRecording => _tracker.IsHolder(this);

	/// <summary>
	/// Whether the change that the view shows now is typing that another view held back. It is a step of its own also
	/// while an undo runs, whose check publishes what the views hold back.
	/// </summary>
	public bool IsTakingTyping => FindTyping() is not null;

	/// <summary>Records a change that the view shows, as a step of whoever made it.</summary>
	/// <param name="createEntry">
	/// Creates the entry for the author that it gets, which is <see langword="null"/> for the author that has no name.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="createEntry"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Call it while the text changes, inside the call of the coordinator that refreshes the view or in the flow of
	/// the edit. It asks the author resolver of the view, and the entry joins the group that is open.
	/// </para>
	/// <para>
	/// A text that another view held back is the typing of whoever typed it there, whoever publishes it. The author is
	/// then the one that the other view noted as the text was typed, and the entry joins the group that was open then,
	/// or none when that group ended.
	/// </para>
	/// </remarks>
	public void Record(Func<string?, IUndoEntry> createEntry)
	{
		ArgumentNullException.ThrowIfNull(createEntry);

		if (FindTyping() is { } typing)
		{
			typing.Run(() => History.Record(createEntry(typing.Author)), isOutsideRun: _tracker.UndoTracker.RunningEntry is not null);
			return;
		}

		History.Record(createEntry(_resolveAuthor?.Invoke()));
		_tracker.NoteRecorded(History);
	}

	/// <summary>
	/// Gives the recording to the next recorder in line, or leaves the line when this recorder does not hold it.
	/// </summary>
	/// <param name="expectedText">
	/// The text that the entries of the history left in the document, which the next recorder compares
	/// its own view with, or <see langword="null"/> when the caller does not say.
	/// </param>
	public void Release(string? expectedText = null)
	{
		if (View is DocumentTextViewBase textView)
		{
			textView.ConflictChanged -= HandleConflictChanged;

			if (textView.TypingResolver == _resolveTyping)
				textView.TypingResolver = null;
		}
		else if (View is IDocumentPublishingView publishingView)
		{
			publishingView.Edited -= HandleEdited;
		}

		_tracker.Release(this, expectedText);
	}

	/// <inheritdoc cref="Release"/>
	public void Dispose() => Release();

	/// <summary>The view whose recorder joined.</summary>
	internal IDocumentView View { get; }

	internal void Grant(string? expectedText)
	{
		_isGranting = true;

		try
		{
			_granted(expectedText);
		}
		finally
		{
			_isGranting = false;
		}
	}

	// At a hand-over, the text beyond the expected one is what the view typed and held back. A view that held nothing back has the text of the
	// document, and the difference is typing that the closing view took with it.
	private DocumentTypingContext? FindTyping()
	{
		if (!_isGranting)
			return DocumentTypingContext.Current;

		return View.HasPendingEdits ? _lastTyping : null;
	}

	private DocumentTypingContext NoteTyping()
	{
		string? author = _resolveAuthor?.Invoke();

		if (author is not null)
			ArgumentException.ThrowIfNullOrWhiteSpace(author);

		return _lastTyping = new DocumentTypingContext(CallbackContext.Capture(), author, _tracker.UndoTracker.CurrentGroup);
	}

	private void HandleConflictChanged(object? sender, EventArgs e) => _tracker.NotePending(History);

	private void HandleEdited(object? sender, EventArgs e) => DocumentTypingContext.NoteLast(View, NoteTyping());
}
