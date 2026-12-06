namespace Nickelony.Toolkit.Subprocess;

/// <summary>Runs external processes to an outcome for compiler, formatter, linter, and generator integration.</summary>
/// <remarks>
/// <para>
/// <see cref="RunAsync"/> is the member that an implementation writes. <see cref="Run"/> has a default body that
/// blocks the calling thread on <see cref="RunAsync"/>, so a fake that implements the asynchronous member alone
/// compiles and answers both. <see cref="ProcessRunner"/> implements <see cref="Run"/> itself.
/// </para>
/// <para>
/// An implementation whose <see cref="RunAsync"/> resumes on the context of the caller, such as an <c>await</c> without
/// <c>ConfigureAwait(false)</c>, deadlocks when <see cref="Run"/> is called on a UI thread through the default body.
/// A decorator therefore forwards <see cref="Run"/> to the <see cref="Run"/> of the runner it wraps.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a runner that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IProcessRunner
{
	/// <summary>
	/// Waits for the process described by the request to exit, for its timeout to elapse, or for cancellation,
	/// then returns the outcome.
	/// </summary>
	/// <param name="request">The process run request.</param>
	/// <param name="cancellationToken">A token that can cancel the wait.</param>
	/// <returns>The run outcome.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The request combines settings the launch mechanism cannot honor, such as shell execution with redirection
	/// or environment overrides, both argument shapes set, or an output encoding without the matching redirection.
	/// The request is rejected before anything is launched.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The process API rejects the start settings as misuse, or cannot wait on the started process.
	/// </exception>
	/// <exception cref="PlatformNotSupportedException">The platform cannot start the process.</exception>
	/// <remarks>
	/// <para>
	/// This method blocks the calling thread; prefer <see cref="RunAsync"/> when the caller can await.
	/// The process handle is disposed before this method returns.
	/// </para>
	/// <para>
	/// A start that the operating system refuses, such as a missing
	/// executable or working directory or a denied access, is reported as <see cref="ProcessRunOutcome.StartFailed"/>,
	/// with the <see cref="System.ComponentModel.Win32Exception"/> in <see cref="ProcessRunResult.Exception"/>.
	/// Nothing was launched.
	/// </para>
	/// <para>
	/// Cancellation is reported as an outcome instead of an exception: a token that is already canceled
	/// when the call starts is reported as <see cref="ProcessRunOutcome.CanceledBeforeStart"/>
	/// without launching anything. A token canceled while the runner waits
	/// is reported as <see cref="ProcessRunOutcome.Canceled"/>, and an elapsed timeout as <see cref="ProcessRunOutcome.TimedOut"/>.
	/// Either way the runner asks the process to stop and waits up to <see cref="ProcessRunnerOptions.StopGracePeriod"/> for
	/// it to exit, terminates a process that did not exit, and ends the descendants that are left, so the run ends the tree. On
	/// Linux and macOS those are the descendants that existed when the stop was requested, and that end is untested there.
	/// <see cref="ProcessRunResult.StoppedGracefully"/> tells whether the process ended itself.
	/// </para>
	/// <para>
	/// Redirected standard output and error are drained while the process runs, so a child that writes
	/// more than the operating-system pipe buffer cannot deadlock the wait.
	/// </para>
	/// <para>
	/// After the exit is observed, the capture waits at most one output-drain grace period for the pipes to close;
	/// when a descendant keeps a pipe open or the capture fails, the corresponding output is reported as unavailable.
	/// The stop request, the kill confirmation and the output capture can therefore add the configured grace periods after the timeout
	/// or cancellation ended the wait; see <see cref="ProcessRunnerOptions"/> for the defaults.
	/// </para>
	/// </remarks>
	ProcessRunResult Run(ProcessRunRequest request, CancellationToken cancellationToken = default)
		=> RunAsync(request, cancellationToken).GetAwaiter().GetResult();

	/// <summary>
	/// Asynchronously waits for the process described by the request to exit, for its timeout to elapse,
	/// or for cancellation, then returns the outcome.
	/// </summary>
	/// <param name="request">The process run request.</param>
	/// <param name="cancellationToken">A token that can cancel the wait.</param>
	/// <returns>A task that produces the run outcome.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The request combines settings the launch mechanism cannot honor, such as shell execution with redirection
	/// or environment overrides, both argument shapes set, or an output encoding without the matching redirection.
	/// The request is rejected before anything is launched.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The process API rejects the start settings as misuse, or cannot wait on the started process.
	/// </exception>
	/// <exception cref="PlatformNotSupportedException">The platform cannot start the process.</exception>
	/// <remarks>
	/// The wait, termination, output-capture, and cancellation behavior matches <see cref="Run"/>.
	/// The configured timeout is enforced with a deadline so the waited time does not drift, and the process handle
	/// is disposed before the returned task completes.
	/// </remarks>
	Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default);
}
