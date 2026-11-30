namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Represents a started external process and provides operations for waiting, requesting termination,
/// and reading output.
/// </summary>
/// <remarks>
/// <para>
/// The caller owns the handle and must release it when finished. Disposing does not terminate the process;
/// it releases the process resources and cancels the pending captures. A capture that has not completed then ends
/// by faulting (typically with <see cref="OperationCanceledException"/>, <see cref="ObjectDisposedException"/>,
/// or <see cref="IOException"/>) instead of waiting for the writers, and members throw
/// <see cref="ObjectDisposedException"/> after disposal.
/// </para>
/// <para>
/// Disposal is idempotent and safe to call concurrently with the members, and the first
/// caller releases the process resources. A member that runs concurrently with disposal either completes or throws
/// <see cref="ObjectDisposedException"/> when it reaches the released process. Any other failure the race produces
/// keeps its own type, so a genuine fault is not hidden behind the disposal.
/// </para>
/// <para>
/// Implementations drain redirected standard output and error while the process runs, so a process that writes
/// more than the operating-system pipe buffer does not block on its own output.
/// </para>
/// <para>
/// A drain completes when every writer closes the pipe - possibly including descendants that inherited
/// the redirected streams - so the blocking accessors can wait for as long as a writer keeps the stream open;
/// the asynchronous accessors accept a cancellation token to bound that wait.
/// </para>
/// </remarks>
public interface IProcessHandle : IDisposable
{
	/// <summary>The operating-system process identifier.</summary>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// The identifier is stable for the handle's lifetime and stays available after the process exits.
	/// </remarks>
	int ProcessId { get; }

	/// <summary>The process exit code after the process has exited.</summary>
	/// <exception cref="InvalidOperationException">The process has not exited.</exception>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	int ExitCode { get; }

	/// <summary>The standard output captured from the redirected output stream.</summary>
	/// <exception cref="InvalidOperationException">
	/// The process was started without standard-output redirection.
	/// </exception>
	/// <exception cref="System.Text.DecoderFallbackException">
	/// The redirected stream contains a sequence the configured encoding rejects.
	/// </exception>
	/// <exception cref="IOException">The redirected stream failed while its capture was read.</exception>
	/// <exception cref="OperationCanceledException">
	/// The capture was canceled, typically because the handle was disposed while the read was in progress.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// Reading the property blocks until the stream closes. Prefer <see cref="ReadStandardOutputAsync"/> to await
	/// the capture or to bound the wait with a token.
	/// </remarks>
	string StandardOutput { get; }

	/// <summary>The standard error captured from the redirected error stream.</summary>
	/// <exception cref="InvalidOperationException">
	/// The process was started without standard-error redirection.
	/// </exception>
	/// <exception cref="System.Text.DecoderFallbackException">
	/// The redirected stream contains a sequence the configured encoding rejects.
	/// </exception>
	/// <exception cref="IOException">The redirected stream failed while its capture was read.</exception>
	/// <exception cref="OperationCanceledException">
	/// The capture was canceled, typically because the handle was disposed while the read was in progress.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// Reading the property blocks until the stream closes. Prefer <see cref="ReadStandardErrorAsync"/> to await
	/// the capture or to bound the wait with a token.
	/// </remarks>
	string StandardError { get; }

	/// <summary>Whether the captured standard output reached the capture bound and the excess was discarded.</summary>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// The flag describes the capture bound only: it is <see langword="false"/>
	/// when standard output was not redirected, and it stays available
	/// when the capture itself later fails or is cut short before the drain completes. The bound is configured
	/// through <see cref="ProcessRunnerOptions.MaxCapturedCharactersPerStream"/>.
	/// </remarks>
	bool StandardOutputTruncated { get; }

	/// <summary>Whether the captured standard error reached the capture bound and the excess was discarded.</summary>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// See <see cref="StandardOutputTruncated"/>; the flag describes the error stream the same way.
	/// </remarks>
	bool StandardErrorTruncated { get; }

	/// <summary>Blocks until the process exits.</summary>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// This method does not terminate the process.
	/// </remarks>
	void WaitForExit();

	/// <summary>
	/// Waits up to the specified number of milliseconds and reports whether the process exited in time.
	/// </summary>
	/// <param name="timeoutMilliseconds">
	/// The maximum wait in milliseconds, or <see cref="Timeout.Infinite"/> to wait indefinitely.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the process exited within the timeout; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than <c>-1</c>.</exception>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// This method does not terminate the process.
	/// </remarks>
	bool WaitForExit(int timeoutMilliseconds);

	/// <summary>Waits until the process exits.</summary>
	/// <param name="cancellationToken">A token that can cancel the wait.</param>
	/// <returns>A task that completes when the process exits.</returns>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> is canceled.</exception>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// This method does not terminate the process. When the token is canceled, the wait ends and the process
	/// keeps running.
	/// </remarks>
	Task WaitForExitAsync(CancellationToken cancellationToken = default);

	/// <summary>Reads all standard output captured from the redirected output stream.</summary>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <returns>A task that produces all captured standard output.</returns>
	/// <exception cref="InvalidOperationException">
	/// The process was started without standard-output redirection.
	/// </exception>
	/// <exception cref="System.Text.DecoderFallbackException">
	/// The redirected stream contains a sequence the configured encoding rejects.
	/// </exception>
	/// <exception cref="IOException">The redirected stream failed while its capture was read.</exception>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> is canceled.</exception>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// The returned task completes when the stream closes. When the token is canceled, the read ends
	/// and the process keeps running; the drain continues in the background. The redirection check throws synchronously
	/// instead of returning a faulted task.
	/// </remarks>
	Task<string> ReadStandardOutputAsync(CancellationToken cancellationToken = default);

	/// <summary>Reads all standard error captured from the redirected error stream.</summary>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <returns>A task that produces all captured standard error.</returns>
	/// <exception cref="InvalidOperationException">
	/// The process was started without standard-error redirection.
	/// </exception>
	/// <exception cref="System.Text.DecoderFallbackException">
	/// The redirected stream contains a sequence the configured encoding rejects.
	/// </exception>
	/// <exception cref="IOException">The redirected stream failed while its capture was read.</exception>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> is canceled.</exception>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// The returned task completes when the stream closes. When the token is canceled, the read ends
	/// and the process keeps running; the drain continues in the background. The redirection check throws synchronously
	/// instead of returning a faulted task.
	/// </remarks>
	Task<string> ReadStandardErrorAsync(CancellationToken cancellationToken = default);

	/// <summary>Asks the process to end by itself, as a service manager asks a service to stop.</summary>
	/// <returns>
	/// <see langword="true"/> when the request reached the process, which may still ignore it; otherwise,
	/// <see langword="false"/>, such as when the process has exited or the platform and the host cannot deliver it.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// <para>
	/// What the request reaches depends on the platform:
	/// </para>
	/// <list type="bullet">
	/// <item><description>A windowed process on Windows gets <c>WM_CLOSE</c> at its main window, and only there.</description></item>
	/// <item>
	/// <description>
	/// A console process on Windows gets a Ctrl+C event on its console, which reaches every process on that console, its
	/// descendants among them. Only a host without a console of its own can send it safely.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Linux and macOS send <c>SIGTERM</c> to the launched process alone, which a tool may treat differently from the
	/// Ctrl+C of a terminal.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// The method neither waits for the exit nor ends the process, so a caller that needs the process gone waits
	/// for it and then calls <see cref="Kill"/> or <see cref="KillEntireProcessTree"/>.
	/// <see cref="ProcessRunRequest.StopGracePeriod"/> is that wait for a run.
	/// </para>
	/// <para>
	/// On Windows the call returns <see langword="false"/> for a console process that has a visible console window, which is the
	/// default of a request that does not set <see cref="ProcessRunRequest.CreateNoWindow"/>, so a graceful stop needs
	/// <see langword="true"/> there. It returns <see langword="false"/> under a debugger too. The call can block: it holds the
	/// console of the process for about a tenth of a second, and for up to one second in a host whose Ctrl+C is disabled. The
	/// first call that sends Ctrl+C replaces the console control handlers that the host registered, such as
	/// <c>Console.CancelKeyPress</c>, for the rest of the process, and the Windows code is observed behavior that the system
	/// does not document.
	/// </para>
	/// </remarks>
	bool TryRequestStop();

	/// <summary>Forces termination of the process; its descendants are not terminated.</summary>
	/// <exception cref="InvalidOperationException">No process is associated with the handle.</exception>
	/// <exception cref="System.ComponentModel.Win32Exception">The process could not be terminated.</exception>
	/// <exception cref="NotSupportedException">The process is remote.</exception>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// This method does not wait for the process to exit.
	/// </remarks>
	void Kill();

	/// <summary>Forces termination of the process and its descendants.</summary>
	/// <exception cref="InvalidOperationException">
	/// No process is associated with the handle, or the calling process is a member of the process's descendant tree.
	/// </exception>
	/// <exception cref="System.ComponentModel.Win32Exception">The process could not be terminated.</exception>
	/// <exception cref="NotSupportedException">The process is remote.</exception>
	/// <exception cref="AggregateException">Not all processes in the process tree could be terminated.</exception>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	/// <remarks>
	/// This method does not wait for the process to exit. Terminating the process tree may be unsupported
	/// for this process, descendants the caller cannot inspect are skipped, and the call may complete
	/// before every descendant has exited. After the process exited, the call still ends the live children of the process on Windows,
	/// and on Linux and macOS the descendants that <see cref="TryRequestStop"/> listed before it signaled the process, which is untested
	/// on those systems.
	/// </remarks>
	void KillEntireProcessTree();
}
