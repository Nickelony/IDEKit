using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.Undo.Commands;

/// <summary>
/// Chooses the thread of the notifications and the run of an undo for an <see cref="UndoCommandSet"/>.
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

	/// <summary>The run of an undo, or <see langword="null"/> to call <see cref="UndoHistory.UndoAsync"/>.</summary>
	/// <remarks>
	/// A host sets it when the history needs a step before the undo, such as publishing what an editor holds back.
	/// It is called on the thread that runs the handlers of the runner (its dispatcher thread when it has one),
	/// before the first await of the command.
	/// </remarks>
	public Func<UndoHistory, CancellationToken, ValueTask<UndoResult>>? UndoAsync { get; init; }

	/// <summary>The run of a redo, or <see langword="null"/> to call <see cref="UndoHistory.RedoAsync"/>.</summary>
	/// <remarks>
	/// It is called on the thread that runs the handlers of the runner (its dispatcher thread when it has one),
	/// before the first await of the command.
	/// </remarks>
	public Func<UndoHistory, CancellationToken, ValueTask<UndoResult>>? RedoAsync { get; init; }

	/// <summary>The options with no dispatcher and the run of the history itself.</summary>
	public static UndoCommandOptions Default { get; } = new();
}
