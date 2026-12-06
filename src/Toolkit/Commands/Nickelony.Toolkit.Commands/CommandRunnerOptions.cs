namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Configures how a <see cref="CommandRunner"/> reaches the host: the thread that runs handlers, the undo group
/// of a run, the <see cref="OperationTracker"/> that shows a run as an operation, and the report of a subscriber's fault.
/// </summary>
public sealed record CommandRunnerOptions
{
	/// <summary>
	/// The dispatcher of the thread that runs handlers, or <see langword="null"/> to run them on the calling thread.
	/// </summary>
	/// <remarks>
	/// With a dispatcher, a handler starts on its thread whichever thread calls the runner,
	/// and a dispatcher that refuses the work ends the run as <see cref="CommandRunOutcome.Unavailable"/>. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#threads-and-the-dispatcher">commands guide</see>
	/// owns the rest.
	/// </remarks>
	public IUiDispatcher? Dispatcher { get; init; }

	/// <summary>Opens the undo group of a run, or <see langword="null"/> when the host keeps no undo history.</summary>
	/// <remarks>
	/// The runner disposes the returned group once after the handler ends, whatever the outcome,
	/// and a function that returns <see langword="null"/> opts the command out. With a dispatcher the function
	/// and the disposal run on its thread; without one the function may be called from several threads at once. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#one-run-is-one-undo-step">commands guide</see>
	/// owns the order and what the step covers.
	/// </remarks>
	public Func<CommandDescriptor, IDisposable?>? BeginUndoGroup { get; init; }

	/// <summary>
	/// The tracker that shows each run as an operation with a cancel request, or <see langword="null"/> to track none.
	/// </summary>
	/// <remarks>
	/// The runner begins a cancelable operation titled with the command title, or its id
	/// when it has none, when a command is found and its arguments bind. A cancel request of the tracker cancels
	/// the token of the run, and the operation ends with the run: completed, canceled or failed with the message
	/// of the result. Each <see cref="CommandContext.Report"/> of the handler updates the progress and the status line
	/// of the operation.
	/// </remarks>
	public OperationTracker? OperationTracker { get; init; }

	/// <summary>
	/// Receives the exception of a subscriber of <see cref="CommandRunner.CommandRunStarted"/>,
	/// <see cref="CommandRunner.CommandRunCompleted"/> or <see cref="CommandRunner.CommandStateChanged"/> that threw,
	/// or <see langword="null"/> to report it nowhere.
	/// </summary>
	/// <remarks>
	/// A subscriber that throws changes no result. A handler fault is no subscriber fault: the exception of a command's
	/// handler ends the run as <see cref="CommandRunOutcome.Failed"/> and never reaches this function. The function runs on
	/// the thread that raised the event, which is the dispatcher thread when there is one, and an exception of the function
	/// itself is dropped.
	/// </remarks>
	public Action<Exception>? ReportFault { get; init; }

	/// <summary>
	/// The options with every member at its default: no dispatcher, no undo history and no fault report.
	/// </summary>
	public static CommandRunnerOptions Default { get; } = new();
}
