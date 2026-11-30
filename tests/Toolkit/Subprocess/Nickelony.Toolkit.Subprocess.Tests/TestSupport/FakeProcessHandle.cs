namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>A controllable process handle used by the runner tests.</summary>
/// <remarks>
/// The handle models the pieces of <see cref="IProcessHandle"/> the runner depends on: an exit source
/// that a kill call completes, immediately or after a delay; capture sources that can stay pending or fault;
/// and counters that pin which operations ran. Configure it with an object initializer.
/// </remarks>
internal sealed class FakeProcessHandle : IProcessHandle
{
	private TaskCompletionSource? _exitSource;

	private TaskCompletionSource<string>? _standardOutputSource;
	private TaskCompletionSource<string>? _standardErrorSource;

	public int ExitCodeValue { get; init; }

	public int ProcessId { get; init; } = 4242;

	public string StandardOutputText { get; init; } = string.Empty;

	public string StandardErrorText { get; init; } = string.Empty;

	public bool StandardOutputTruncated { get; init; }

	public bool StandardErrorTruncated { get; init; }

	/// <summary>Whether the process has already exited when the run starts.</summary>
	public bool ExitsImmediately { get; init; } = true;

	/// <summary>Whether the capture sources stay pending until the reading side cancels.</summary>
	public bool HoldsCapturedOutput { get; init; }

	/// <summary>Whether a kill call completes the exit source.</summary>
	public bool CompletesExitOnKill { get; init; } = true;

	/// <summary>
	/// The delay between a kill call and the completed exit; <see langword="null"/> completes it immediately.
	/// </summary>
	public TimeSpan? KillExitDelay { get; init; }

	/// <summary>
	/// Whether a stop request reaches the process; a handle that cannot be asked to stop leaves the runner to terminate it.
	/// </summary>
	public bool AcceptsStopRequest { get; init; }

	/// <summary>Whether a delivered stop request completes the exit source, as a process that ends itself does.</summary>
	public bool ExitsOnStopRequest { get; init; }

	/// <summary>The fault that the standard-output capture produces instead of text.</summary>
	public Exception? StandardOutputFault { get; init; }

	public Action? OnKill { get; init; }

	public Action? OnKillEntireProcessTree { get; init; }

	public Action? OnWaitForExitAsync { get; init; }

	public int ExitCode => Exited ? ExitCodeValue : throw new InvalidOperationException("The process has not exited.");

	/// <summary>
	/// The captured standard output; throws while the capture is pending, so a test never blocks on it.
	/// </summary>
	/// <exception cref="InvalidOperationException">The capture has not completed with text.</exception>
	public string StandardOutput => Captured(StandardOutputSource, "standard output");

	/// <summary>
	/// The captured standard error; throws while the capture is pending, so a test never blocks on it.
	/// </summary>
	/// <exception cref="InvalidOperationException">The capture has not completed with text.</exception>
	public string StandardError => Captured(StandardErrorSource, "standard error");

	public bool Exited => ExitSource.Task.IsCompleted;

	private TaskCompletionSource ExitSource => _exitSource ??= CreateExitSource();

	private TaskCompletionSource<string> StandardOutputSource => _standardOutputSource ??= CreateStandardOutputSource();

	private TaskCompletionSource<string> StandardErrorSource => _standardErrorSource ??= CreateStandardErrorSource();

	public int TimedWaitForExitCalls { get; private set; }

	public int WaitForExitAsyncCalls { get; private set; }

	public int StopRequestCalls { get; private set; }

	public int KillCalls { get; private set; }

	public int KillEntireProcessTreeCalls { get; private set; }

	public int StandardOutputReadCalls { get; private set; }

	public int StandardErrorReadCalls { get; private set; }

	public bool Disposed { get; private set; }

	public void WaitForExit() => ExitSource.Task.GetAwaiter().GetResult();

	public bool WaitForExit(int timeoutMilliseconds)
	{
		TimedWaitForExitCalls++;

		if (Exited)
			return true;

		// Honor the timeout instead of reporting the exit unconditionally: a zero probe stays non-blocking
		// while a positive bound blocks until the exit source completes or the bound elapses, matching the
		// adapter contract the runner relies on.
		return ExitSource.Task.Wait(timeoutMilliseconds);
	}

	public Task WaitForExitAsync(CancellationToken cancellationToken = default)
	{
		WaitForExitAsyncCalls++;
		OnWaitForExitAsync?.Invoke();

		return ExitSource.Task.WaitAsync(cancellationToken);
	}

	public Task<string> ReadStandardOutputAsync(CancellationToken cancellationToken = default)
	{
		StandardOutputReadCalls++;

		return StandardOutputFault is not null
			? Task.FromException<string>(StandardOutputFault)
			: StandardOutputSource.Task.WaitAsync(cancellationToken);
	}

	public Task<string> ReadStandardErrorAsync(CancellationToken cancellationToken = default)
	{
		StandardErrorReadCalls++;
		return StandardErrorSource.Task.WaitAsync(cancellationToken);
	}

	public bool TryRequestStop()
	{
		StopRequestCalls++;

		if (ExitsOnStopRequest && AcceptsStopRequest)
			ExitSource.TrySetResult();

		return AcceptsStopRequest;
	}

	public void Kill()
	{
		KillCalls++;
		OnKill?.Invoke();
		CompleteExitOnKill();
	}

	public void KillEntireProcessTree()
	{
		KillEntireProcessTreeCalls++;
		OnKillEntireProcessTree?.Invoke();
		CompleteExitOnKill();
	}

	/// <summary>Completes the held standard-output capture with text, as a descendant that closes its pipe does.</summary>
	public void ReleaseStandardOutput(string text) => StandardOutputSource.TrySetResult(text);

	public void Dispose() => Disposed = true;

	private static string Captured(TaskCompletionSource<string> source, string stream)
	{
		return source.Task.IsCompletedSuccessfully
			? source.Task.Result
			: throw new InvalidOperationException($"The {stream} capture has not completed with text.");
	}

	private TaskCompletionSource CreateExitSource()
	{
		var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		if (ExitsImmediately)
			source.TrySetResult();

		return source;
	}

	private TaskCompletionSource<string> CreateStandardOutputSource()
	{
		var source = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

		if (!HoldsCapturedOutput)
			source.TrySetResult(StandardOutputText);

		return source;
	}

	private TaskCompletionSource<string> CreateStandardErrorSource()
	{
		var source = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

		if (!HoldsCapturedOutput)
			source.TrySetResult(StandardErrorText);

		return source;
	}

	private void CompleteExitOnKill()
	{
		if (!CompletesExitOnKill)
			return;

		if (KillExitDelay is { } delay && delay > TimeSpan.Zero)
		{
			_ = Task.Delay(delay).ContinueWith(static (_, state) => ((TaskCompletionSource)state!).TrySetResult(), ExitSource, TaskScheduler.Default);
			return;
		}

		ExitSource.TrySetResult();
	}
}
