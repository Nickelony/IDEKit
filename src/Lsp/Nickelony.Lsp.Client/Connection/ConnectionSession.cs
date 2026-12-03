using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using StreamJsonRpc;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Stores all process and connection objects associated with one language-server connection generation.
/// </summary>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The source of the end token has no timer and no wait handle, so it holds nothing to release; the garbage collector reclaims it."
)]
internal sealed class ConnectionSession
{
	private const int MaxRecentStandardErrorLines = 5;
	private const int MaxRecentStandardErrorLineCharacters = 200;

	private readonly object _recentStandardErrorSyncRoot = new();
	private readonly Queue<string> _recentStandardErrorLines = [];
	private readonly object _processExitCodeSyncRoot = new();
	private readonly CancellationTokenSource _ended = new();

	private ServerOutputLimitException? _serverOutputFailure;
	private int? _processExitCode;
	private bool _isServerUnresponsive;

	/// <param name="connectionGeneration">The monotonically increasing connection generation.</param>
	/// <param name="process">The owned language-server process, when available.</param>
	/// <param name="readStream">The stream the client reads server output from.</param>
	/// <param name="writeStream">
	/// The stream the client writes requests and notifications to (the server's standard input).
	/// </param>
	internal ConnectionSession(long connectionGeneration, Process? process, Stream readStream, Stream writeStream)
	{
		ConnectionGeneration = connectionGeneration;
		Process = process;
		ReadStream = readStream;
		WriteStream = writeStream;
		EndedToken = _ended.Token;
	}

	/// <summary>
	/// A token that is canceled when the teardown of the session begins, so a host hook that waits on the user
	/// for a message of this session ends with it.
	/// </summary>
	internal CancellationToken EndedToken { get; }

	/// <summary>Cancels <see cref="EndedToken"/>; a repeated call has no effect.</summary>
	/// <param name="reportFault">Reports the <see cref="AggregateException"/> of the callbacks that threw.</param>
	internal void MarkEnded(Action<Exception> reportFault) => CallbackContainment.TryCancel(_ended, reportFault);

	/// <summary>The connection generation this session was created for.</summary>
	internal long ConnectionGeneration { get; }

	/// <summary>The owned server process when the session is backed by a spawned process.</summary>
	internal Process? Process { get; }

	/// <summary>
	/// Whether the owned server process has exited, which is <see langword="false"/> for a session without a process.
	/// </summary>
	internal bool HasProcessExited => Process is { HasExited: true };

	/// <summary>
	/// The exit code of the owned server process, or <see langword="null"/> when it has not exited or the process
	/// is not available.
	/// </summary>
	/// <remarks>
	/// The first successful read is kept, so a read after the process was disposed still reports the code a read
	/// before the disposal saw.
	/// </remarks>
	internal int? ProcessExitCode
	{
		get
		{
			lock (_processExitCodeSyncRoot)
			{
				if (_processExitCode is null && Process is { } process)
				{
					try
					{
						if (process.HasExited)
							_processExitCode = process.ExitCode;
					}
					catch (InvalidOperationException)
					{
						// The process was disposed, or never started, so there is no code to read.
					}
				}

				return _processExitCode;
			}
		}
	}

	/// <summary>
	/// Reads the exit code of the owned server process now, so <see cref="ProcessExitCode"/> still reports
	/// it after the process is disposed.
	/// </summary>
	internal void CaptureProcessExitCode() => _ = ProcessExitCode;

	/// <summary>Waits up to a bound for the owned server process to exit and returns its exit code.</summary>
	/// <param name="timeout">The longest wait for a process that has not exited.</param>
	/// <returns>
	/// The exit code, or <see langword="null"/> when the process did not exit within the bound or is not available.
	/// </returns>
	internal async Task<int?> WaitForProcessExitCodeAsync(TimeSpan timeout)
	{
		if (ProcessExitCode is { } exitCode)
			return exitCode;

		if (Process is not { } process)
			return null;

		using var timeoutSource = new CancellationTokenSource(timeout);

		try
		{
			await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The process did not exit within the bound.
		}
		catch (InvalidOperationException)
		{
			// The teardown disposed the process while this call waited; it kept the exit code if the process had exited.
		}

		return ProcessExitCode;
	}

	/// <summary>
	/// The stream for reading responses and notifications from the server (the server's standard output).
	/// </summary>
	internal Stream ReadStream { get; }

	/// <summary>
	/// The stream for writing requests and notifications to the server (the server's standard input).
	/// </summary>
	internal Stream WriteStream { get; }

	/// <summary>The connection this session was created from.</summary>
	/// <remarks>
	/// A connection owns its streams and process, so teardown disposes it instead of the individual resources.
	/// The client treats a session that has no process as a live protocol channel for the graceful shutdown sequence
	/// until the connection is disposed.
	/// </remarks>
	internal required ILanguageServerConnection Connection { get; init; }

	/// <summary>The message handler bound to the connection streams.</summary>
	internal TolerantHeaderDelimitedMessageHandler? MessageHandler { get; set; }

	/// <summary>
	/// The tracker of the messages and waiting requests of the session, or <see langword="null"/> when the hang report
	/// is off.
	/// </summary>
	internal WireTrafficTracker? WireTraffic => (MessageHandler?.Formatter as TolerantSystemTextJsonFormatter)?.WireTraffic;

	/// <summary>The JSON-RPC instance driving the session.</summary>
	internal JsonRpc? JsonRpc { get; set; }

	/// <summary>The RPC target exposed to the language server.</summary>
	internal ClientRpcTarget? RpcTarget { get; set; }

	/// <summary>The cached process-exited event handler for later detachment.</summary>
	internal EventHandler? ProcessExitedHandler { get; set; }

	/// <summary>The JSON-RPC completion task for orderly shutdown.</summary>
	internal Task? RpcCompletionTask { get; set; }

	/// <summary>The standard-error read loop task for orderly shutdown.</summary>
	internal Task? StandardErrorLoopTask { get; set; }

	/// <summary>
	/// The bound that the server exceeded to end this session, or <see langword="null"/> when it exceeded none.
	/// </summary>
	/// <remarks>
	/// The failure is recorded before the connection reports its loss, so a request or startup attempt that fails
	/// with the loss reads it as the cause.
	/// </remarks>
	internal ServerOutputLimitException? ServerOutputFailure => Volatile.Read(ref _serverOutputFailure);

	/// <summary>
	/// Whether the host reported that the server stopped answering, which makes teardown skip the graceful
	/// shutdown sequence.
	/// </summary>
	internal bool IsServerUnresponsive => Volatile.Read(ref _isServerUnresponsive);

	/// <summary>Records that the host reported the server as unresponsive.</summary>
	internal void MarkServerUnresponsive() => Volatile.Write(ref _isServerUnresponsive, true);

	/// <summary>Records the bound that the server exceeded; the first failure stays.</summary>
	/// <param name="failure">The failure, whose message names the bound.</param>
	internal void RecordServerOutputFailure(ServerOutputLimitException failure) =>
		Interlocked.CompareExchange(ref _serverOutputFailure, failure, comparand: null);

	/// <summary>Records one recent non-empty standard-error line for failure diagnostics.</summary>
	/// <param name="line">The standard-error line.</param>
	internal void RecordStandardErrorLine(string line)
	{
		if (string.IsNullOrWhiteSpace(line))
			return;

		string trimmedLine = line.Trim();

		if (trimmedLine.Length > MaxRecentStandardErrorLineCharacters)
		{
			int kept = char.IsHighSurrogate(trimmedLine[MaxRecentStandardErrorLineCharacters - 1])
				? MaxRecentStandardErrorLineCharacters - 1
				: MaxRecentStandardErrorLineCharacters;

			trimmedLine = trimmedLine[..kept] + "...";
		}

		lock (_recentStandardErrorSyncRoot)
		{
			_recentStandardErrorLines.Enqueue(trimmedLine);

			while (_recentStandardErrorLines.Count > MaxRecentStandardErrorLines)
				_recentStandardErrorLines.Dequeue();
		}
	}

	/// <summary>Returns a compact summary of recent standard-error lines for failure logging.</summary>
	/// <returns>The recent standard-error summary, or <see langword="null"/> when none was recorded.</returns>
	internal string? GetRecentStandardErrorSummary()
	{
		lock (_recentStandardErrorSyncRoot)
		{
			if (_recentStandardErrorLines.Count == 0)
				return null;

			return string.Join(" | ", _recentStandardErrorLines);
		}
	}
}
