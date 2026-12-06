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
	/// A failure to open the next server instance ends the listening of the owner and goes here. A later instance then
	/// finds the lock held and no server, so its hand-over ends as <see cref="SingleInstanceSendOutcome.Unavailable"/>
	/// until the owner exits.
	/// </para>
	/// </remarks>
	public Action<Exception>? ReportFault { get; init; }
}

/// <summary>How the attempt of an instance to own a name ended.</summary>
/// <remarks>The enum can grow, so a host that switches over it keeps a default branch.</remarks>
public enum SingleInstanceAcquireOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>This instance owns the name, and <see cref="SingleInstanceAcquireResult.Gate"/> holds its gate.</summary>
	Owner = 1,

	/// <summary>
	/// Another instance owns the name, or a process that holds no lock of this user serves its pipe, such as a process
	/// of another user that took the name first.
	/// </summary>
	/// <remarks>
	/// The instance hands its command line over with
	/// <see cref="SingleInstanceGate.SendAsync(string, IReadOnlyList{string}, CancellationToken)"/>, which reports a pipe of
	/// another user as <see cref="SingleInstanceSendOutcome.HeldByAnotherOwner"/>.
	/// </remarks>
	AlreadyOwned = 2,

	/// <summary>
	/// The instance lock cannot be taken, so no instance can tell whether it owns the name;
	/// <see cref="SingleInstanceAcquireResult.Exception"/> holds the failure.
	/// </summary>
	/// <remarks>
	/// The user has neither a local application data folder nor, outside Windows, a runtime folder, the lock folder cannot
	/// be created, the current user cannot open the lock file, or another user owns the lock folder or the lock file.
	/// </remarks>
	Unavailable = 3,
}

/// <summary>The result of an attempt of an instance to own a name, with the gate of the owner.</summary>
public sealed class SingleInstanceAcquireResult
{
	private SingleInstanceAcquireResult(SingleInstanceAcquireOutcome outcome, SingleInstanceGate? gate, Exception? exception)
	{
		Outcome = outcome;
		Gate = gate;
		Exception = exception;
	}

	/// <summary>How the attempt ended.</summary>
	public SingleInstanceAcquireOutcome Outcome { get; }

	/// <summary>
	/// The gate of the owner, which the caller disposes when the application exits; otherwise,
	/// <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The value is not <see langword="null"/> exactly when <see cref="Outcome"/> is
	/// <see cref="SingleInstanceAcquireOutcome.Owner"/>.
	/// </remarks>
	public SingleInstanceGate? Gate { get; }

	/// <summary>
	/// The lock-folder failure behind <see cref="SingleInstanceAcquireOutcome.Unavailable"/>; otherwise,
	/// <see langword="null"/>.
	/// </summary>
	public Exception? Exception { get; }

	internal static SingleInstanceAcquireResult Owner(SingleInstanceGate gate) => new(SingleInstanceAcquireOutcome.Owner, gate, exception: null);

	internal static SingleInstanceAcquireResult AlreadyOwned() => new(SingleInstanceAcquireOutcome.AlreadyOwned, gate: null, exception: null);

	internal static SingleInstanceAcquireResult Unavailable(Exception exception) =>
		new(SingleInstanceAcquireOutcome.Unavailable, gate: null, exception);
}
