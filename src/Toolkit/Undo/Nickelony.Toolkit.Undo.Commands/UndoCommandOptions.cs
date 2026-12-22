using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.Undo.Commands;

/// <summary>
/// Chooses the thread of the notifications, the author and the run of an undo for an <see cref="UndoCommandSet"/>.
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
	/// <see cref="UndoHistory.ForAuthor"/>, and <see cref="UndoCommandSet.BeginGroup(CommandDescriptor)"/> and
	/// <see cref="UndoCommandSet.BeginBatch(string)"/> make the steps of that author. A function that returns
	/// <see langword="null"/> names the author that has no name.
	/// </para>
	/// <para>
	/// It is called in the flow of the command that runs and on each thread that reads a title or the availability, so it
	/// answers at once. When the author changes with no change of the history, the host tells its surfaces.
	/// </para>
	/// </remarks>
	public Func<string?>? ResolveAuthor { get; init; }

	/// <summary>
	/// The run of an undo, or <see langword="null"/> to call <see cref="UndoHistory.UndoAsync(CancellationToken)"/> or, with
	/// <see cref="ResolveAuthor"/>, the undo of the author.
	/// </summary>
	/// <remarks>
	/// A host sets it when the history needs a step before the undo, such as publishing what an editor holds back. It stands
	/// for the whole run, so a host that sets <see cref="ResolveAuthor"/> too undoes the step of the author here itself.
	/// It is called on the thread that runs the handlers of the runner (its dispatcher thread when it has one),
	/// before the first await of the command.
	/// </remarks>
	public Func<UndoHistory, CancellationToken, ValueTask<UndoResult>>? UndoAsync { get; init; }

	/// <summary>
	/// The run of a redo, or <see langword="null"/> to call <see cref="UndoHistory.RedoAsync(CancellationToken)"/> or, with
	/// <see cref="ResolveAuthor"/>, the redo of the author.
	/// </summary>
	/// <remarks>
	/// It stands for the whole run, as <see cref="UndoAsync"/> does, and it is called on the thread that runs the handlers
	/// of the runner (its dispatcher thread when it has one), before the first await of the command.
	/// </remarks>
	public Func<UndoHistory, CancellationToken, ValueTask<UndoResult>>? RedoAsync { get; init; }

	/// <summary>The options with no dispatcher, no author and the run of the history itself.</summary>
	public static UndoCommandOptions Default { get; } = new();
}
