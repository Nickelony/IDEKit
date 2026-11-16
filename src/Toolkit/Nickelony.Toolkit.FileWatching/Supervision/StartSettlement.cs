namespace Nickelony.Toolkit.FileWatching;

/// <summary>The result of settling a start under the supervisor lock.</summary>
/// <param name="Installed">Whether the started watcher became the active one.</param>
/// <param name="SupervisorDisposed">Whether the supervisor or its owner was disposed while the start ran.</param>
/// <param name="FailureRaced">Whether the installed watcher reported a failure before the start settled.</param>
/// <param name="RacedFailure">The exception of that failure, if one was provided.</param>
/// <param name="Baseline">
/// The baseline capture that the installation opened, or <see langword="null"/> when none was asked for.
/// </param>
internal readonly record struct StartSettlement(
	bool Installed,
	bool SupervisorDisposed,
	bool FailureRaced,
	Exception? RacedFailure,
	BaselineGate? Baseline
);
