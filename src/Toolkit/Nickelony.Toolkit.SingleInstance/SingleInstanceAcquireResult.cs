namespace Nickelony.Toolkit.SingleInstance;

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
	/// The instance lock cannot be taken, so this instance cannot tell whether another one owns the name;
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
