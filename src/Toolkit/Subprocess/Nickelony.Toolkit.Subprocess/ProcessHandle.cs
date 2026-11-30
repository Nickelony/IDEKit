using System.Buffers;
using System.Diagnostics;
using System.Text;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>Adapts <see cref="Process"/> to <see cref="IProcessHandle"/>.</summary>
/// <remarks>
/// Redirected standard output and error are drained asynchronously from the moment the handle is created, so a process
/// that writes more than the operating-system pipe buffer cannot deadlock a caller that waits for it to exit.
/// The capture accessors return the drained text and block (or wait asynchronously) until the stream closes.
/// A configured capture bound is applied while the drain runs: the excess is discarded, the pipe keeps being drained,
/// and the capture reports the truncation. Disposal releases the captured pipes, which unblocks a drain
/// a quiet descendant would otherwise keep parked, and cancels the drain token so an incomplete drain ends by faulting
/// instead of buffering output after the run. A <see cref="DisposalGate"/> makes disposal a one-time claim and reports
/// the torn-down <see cref="Process"/> failure as <see cref="ObjectDisposedException"/>, while a different failure
/// the race produces keeps its own type.
/// </remarks>
internal sealed class ProcessHandle : IProcessHandle
{
	private const int DrainBufferSize = 4096;

	private readonly Process _process;
	private readonly int _processId;

	// The descendants at the moment of the stop request on Linux and macOS, where an orphan leaves the tree of its parent when the parent exits.
	private IReadOnlyList<PosixProcessTree.DescendantEntry> _descendantsAtStop = [];
	private readonly CancellationTokenSource _drainCancellation = new();
	private readonly DisposalGate _gate = new();

	private readonly Stream? _standardOutputPipe;
	private readonly Stream? _standardErrorPipe;

	private readonly Task<string>? _standardOutputTask;
	private readonly Task<string>? _standardErrorTask;

	private readonly Task? _standardInputTask;

	private readonly CaptureTruncation _standardOutputTruncation = new();
	private readonly CaptureTruncation _standardErrorTruncation = new();

	internal ProcessHandle(
		Process process,
		bool redirectStandardOutput,
		bool redirectStandardError,
		int? maxCapturedCharactersPerStream = null,
		bool redirectStandardInput = false,
		string? standardInput = null,
		Action<string>? standardOutputLineReceived = null,
		Action<string>? standardErrorLineReceived = null
	)
	{
		_process = process;

		// The identifier is captured before the process can exit or be disposed, so the handle reports it for
		// its whole lifetime.
		_processId = process.Id;

		if (redirectStandardOutput)
		{
			_standardOutputPipe = process.StandardOutput.BaseStream;

			_standardOutputTask = DrainAsync(
				reader: process.StandardOutput,
				maxCapturedCharactersPerStream,
				truncation: _standardOutputTruncation,
				lines: standardOutputLineReceived is null ? null : new OutputLineSplitter(standardOutputLineReceived),
				cancellationToken: _drainCancellation.Token
			);
		}

		if (redirectStandardError)
		{
			_standardErrorPipe = process.StandardError.BaseStream;

			_standardErrorTask = DrainAsync(
				reader: process.StandardError,
				maxCapturedCharactersPerStream,
				truncation: _standardErrorTruncation,
				lines: standardErrorLineReceived is null ? null : new OutputLineSplitter(standardErrorLineReceived),
				cancellationToken: _drainCancellation.Token
			);
		}

		if (redirectStandardInput)
			_standardInputTask = FeedStandardInputAsync(process.StandardInput, standardInput, _drainCancellation.Token);
	}

	public int ProcessId
	{
		get
		{
			_gate.ThrowIfDisposed(this);
			return _processId;
		}
	}

	// The genuine failure of an exit read - the process has not exited - is meaningful before disposal and is
	// indistinguishable from the released-process shape, so it must not be reported as the disposal result.
	public int ExitCode => _gate.ExecuteUnmasked(this, () => _process.ExitCode);

	public string StandardOutput => _gate.Execute(this, () => RequireStandardOutput(_standardOutputTask).GetAwaiter().GetResult());

	public string StandardError => _gate.Execute(this, () => RequireStandardError(_standardErrorTask).GetAwaiter().GetResult());

	public bool StandardOutputTruncated => _gate.Execute(this, () => _standardOutputTask is not null && _standardOutputTruncation.Truncated);

	public bool StandardErrorTruncated => _gate.Execute(this, () => _standardErrorTask is not null && _standardErrorTruncation.Truncated);

	public void WaitForExit() => _gate.Execute(this, _process.WaitForExit);

	public bool WaitForExit(int timeoutMilliseconds)
	{
		// The argument is validated before the disposal guard so an invalid timeout is reported as a range
		// error even when the handle was already disposed.
		ArgumentOutOfRangeException.ThrowIfLessThan(timeoutMilliseconds, Timeout.Infinite);
		return _gate.Execute(this, () => _process.WaitForExit(timeoutMilliseconds));
	}

	public Task WaitForExitAsync(CancellationToken cancellationToken = default) =>
		_gate.Execute(this, () => _process.WaitForExitAsync(cancellationToken));

	public Task<string> ReadStandardOutputAsync(CancellationToken cancellationToken = default) =>
		_gate.Execute(this, () => RequireStandardOutput(_standardOutputTask).WaitAsync(cancellationToken));

	public Task<string> ReadStandardErrorAsync(CancellationToken cancellationToken = default) =>
		_gate.Execute(this, () => RequireStandardError(_standardErrorTask).WaitAsync(cancellationToken));

	public bool TryRequestStop() => _gate.Execute(this, SendStopRequest);

	public void Kill() => _gate.Execute(this, _process.Kill);

	public void KillEntireProcessTree() => _gate.Execute(this, KillTree);

	public void Dispose()
	{
		if (!_gate.TryBeginDispose())
			return;

		try
		{
			// Releasing the captured pipes frees the redirected streams and unblocks a read that a quiet
			// descendant would otherwise keep parked for an unbounded time; the drain token is canceled so a
			// drain that has not completed ends by faulting.
			_drainCancellation.Cancel();

			_process.Dispose();
			_standardOutputPipe?.Dispose();
			_standardErrorPipe?.Dispose();
		}
		finally
		{
			_drainCancellation.Dispose();

			// The faults of the ended drains are observed so they cannot surface as unobserved exceptions.
			ObserveDrainFault(_standardOutputTask);
			ObserveDrainFault(_standardErrorTask);
			ObserveDrainFault(_standardInputTask);
		}
	}

	private bool SendStopRequest()
	{
		if (OperatingSystem.IsWindows())
			return WindowsStopInterop.TrySend(_process);

		// The descendants are listed before the signal, because they have another parent once the process exits.
		if (!_process.HasExited)
			_descendantsAtStop = PosixProcessTree.SnapshotDescendants(_processId);

		return PosixStopInterop.TrySend(_process);
	}

	// The process API ends the tree of a running process, and on Linux and macOS the snapshot ends the descendants that a process left
	// behind when it ended itself; on Windows the API still finds them by their parent after the process exited.
	private void KillTree()
	{
		try
		{
			_process.Kill(entireProcessTree: true);
		}
		finally
		{
			PosixProcessTree.End(_descendantsAtStop);
		}
	}

	// Reads the redirected stream into a string until the writer closes it or the handle cancels the drain. The
	// token is best-effort: a read parked on the redirected pipe is unblocked by the pipe disposal in Dispose,
	// and the token only bounds a drain that can observe cancellation.
	private static async Task<string> DrainAsync(
		StreamReader reader,
		int? maxCapturedCharactersPerStream,
		CaptureTruncation truncation,
		OutputLineSplitter? lines,
		CancellationToken cancellationToken
	)
	{
		var builder = new StringBuilder();
		char[] buffer = ArrayPool<char>.Shared.Rent(DrainBufferSize);

		try
		{
			while (true)
			{
				int read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);

				if (read == 0)
				{
					lines?.Complete();
					return builder.ToString();
				}

				// The host sees the text before the bound discards any of it.
				lines?.Append(buffer.AsSpan(0, read));

				AppendBounded(builder, buffer, read, maxCapturedCharactersPerStream, truncation);
			}
		}
		finally
		{
			ArrayPool<char>.Shared.Return(buffer);
		}
	}

	// The excess beyond the bound is discarded while the read continues, so a flooding process still has its
	// pipe drained and never blocks on a full buffer while the captured text stays within the bound.
	private static void AppendBounded(
		StringBuilder builder,
		char[] buffer,
		int read,
		int? maxCapturedCharactersPerStream,
		CaptureTruncation truncation
	)
	{
		if (maxCapturedCharactersPerStream is not { } maximum)
		{
			builder.Append(buffer, 0, read);
			return;
		}

		int remaining = maximum - builder.Length;

		if (remaining <= 0)
		{
			truncation.Mark();
			return;
		}

		if (read > remaining)
		{
			truncation.Mark();
			read = remaining;
		}

		builder.Append(buffer, 0, read);
	}

	private static Task<string> RequireStandardOutput(Task<string>? captureTask) =>
		captureTask ?? throw new InvalidOperationException("The process was started without standard-output redirection.");

	private static Task<string> RequireStandardError(Task<string>? captureTask) =>
		captureTask ?? throw new InvalidOperationException("The process was started without standard-error redirection.");

	// Writes the text to the redirected input and closes it, so a child that reads its input to the end sees the end. A child that exits
	// or closes its input before it reads everything is not a failure of the run, and neither is the disposal that ends the write.
	private static async Task FeedStandardInputAsync(StreamWriter writer, string? text, CancellationToken cancellationToken)
	{
		try
		{
			if (text is not null)
				await writer.WriteAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
		{
			// The child stopped reading its input, which is not a failure of the run.
		}
		finally
		{
			try
			{
				await writer.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is IOException or ObjectDisposedException)
			{
				// The pipe was already closed.
			}
		}
	}

	private static void ObserveDrainFault(Task? drainTask)
	{
		if (drainTask is null)
			return;

		if (drainTask.IsCompleted)
		{
			_ = drainTask.Exception;
			return;
		}

		_ = drainTask.ContinueWith(static task => _ = task.Exception, TaskScheduler.Default);
	}

	/// <summary>Records whether a drain discarded output beyond the configured capture bound.</summary>
	private sealed class CaptureTruncation
	{
		private int _truncated;

		internal bool Truncated => Volatile.Read(ref _truncated) != 0;

		internal void Mark() => Volatile.Write(ref _truncated, 1);
	}
}
