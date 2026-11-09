namespace Nickelony.Toolkit.Subprocess;

/// <summary>Reports how an <see cref="IChildProcessLifetimeGuard"/> ended its attempt to bind one process.</summary>
/// <remarks>
/// A guard reports through this result and not through a logger, so the package needs no logging dependency and the caller logs a failure
/// at the level and in the words of its own.
/// </remarks>
public sealed record ChildProcessBindResult
{
	/// <summary>How the attempt ended.</summary>
	public required ChildProcessBindOutcome Outcome { get; init; }

	/// <summary>
	/// The sentence that says which step failed, with the native error code
	/// where the platform gave one; set when <see cref="Outcome"/> is <see cref="ChildProcessBindOutcome.Failed"/>, otherwise <see langword="null"/>.
	/// </summary>
	public string? FailureReason { get; init; }

	/// <summary>The exception that ended the attempt, or <see langword="null"/> when the failure came from a native error code.</summary>
	public Exception? Exception { get; init; }

	/// <summary>The result of a process that the guard now ends with its parent.</summary>
	public static ChildProcessBindResult Bound { get; } = new() { Outcome = ChildProcessBindOutcome.Bound };

	/// <summary>The result of a guard that applied nothing, and nothing went wrong that the caller needs to hear of.</summary>
	public static ChildProcessBindResult NotGuarded { get; } = new() { Outcome = ChildProcessBindOutcome.NotGuarded };
}

/// <summary>Classifies how an attempt to bind a process to an <see cref="IChildProcessLifetimeGuard"/> ended.</summary>
public enum ChildProcessBindOutcome
{
	/// <summary>No outcome was recorded; no attempt ends as it, and a default-constructed result does not describe an attempt.</summary>
	Unknown = 0,

	/// <summary>The guard now ends the process with its parent.</summary>
	Bound = 1,

	/// <summary>
	/// The guard applied nothing. The platform has no guard, the guard was released, or its mechanism failed on an earlier call,
	/// which reported that failure; the process is not guarded, and there is nothing new to report.
	/// </summary>
	NotGuarded = 2,

	/// <summary>The guard tried and failed; <see cref="ChildProcessBindResult.FailureReason"/> says why, and the process is not guarded.</summary>
	Failed = 3,
}
