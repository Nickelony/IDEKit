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
/// <see cref="DocumentHistoryTracker.CreateTextEntry"/> only while <see cref="IsRecording"/> is <see langword="true"/>,
/// and it disposes the lease when the view closes. A host whose editor has a binding leaves the recording to that
/// recorder.
/// </para>
/// </remarks>
public sealed class DocumentRecordingLease : IDisposable
{
	private readonly DocumentHistoryTracker _tracker;
	private readonly Action<string?> _granted;

	internal DocumentRecordingLease(DocumentHistoryTracker tracker, UndoHistory history, Action<string?> granted)
	{
		_tracker = tracker;
		_granted = granted;

		History = history;
	}

	/// <summary>The history of the document that the recorder records when it holds the recording.</summary>
	public UndoHistory History { get; }

	/// <summary>
	/// Whether the recorder holds the recording now, so the changes of its document reach the history through it.
	/// </summary>
	public bool IsRecording => _tracker.IsHolder(this);

	/// <summary>
	/// Gives the recording to the next recorder in line, or leaves the line when this recorder does not hold it.
	/// </summary>
	/// <param name="expectedText">
	/// The text that the entries of the history left in the document, which the next recorder compares
	/// its own view with, or <see langword="null"/> when the caller does not say.
	/// </param>
	public void Release(string? expectedText = null) => _tracker.Release(this, expectedText);

	/// <inheritdoc cref="Release"/>
	public void Dispose() => Release();

	internal void Grant(string? expectedText) => _granted(expectedText);
}
