using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.Undo.Commands;

/// <summary>
/// Chooses the thread of the notifications, the author and what runs before an undo or a redo for an
/// <see cref="UndoCommandSet"/>.
/// </summary>
public sealed record UndoCommandOptions
{
	/// <summary>
	/// The dispatcher that coalesces the notifications to the runner, or <see langword="null"/> to notify on the thread
	/// that changed the history.
	/// </summary>
	/// <remarks>
	/// A history raises <see cref="UndoHistory.Changed"/> for every keystroke on the thread
	/// that changed it. With a dispatcher, the set posts one notification for each turn of it, so a window thread reads
	/// the titles once.
	/// </remarks>
	public IUiDispatcher? Dispatcher { get; init; }

	/// <summary>
	/// Names whoever runs a command, so the commands act on the steps of that author, or <see langword="null"/> for commands
	/// that act on the whole history.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host with several authors sets it. The undo, the redo, their titles and their availability then follow
	/// <see cref="UndoHistory.ForAuthor"/>, and <see cref="UndoCommandSet.BeginGroup"/> and
	/// <see cref="UndoCommandSet.BeginBatch"/> make the steps of that author. A function that returns
	/// <see langword="null"/> names the author that has no name. A blank name is a defect of the host: a run ends as failed,
	/// and reading a title or the availability throws an <see cref="ArgumentException"/>.
	/// </para>
	/// <para>
	/// It is called in the flow of the command that runs and on each thread that reads a title or the availability, so it
	/// answers at once. A host that learns the author with the call sets an <see cref="AsyncLocal{T}"/> before it runs the
	/// command and reads it here. When the author changes with no change of the history, the host calls
	/// <see cref="UndoCommandSet.RaiseCommandStateChanged"/>.
	/// </para>
	/// </remarks>
	public Func<string?>? ResolveAuthor { get; init; }

	/// <summary>
	/// Runs before an undo or a redo in the history that it receives, or <see langword="null"/> when nothing has to.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host sets it when the history lacks something until then, such as the typing that an editor holds back. The set
	/// chooses the step afterwards, so what the function records is the newest step, and what is recorded until it ends counts
	/// as made before the undo. The undo then goes on in the
	/// synchronization context of the command, such as the window thread.
	/// </para>
	/// <para>
	/// It is called on the thread that runs the handlers of the runner (its dispatcher thread when it has one), before the
	/// first await of the command. An exception that it throws ends the run of the command as failed, and a cancellation ends
	/// it as canceled, with no step undone.
	/// </para>
	/// </remarks>
	public Func<UndoHistory, CancellationToken, ValueTask>? PrepareAsync { get; init; }

	/// <summary>
	/// Tells whether <see cref="PrepareAsync"/> would record something in the history that it receives, or
	/// <see langword="null"/> when nothing tells.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Only the surfaces need it. While it answers <see langword="true"/>, the undo is offered under its plain title, because
	/// the change has no name yet, and the redo is not offered, because the change ends the redo list. It knows no author, so
	/// the undo can answer that there is nothing to undo when the change is the one of somebody else.
	/// </para>
	/// <para>
	/// A run calls <see cref="PrepareAsync"/> whatever it answers. It is called on each thread that reads a title or the
	/// availability, so it answers at once. The host calls <see cref="UndoCommandSet.RaiseCommandStateChanged"/> when the
	/// answer changed.
	/// </para>
	/// </remarks>
	public Func<UndoHistory, bool>? HasPendingChanges { get; init; }

	/// <summary>The options with no dispatcher, no author and nothing to run before an undo.</summary>
	public static UndoCommandOptions Default { get; } = new();
}
