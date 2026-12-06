namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Configures the bounded waits and the capture of <see cref="ProcessRunner"/>, and whether a run ends the descendants
/// of its process.
/// </summary>
/// <remarks>
/// <para>
/// The waits are how long a canceled process may take to exit on its own, how long a terminated process may take
/// to exit, and how long the redirected pipes may take to close. A host can shorten a grace period to keep a tool integration responsive; the run then reports
/// more exits as unobserved and more output as unavailable, because the runner never waits past the configured period.
/// The capture is bounded by default so a flooding tool cannot exhaust memory while it runs, and a host raises
/// the bound or removes it.
/// </para>
/// <para>
/// The options type carries no diagnostic callback or logging dependency. A difficulty the runner
/// cannot recover from - a termination that did not take, an exit it could not observe, or a capture that failed
/// or exceeded its grace period - is reported through the outcome and the <see langword="null"/> exit code or output,
/// without a reason.
/// </para>
/// </remarks>
public sealed record ProcessRunnerOptions
{
	private readonly TimeSpan _stopGracePeriod = TimeSpan.FromSeconds(2);
	private readonly TimeSpan _killConfirmationGracePeriod = TimeSpan.FromSeconds(5);
	private readonly TimeSpan _outputDrainGracePeriod = TimeSpan.FromSeconds(5);

	/// <summary>
	/// The time a canceled or timed-out process gets to exit on its own after the stop request, before the runner
	/// terminates it.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is negative or it is longer than <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The default is two seconds: long enough for a compiler or a formatter to flush its output and remove its
	/// temporary files after Ctrl+C, and short enough that a canceled run in an editor still returns promptly when the
	/// tool ignores the request. A host with a slower shutdown raises it.
	/// </para>
	/// <para>
	/// Zero sends no request and terminates the process at once. Cancellation and a timeout take the same path, and only
	/// <see cref="IProcessRunner.Run"/> and <see cref="IProcessRunner.RunAsync"/> apply the period.
	/// </para>
	/// </remarks>
	public TimeSpan StopGracePeriod
	{
		get => _stopGracePeriod;
		init => _stopGracePeriod = ValidateGracePeriod(value, nameof(StopGracePeriod));
	}

	/// <summary>
	/// The time to wait, after the runner terminated a process, for it to exit before the exit is reported as unobserved.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is negative or it is longer than <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// The default is five seconds. The period applies only after the runner attempted termination.
	/// Zero confirms only an exit that is already observable, so a timeout or cancellation reports no exit code
	/// unless the process exited on its own.
	/// </remarks>
	public TimeSpan KillConfirmationGracePeriod
	{
		get => _killConfirmationGracePeriod;
		init => _killConfirmationGracePeriod = ValidateGracePeriod(value, nameof(KillConfirmationGracePeriod));
	}

	/// <summary>The time to wait for the redirected pipes to close after the exit was observed.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is negative or it is longer than <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// The default is five seconds. The period applies only when output was redirected. It bounds the wait
	/// for descendants that inherited a redirected stream and keep it open. Zero reports the output as unavailable
	/// unless the capture already completed.
	/// </remarks>
	public TimeSpan OutputDrainGracePeriod
	{
		get => _outputDrainGracePeriod;
		init => _outputDrainGracePeriod = ValidateGracePeriod(value, nameof(OutputDrainGracePeriod));
	}

	private const int DefaultMaxCapturedCharactersPerStream = 10_000_000;

	private readonly int? _maxCapturedCharactersPerStream = DefaultMaxCapturedCharactersPerStream;

	/// <summary>
	/// The maximum number of characters captured from each redirected stream; defaults to 10 million,
	/// and <see langword="null"/> captures without a bound.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	/// <remarks>
	/// <para>
	/// The bound applies while the process runs: a stream that exceeds it keeps being drained, so the process
	/// never blocks on its own output, but the excess is discarded. A capture is reported as truncated only when output
	/// beyond the bound was discarded; the reported text then holds at most the bound, and output of exactly the bound
	/// length is not truncated.
	/// </para>
	/// <para>
	/// A capture at the default holds about 20 MB of text per stream, and about twice that while the run
	/// builds its result. A host that wants less memory sets a smaller bound, and a host that runs a tool
	/// with larger output and needs all of it sets <see langword="null"/>. Zero captures nothing and reports any output
	/// as truncated.
	/// </para>
	/// </remarks>
	public int? MaxCapturedCharactersPerStream
	{
		get => _maxCapturedCharactersPerStream;
		init =>
			_maxCapturedCharactersPerStream =
				value is { } characters && characters < 0
					? throw new ArgumentOutOfRangeException(nameof(MaxCapturedCharactersPerStream), value, "The capture bound must not be negative.")
					: value;
	}

	/// <summary>
	/// Whether a run ends the descendants of its process when the run ends; defaults to <see langword="false"/>,
	/// which leaves a descendant that outlives its parent running.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A canceled or timed-out run ends the process tree whatever this option says, so the option matters for a run
	/// whose process exits normally, which otherwise leaves its descendants running. On Linux and macOS the run ends
	/// the descendants that existed when it asked the process to stop, and that end is untested there.
	/// </para>
	/// <para>
	/// A detached descendant can outlive the run and keep the redirected pipes open,
	/// so the output reports as unavailable after the output-drain grace period. With this option the runner ends
	/// the descendants as soon as the process has exited or been terminated, before it reads the output, so the pipes
	/// close and the capture completes. A descendant therefore loses any output it would still have written.
	/// A server that the tool starts and shares with other clients ends too, such as the compiler server and the build
	/// nodes of <c>dotnet build</c>, with any compilation of another client in progress. A host turns off node reuse
	/// and shared compilation for such a tool, or leaves the option off.
	/// </para>
	/// <para>
	/// The option applies to <see cref="ProcessRunner.Run"/> and <see cref="ProcessRunner.RunAsync"/>,
	/// and not to <see cref="ProcessRunner.Start"/>, whose caller drives the lifetime. It takes effect on Windows,
	/// where the runner puts the process in a job object of its own; a descendant that the process
	/// started before the assignment is not in the job, and the run proceeds without the job when the operating
	/// system refuses the assignment. On other platforms the option has no effect. The job also ends a process
	/// whose termination the run could not confirm.
	/// </para>
	/// </remarks>
	public bool KillDescendantsWithRun { get; init; }

	/// <summary>
	/// The options with every member at its default; a host overrides only the members it needs
	/// with a <c>with</c> expression.
	/// </summary>
	public static ProcessRunnerOptions Default { get; } = new();

	// The timer that enforces a grace period rejects values beyond its own ceiling, so the period is bounded
	// here; the bound matches the request timeout so every configured duration shares one ceiling.
	internal static TimeSpan ValidateGracePeriod(TimeSpan value, string propertyName)
	{
		return value < TimeSpan.Zero || value.TotalMilliseconds > int.MaxValue
			? throw new ArgumentOutOfRangeException(
				propertyName,
				value,
				"The grace period must be non-negative and at most int.MaxValue milliseconds."
			)
			: value;
	}
}
