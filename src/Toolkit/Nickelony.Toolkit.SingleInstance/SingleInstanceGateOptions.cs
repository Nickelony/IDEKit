using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.SingleInstance;

/// <summary>
/// The hooks that <see cref="SingleInstanceGate.Acquire"/> installs for the owner of a name: the handler of a hand-over,
/// the handler of a request to close, the dispatcher that runs them and the report of a fault.
/// </summary>
public sealed record SingleInstanceGateOptions
{
	/// <summary>The options with every member at its default: no handler, no dispatcher and no fault report.</summary>
	public static SingleInstanceGateOptions Default { get; } = new();

	/// <summary>
	/// Receives the command line of each later instance, or <see langword="null"/> to ignore them.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The handler runs on the <see cref="Dispatcher"/> thread when there is a dispatcher, and on a thread-pool thread
	/// otherwise. It runs once per message, in the order of the messages, and never twice at once. A hand-over does not
	/// wait for it, so a slow handler never turns a delivered hand-over into an unavailable owner.
	/// </para>
	/// <para>An exception that the handler throws goes to <see cref="ReportFault"/>.</para>
	/// </remarks>
	public Action<IReadOnlyList<string>>? HandleArguments { get; init; }

	/// <summary>
	/// The dispatcher that runs <see cref="HandleArguments"/> and <see cref="HandleCloseRequestAsync"/>, or
	/// <see langword="null"/> for a thread-pool thread.
	/// </summary>
	public IUiDispatcher? Dispatcher { get; init; }

	/// <summary>
	/// Answers a request of <see cref="SingleInstanceCloser"/> to close, or <see langword="null"/> for an application
	/// that does not listen for such requests.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The handler saves the work or asks the user, and answers <see cref="SingleInstanceCloseDecision.Agree"/> with the
	/// action that ends the application, or <see cref="SingleInstanceCloseDecision.Refuse"/>. It runs on the
	/// <see cref="Dispatcher"/> thread when there is a dispatcher, and on a thread-pool thread otherwise.
	/// </para>
	/// <para>
	/// The handler runs one request at a time, and may take as long as the user does. It receives an empty reason when
	/// the requester gave none, and its token is canceled when the gate is disposed. An exception that it throws goes to
	/// <see cref="ReportFault"/> and answers a refusal.
	/// </para>
	/// </remarks>
	public Func<string, CancellationToken, Task<SingleInstanceCloseDecision>>? HandleCloseRequestAsync { get; init; }

	/// <summary>
	/// Receives the exception of <see cref="HandleArguments"/> and <see cref="HandleCloseRequestAsync"/> and the I/O fault
	/// of a connection, or <see langword="null"/> to drop them.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The report runs on the thread that met the fault, which is a thread-pool thread or the <see cref="Dispatcher"/>
	/// thread, so it only records the fault.
	/// </para>
	/// <para>
	/// A failure to open the next server instance of either pipe, the one for hand-overs or the one for requests to close,
	/// ends that listening and goes here. A later instance then finds the lock held and no server, so its hand-over ends as
	/// <see cref="SingleInstanceSendOutcome.Unavailable"/>, and a request of <see cref="SingleInstanceCloser"/> to close ends as
	/// <see cref="SingleInstanceCloseOutcome.Unreachable"/>, until the owner exits.
	/// </para>
	/// </remarks>
	public Action<Exception>? ReportFault { get; init; }
}
