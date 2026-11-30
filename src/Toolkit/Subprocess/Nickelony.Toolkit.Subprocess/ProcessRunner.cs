using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Runs external
/// processes from <see cref="ProcessRunRequest"/> values, handling timeouts, cancellation, output capture,
/// and process-tree termination.
/// </summary>
/// <remarks>
/// The runner holds immutable configuration and is safe for concurrent calls.
/// </remarks>
public sealed class ProcessRunner : IProcessRunner, IProcessLauncher
{
	private readonly IProcessHandleFactory _handleFactory;
	private readonly ProcessRunnerOptions _options;

	// The options of a handle that the caller drives: a descendant scope would end the process when the caller disposes the handle.
	private readonly ProcessRunnerOptions _startOptions;

	/// <summary>Creates a runner that runs processes with the given options.</summary>
	/// <param name="options">
	/// The run options; <see langword="null"/> takes <see cref="ProcessRunnerOptions.Default"/>.
	/// </param>
	public ProcessRunner(ProcessRunnerOptions? options = null)
		: this(new ProcessHandleFactory(), options) { }

	internal ProcessRunner(IProcessHandleFactory handleFactory, ProcessRunnerOptions? options = null)
	{
		_handleFactory = handleFactory;
		_options = options ?? ProcessRunnerOptions.Default;
		_startOptions = _options.EndDescendantsWithRun ? _options with { EndDescendantsWithRun = false } : _options;
	}

	/// <inheritdoc/>
	public IProcessHandle Start(ProcessRunRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		ValidateRequest(request);

		// A shell launch resolves the target through the operating system without returning a process handle,
		// so it cannot satisfy this contract; Run and RunAsync report it as NoProcessHandle.
		if (request.UseShellExecute)
			throw new ArgumentException("Shell execution does not produce a process handle; use Run or RunAsync.", nameof(request));

		return _handleFactory.Create(request, _startOptions, out _) ?? throw new InvalidOperationException("The process could not be started.");
	}

	/// <inheritdoc/>
	public ProcessRunResult Run(ProcessRunRequest request, CancellationToken cancellationToken = default) =>
		RunAsync(request, cancellationToken).GetAwaiter().GetResult();

	/// <inheritdoc/>
	public async Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		ValidateRequest(request);

		// A canceled token must not spawn a doomed process or produce its side effects.
		if (cancellationToken.IsCancellationRequested)
			return new ProcessRunResult { Outcome = ProcessRunOutcome.CanceledBeforeStart };

		IProcessHandle? created;
		IDisposable? descendantScope;

		try
		{
			created = _handleFactory.Create(request, _options, out descendantScope);
		}
		catch (Win32Exception exception)
		{
			// The operating system refused the launch, such as a missing executable or working directory or a denied access.
			// Every other start failure is a setting the process API rejects as misuse or a platform that cannot start processes,
			// which the caller must see as an exception.
			return new ProcessRunResult { Outcome = ProcessRunOutcome.StartFailed, Exception = exception };
		}

		using IProcessHandle? process = created;
		using IDisposable? descendants = descendantScope;

		if (process is null)
		{
			// Shell execution can satisfy the request without returning a process handle.
			return new ProcessRunResult
			{
				Outcome = cancellationToken.IsCancellationRequested ? ProcessRunOutcome.CanceledBeforeStart : ProcessRunOutcome.NoProcessHandle,
			};
		}

		ProcessRunOutcome outcome;
		bool exitObserved;
		bool stoppedGracefully = false;

		try
		{
			outcome = await WaitForExitOutcomeAsync(process, request.Timeout, cancellationToken).ConfigureAwait(false);

			if (outcome == ProcessRunOutcome.Exited)
			{
				exitObserved = true;
			}
			else
			{
				// A cancellation and a timeout take the same path: the process is asked to stop first, so it can clean up.
				stoppedGracefully = await StopGracefullyAsync(process, request.StopGracePeriod ?? _options.StopGracePeriod).ConfigureAwait(false);

				if (stoppedGracefully)
				{
					// The process ended itself, and the descendants it left behind end now, so the run still ends the tree and an orphan
					// that holds the redirected pipes cannot make the capture unavailable.
					TerminateBestEffort(process);
					exitObserved = true;
				}
				else
				{
					exitObserved = await TerminateProcessTreeAsync(
							process,
							request.TerminationConfirmationGracePeriod ?? _options.TerminationConfirmationGracePeriod
						)
						.ConfigureAwait(false);
				}
			}
		}
		catch
		{
			// A failed wait must not leak a live child. Termination is best-effort and must not replace the
			// failure the caller has to observe, so a termination failure is swallowed here.
			try
			{
				TerminateBestEffort(process);
			}
			catch
			{
				// The process could not be terminated; the original failure is what matters.
			}

			throw;
		}

		// Descendants end before the capture, so a detached one that holds a redirected pipe cannot make the output unavailable.
		descendants?.Dispose();

		string? standardOutput = null;
		string? standardError = null;

		bool standardOutputTruncated = false;
		bool standardErrorTruncated = false;

		if (exitObserved)
		{
			TimeSpan drainGracePeriod = request.OutputDrainGracePeriod ?? _options.OutputDrainGracePeriod;

			Task<string?> standardOutputCapture = request.RedirectStandardOutput
				? ReadCapturedOutputAsync(process.ReadStandardOutputAsync, drainGracePeriod)
				: Task.FromResult<string?>(null);

			Task<string?> standardErrorCapture = request.RedirectStandardError
				? ReadCapturedOutputAsync(process.ReadStandardErrorAsync, drainGracePeriod)
				: Task.FromResult<string?>(null);

			// The captures run concurrently, so the tail is bounded by one output-drain grace period instead
			// of one period per stream.
			await Task.WhenAll(standardOutputCapture, standardErrorCapture).ConfigureAwait(false);

			standardOutput = await standardOutputCapture.ConfigureAwait(false);
			standardError = await standardErrorCapture.ConfigureAwait(false);

			// A truncation is reported only alongside a capture: a capture that failed or exceeded its grace
			// period reports no output, so it has nothing to describe as truncated.
			standardOutputTruncated = standardOutput is not null && process.StandardOutputTruncated;
			standardErrorTruncated = standardError is not null && process.StandardErrorTruncated;
		}

		// An exit that could not be observed leaves the exit code unobservable, and a skipped capture reports
		// no output; the result describes both instead of blocking on either. The process identifier is
		// reported whenever a handle was produced, so a host can still act on a process that may be running.
		return new ProcessRunResult
		{
			Outcome = outcome,
			ExitCode = exitObserved ? process.ExitCode : null,
			StoppedGracefully = stoppedGracefully,
			ProcessId = process.ProcessId,
			StandardOutput = standardOutput,
			StandardOutputTruncated = standardOutputTruncated,
			StandardError = standardError,
			StandardErrorTruncated = standardErrorTruncated,
		};
	}

	// The request validates its own property values when it is constructed; the runner rejects the combinations
	// that depend on the final property values before anything is launched.
	private static void ValidateRequest(ProcessRunRequest request)
	{
		if (request.RawArguments.Length > 0 && request.ArgumentList.Count > 0)
			throw new ArgumentException("Set either RawArguments or ArgumentList, not both.", nameof(request));

		if (request.UseShellExecute)
		{
			if (request.RedirectStandardOutput || request.RedirectStandardError)
			{
				throw new ArgumentException(
					"Shell execution cannot be combined with standard-output or standard-error redirection.",
					nameof(request)
				);
			}

			if (request.CloseStandardInput || request.StandardInput is not null)
				throw new ArgumentException("Shell execution cannot be combined with standard-input redirection.", nameof(request));

			// Only Windows rejects environment overrides combined with shell execution; the runner rejects them
			// on every platform so a request behaves the same everywhere.
			if (request.EnvironmentVariables.Count > 0)
				throw new ArgumentException("Shell execution cannot be combined with environment variable overrides.", nameof(request));
		}

		if (request.StandardOutputEncoding is not null && !request.RedirectStandardOutput)
			throw new ArgumentException("StandardOutputEncoding requires RedirectStandardOutput.", nameof(request));

		if (request.StandardErrorEncoding is not null && !request.RedirectStandardError)
			throw new ArgumentException("StandardErrorEncoding requires RedirectStandardError.", nameof(request));

		if (request.StandardOutputLineReceived is not null && !request.RedirectStandardOutput)
			throw new ArgumentException("StandardOutputLineReceived requires RedirectStandardOutput.", nameof(request));

		if (request.StandardErrorLineReceived is not null && !request.RedirectStandardError)
			throw new ArgumentException("StandardErrorLineReceived requires RedirectStandardError.", nameof(request));
	}

	// Waits for the exit, the deadline, or cancellation, and reports which ended the wait. The deadline is
	// enforced by a timer instead of a polling loop, so the waited time does not drift with wait granularity.
	private static async Task<ProcessRunOutcome> WaitForExitOutcomeAsync(
		IProcessHandle process,
		TimeSpan? timeout,
		CancellationToken cancellationToken
	)
	{
		// A null timeout and Timeout.InfiniteTimeSpan both wait indefinitely.
		TimeSpan? deadline = timeout is { } value && value != Timeout.InfiniteTimeSpan ? value : null;

		// A timeout shorter than one millisecond never waits: a single non-blocking probe reports whether the
		// process already exited, and a running process is terminated instead of waited for. The caller's token
		// decides the classification when the probe did not observe an exit.
		if (deadline is { } probeTimeout && probeTimeout < TimeSpan.FromMilliseconds(1))
		{
			if (process.WaitForExit(0))
				return ProcessRunOutcome.Exited;

			return cancellationToken.IsCancellationRequested ? ProcessRunOutcome.Canceled : ProcessRunOutcome.TimedOut;
		}

		if (deadline is null && !cancellationToken.CanBeCanceled)
		{
			await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
			return ProcessRunOutcome.Exited;
		}

		using var waitSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		if (deadline is { } waitTimeout)
			waitSource.CancelAfter(waitTimeout);

		try
		{
			await process.WaitForExitAsync(waitSource.Token).ConfigureAwait(false);
			return ProcessRunOutcome.Exited;
		}
		catch (OperationCanceledException)
		{
			// The caller's cancellation is the stronger signal: it wins when it is observed, and a deadline
			// that fired alone is reported as a timeout.
			return cancellationToken.IsCancellationRequested ? ProcessRunOutcome.Canceled : ProcessRunOutcome.TimedOut;
		}
	}

	// Reads a captured stream within the output-drain grace period. Pipes stay open while any descendant holds them, so an unfinished
	// drain is reported as unavailable output instead of an unbounded wait.

	// Only the failures the capture can raise are reported that way: a pipe that fails while read (IOException or InvalidDataException),
	// a capture against a disposed handle (ObjectDisposedException), a rejected byte sequence (DecoderFallbackException), and the grace
	// period (OperationCanceledException).

	// The capture therefore cannot change an otherwise completed run; every other failure, out-of-memory included, propagates.
	private static async Task<string?> ReadCapturedOutputAsync(Func<CancellationToken, Task<string>> readAsync, TimeSpan drainGracePeriod)
	{
		using var drainSource = new CancellationTokenSource(drainGracePeriod);

		try
		{
			return await readAsync(drainSource.Token).ConfigureAwait(false);
		}
		catch (Exception exception)
			when (exception
					is IOException
						or InvalidDataException
						or ObjectDisposedException
						or DecoderFallbackException
						or OperationCanceledException
			)
		{
			return null;
		}
	}

	// Asks the process to stop and observes its exit within the stop grace period, and reports whether it exited. A zero period sends
	// nothing, so the caller terminates at once as before, and a request that cannot be delivered ends the wait without a pause.

	// The cancellation of the run is not a token of this wait: it already ended the run, and a second one must not cut the period short.
	private static async Task<bool> StopGracefullyAsync(IProcessHandle process, TimeSpan stopGracePeriod)
	{
		if (stopGracePeriod == TimeSpan.Zero || !process.TryRequestStop())
			return false;

		try
		{
			using var graceSource = new CancellationTokenSource(stopGracePeriod);
			await process.WaitForExitAsync(graceSource.Token).ConfigureAwait(false);

			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
		catch (InvalidOperationException)
		{
			// The handle cannot observe the process; the termination that follows reports it.
			return false;
		}
		catch (Win32Exception)
		{
			// Observing the exit can fail for operating-system reasons; the termination that follows reports it.
			return false;
		}
	}

	// Terminates the process tree best-effort and observes the exit within the termination-confirmation grace period. A
	// terminated child can outlive the kill call, so the exit is observed for at most the period instead of
	// assumed; a failed kill must not turn into an unbounded wait.
	private static async Task<bool> TerminateProcessTreeAsync(IProcessHandle process, TimeSpan terminationConfirmationGracePeriod)
	{
		TerminateBestEffort(process);

		try
		{
			using var graceSource = new CancellationTokenSource(terminationConfirmationGracePeriod);
			await process.WaitForExitAsync(graceSource.Token).ConfigureAwait(false);

			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
		catch (InvalidOperationException)
		{
			// The handle cannot observe the process; the exit stays unobserved.
			return false;
		}
		catch (Win32Exception)
		{
			// Observing the exit can fail for operating-system reasons; the exit stays unobserved.
			return false;
		}
	}

	private static void TerminateBestEffort(IProcessHandle process)
	{
		try
		{
			process.KillEntireProcessTree();
		}
		catch (Exception exception) when (IsTerminationFailure(exception))
		{
			// Tree termination can be unsupported, can fail for some descendants, or can find the process
			// gone; fall back to terminating only the launched process.
			try
			{
				process.Kill();
			}
			catch (Exception fallbackException) when (IsTerminationFailure(fallbackException))
			{
				// The process could not be terminated; the bounded wait reports the unobserved exit.
			}
		}
	}

	// Process.Kill(entireProcessTree: true) reports partial tree failures as AggregateException; the other types cover an unsupported
	// tree walk, an unavailable process, and an operating-system refusal.

	// A disposed handle reports its own ObjectDisposedException, which is a disposal signal rather than a termination failure.

	// An aggregate is a termination failure only when it carries at least one inner failure and every inner failure is one too, so an
	// unrelated fault wrapped in an aggregate, and an empty aggregate, are not swallowed as "the process could not be terminated".
	private static bool IsTerminationFailure(Exception exception)
	{
		if (exception is not AggregateException aggregate)
			return exception is (InvalidOperationException and not ObjectDisposedException) or NotSupportedException or Win32Exception;

		ReadOnlyCollection<Exception> innerFailures = aggregate.InnerExceptions;

		if (innerFailures.Count == 0)
			return false;

		foreach (Exception failure in innerFailures)
		{
			if (!IsTerminationFailure(failure))
				return false;
		}

		return true;
	}
}
