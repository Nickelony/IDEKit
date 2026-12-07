namespace Nickelony.Toolkit.Commands;

/// <summary>
/// What a surface needs to know about one command in one reading: whether its context supports it, whether a run
/// with no arguments can start now, and the reason when it cannot.
/// </summary>
/// <param name="IsSupported">
/// Whether the context can ever run the command, as <see cref="CommandRunner.IsSupported"/> answers.
/// </param>
/// <param name="CanRun">
/// Whether a run with no arguments can start now, as <see cref="CommandRunner.CanRun"/> answers.
/// </param>
/// <param name="UnavailableReason">
/// Why a run cannot start now, as <see cref="CommandRunner.GetUnavailableReason"/> answers, or <see langword="null"/>
/// when it can or the catalog lacks the command.
/// </param>
/// <remarks>
/// <see cref="CommandRunner.GetAvailabilityState"/> returns it. It asks each check of the descriptor
/// at most once, where the three questions asked one by one ask the support check up to three times
/// and the availability check twice, so a surface that reads many commands on every refresh reads
/// it once for each. The record is immutable and holds no reference to the runner.
/// </remarks>
public readonly record struct CommandAvailabilityState(bool IsSupported, bool CanRun, string? UnavailableReason);
