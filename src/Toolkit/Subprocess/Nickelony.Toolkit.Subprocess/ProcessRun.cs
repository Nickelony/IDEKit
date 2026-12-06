using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>Describes an external process to launch.</summary>
/// <remarks>
/// <para>
/// The record is immutable: <see cref="ArgumentList"/> and <see cref="EnvironmentVariables"/> are copied
/// from the caller's collections when the request is constructed, and a <see langword="null"/> collection is treated
/// as empty.
/// </para>
/// <para>
/// Equality compares the properties, including the copied collections: argument lists compare by sequence
/// and environment variables compare as a dictionary, so insertion order does not matter. The output encodings compare
/// by their code page and decoder fallback rather than by instance identity, because only their decoding behavior
/// affects the captured text. The line callbacks compare by delegate equality.
/// </para>
/// <para>
/// The record validates the constraints of a single property as it is set; the runner validates combinations
/// of properties before it launches anything, because a combination check depends on the final property values.
/// </para>
/// </remarks>
public sealed record ProcessRunRequest
{
	private static readonly IReadOnlyDictionary<string, string> s_emptyEnvironment = FrozenDictionary<string, string>.Empty;
	private static readonly IReadOnlyList<string> s_emptyArgumentList = [];

	private readonly string _fileName = string.Empty;

	/// <summary>The executable, file, or shell target to launch.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is blank.</exception>
	/// <remarks>
	/// When <see cref="UseShellExecute"/> is <see langword="true"/>, the operating system
	/// resolves the target (an executable, a file, or a URL); otherwise, the value names the executable.
	/// A name without a folder, such as <c>dotnet</c>, is searched in the folder of the host's executable,
	/// the host's current directory, on Windows the system directories, and then the host's <c>PATH</c>, never one set
	/// in <see cref="EnvironmentVariables"/> or the <see cref="WorkingDirectory"/>. Windows appends <c>.exe</c>
	/// to a name without an extension.
	/// </remarks>
	public required string FileName
	{
		get => _fileName;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(FileName));
			_fileName = string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("The file name must not be blank.", nameof(FileName)) : value;
		}
	}

	private readonly string _rawArguments = string.Empty;

	/// <summary>
	/// The command line as one raw, pre-escaped string, or an empty string when no arguments are set.
	/// </summary>
	/// <remarks>
	/// The value is passed to the operating system as-is, so the caller escapes it. A <see langword="null"/> value
	/// is treated as an empty string. Prefer <see cref="ArgumentList"/> when the arguments need escaping;
	/// the runner rejects a request that sets both <see cref="RawArguments"/> and <see cref="ArgumentList"/>.
	/// </remarks>
	public string RawArguments
	{
		get => _rawArguments;
		init => _rawArguments = value ?? string.Empty;
	}

	private readonly IReadOnlyList<string> _argumentList = s_emptyArgumentList;

	/// <summary>The individual command-line arguments, or an empty collection when none are set.</summary>
	/// <exception cref="ArgumentException">The collection contains a <see langword="null"/> entry.</exception>
	/// <remarks>
	/// The runtime escapes each entry for the platform, so prefer this property over <see cref="RawArguments"/>.
	/// The collection is copied when the request is constructed, and a <see langword="null"/> collection is treated
	/// as empty.
	/// </remarks>
	public IReadOnlyList<string> ArgumentList
	{
		get => _argumentList;
		init
		{
			if (value is null || value.Count == 0)
			{
				_argumentList = s_emptyArgumentList;
				return;
			}

			string[] arguments = [.. value];

			foreach (string argument in arguments)
			{
				if (argument is null)
					throw new ArgumentException("The argument list must not contain null entries.", nameof(ArgumentList));
			}

			_argumentList = Array.AsReadOnly(arguments);
		}
	}

	/// <summary>
	/// The working directory for the process, or <see langword="null"/> to inherit the caller's directory.
	/// </summary>
	/// <remarks>
	/// On Windows, a shell-launched request uses
	/// the directory to locate the target, matching <see cref="System.Diagnostics.ProcessStartInfo.WorkingDirectory"/>;
	/// on other systems the operating system resolves a shell target itself. A directly launched process starts
	/// in this directory when it is set.
	/// </remarks>
	public string? WorkingDirectory { get; init; }

	private readonly IReadOnlyDictionary<string, string> _environmentVariables = s_emptyEnvironment;

	/// <summary>
	/// The environment variables to add or replace for the process, or an empty collection when none are requested.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The collection is copied into a case-sensitive snapshot when the request is constructed,
	/// and a <see langword="null"/> collection is treated as empty. The launcher copies these entries
	/// to the process start information; variables not listed here keep the environment inherited from the caller.
	/// </para>
	/// <para>
	/// An entry replaces an inherited variable case-insensitively on Windows and case-sensitively on other systems,
	/// where a differently cased name adds a second variable. Environment overrides cannot be combined
	/// with shell execution.
	/// </para>
	/// </remarks>
	public IReadOnlyDictionary<string, string> EnvironmentVariables
	{
		get => _environmentVariables;
		init => _environmentVariables = value is null || value.Count == 0 ? s_emptyEnvironment : value.ToFrozenDictionary();
	}

	/// <summary>Whether the executable, file, or shell target is launched through the operating system shell.</summary>
	/// <remarks>
	/// <para>
	/// The "shell" is the operating system's shell launcher (file associations on Windows, the platform opener
	/// on other systems), not a command interpreter. Use it when the operating system must resolve the target,
	/// such as a batch file or a document, or when the launch must honor the target's own shell behavior.
	/// A shell launch can raise the elevation prompt of a target that requests it, which a direct launch cannot.
	/// </para>
	/// <para>
	/// A shell-launched request cannot redirect standard output
	/// or error and cannot override environment variables, and it resolves <see cref="WorkingDirectory"/> as described
	/// on that property; the runner rejects those combinations. A shell launch can complete without returning
	/// a process handle, in which case the run reports <see cref="ProcessRunOutcome.NoProcessHandle"/>
	/// and cannot observe an exit. Because a shell launch cannot produce
	/// the handle <see cref="IProcessLauncher.Start"/> requires, that member rejects a shell request outright;
	/// only <see cref="IProcessRunner.Run"/> and <see cref="IProcessRunner.RunAsync"/> accept one.
	/// </para>
	/// </remarks>
	public bool UseShellExecute { get; init; }

	/// <summary>Whether the process is started without a console window when it is a console application.</summary>
	/// <remarks>
	/// The setting has no effect when <see cref="UseShellExecute"/> is <see langword="true"/>, and it is ignored
	/// on platforms that do not create console windows. On Windows it gates the graceful stop of a console process: a process with
	/// a visible console window gets no Ctrl+C, because closing that window ends a host that has no console, so set it to
	/// <see langword="true"/> when the host relies on <see cref="StopGracePeriod"/>. A console that a terminal application hosts may
	/// not look visible to that check.
	/// </remarks>
	public bool CreateNoWindow { get; init; }

	/// <summary>
	/// Whether standard output is redirected so it can be read from the process handle or included in a run result.
	/// </summary>
	public bool RedirectStandardOutput { get; init; }

	/// <summary>
	/// Whether standard error is redirected so it can be read from the process handle or included in a run result.
	/// </summary>
	public bool RedirectStandardError { get; init; }

	/// <summary>
	/// The encoding that decodes captured standard output, or <see langword="null"/> for the runtime default.
	/// </summary>
	/// <remarks>
	/// The property requires <see cref="RedirectStandardOutput"/>; the runner rejects a request that sets the encoding
	/// without the redirection. When <see langword="null"/>, the runtime's default for redirected output applies
	/// (the console output code page on Windows, UTF-8 on other systems), so set the encoding explicitly when a tool
	/// emits text in another encoding.
	/// </remarks>
	public Encoding? StandardOutputEncoding { get; init; }

	/// <summary>
	/// The encoding that decodes captured standard error, or <see langword="null"/> for the runtime default.
	/// </summary>
	/// <remarks>
	/// The property requires <see cref="RedirectStandardError"/>; the runner rejects a request that sets the encoding
	/// without the redirection. When <see langword="null"/>, the runtime's default for redirected output applies
	/// (the console output code page on Windows, UTF-8 on other systems), so set the encoding explicitly when a tool
	/// emits text in another encoding.
	/// </remarks>
	public Encoding? StandardErrorEncoding { get; init; }

	/// <summary>Whether the standard input of the process is closed when the process starts.</summary>
	/// <remarks>
	/// <para>
	/// A process that does not redirect its input inherits the input of the host, so a child that reads its input waits
	/// for the user, and a run without a timeout never ends unless its token is canceled. With this option the child
	/// reads the end of its input at once. A request that sets neither this option nor <see cref="StandardInput"/>
	/// inherits the input as before.
	/// </para>
	/// <para>
	/// The runner rejects the option together with <see cref="UseShellExecute"/>, because a shell launch
	/// cannot redirect the input.
	/// </para>
	/// </remarks>
	public bool CloseStandardInput { get; init; }

	/// <summary>
	/// The text written to the standard input of the process when it starts, or <see langword="null"/> to leave
	/// the input alone.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The text is sent as UTF-8 without a byte-order mark, and the input is closed after it, so a child that reads
	/// its input to the end sees the end after the text. A child that exits before it reads the text does not fail
	/// the run.
	/// </para>
	/// <para>
	/// The runner rejects the member together with <see cref="UseShellExecute"/>, because a shell launch
	/// cannot redirect the input.
	/// </para>
	/// </remarks>
	public string? StandardInput { get; init; }

	/// <summary>
	/// Receives each line the process writes to standard output while the process runs,
	/// or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The callback runs on a thread-pool thread, one line at a time and in order, without the line terminator.
	/// A line longer than 65,536 characters arrives in pieces, and the text after the last terminator
	/// arrives when the stream closes. The callback returns promptly, because the pipe is drained on the thread
	/// that calls it. An exception that the callback throws ends the callbacks for this stream and does not stop
	/// the run.
	/// </para>
	/// <para>
	/// The member requires <see cref="RedirectStandardOutput"/>,
	/// and the capture of the run is unchanged: the result still holds the output
	/// up to the bound of <see cref="ProcessRunnerOptions.MaxCapturedCharactersPerStream"/>, while the callback sees
	/// every line.
	/// </para>
	/// </remarks>
	public Action<string>? StandardOutputLineReceived { get; init; }

	/// <summary>
	/// Receives each line the process writes to standard error while the process runs,
	/// or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// The member behaves as <see cref="StandardOutputLineReceived"/> does for standard error,
	/// and it requires <see cref="RedirectStandardError"/>.
	/// </remarks>
	public Action<string>? StandardErrorLineReceived { get; init; }

	private readonly TimeSpan? _stopGracePeriod;

	/// <summary>
	/// The time a canceled or timed-out process gets to exit on its own after the stop request for this run,
	/// or <see langword="null"/> for the runner's setting.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is negative or it is longer than <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// The member overrides <see cref="ProcessRunnerOptions.StopGracePeriod"/>, which documents the default and
	/// the zero value, for <see cref="IProcessRunner.Run"/> and <see cref="IProcessRunner.RunAsync"/>.
	/// A handle from <see cref="IProcessLauncher.Start"/> is driven by the caller, so the member has no effect there.
	/// </remarks>
	public TimeSpan? StopGracePeriod
	{
		get => _stopGracePeriod;
		init => _stopGracePeriod = value is { } period ? ProcessRunnerOptions.ValidateGracePeriod(period, nameof(StopGracePeriod)) : null;
	}

	private readonly TimeSpan? _killConfirmationGracePeriod;

	/// <summary>
	/// The time to wait for a terminated process to exit for this run,
	/// or <see langword="null"/> for the runner's setting.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is negative or it is longer than <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// The member overrides <see cref="ProcessRunnerOptions.KillConfirmationGracePeriod"/>
	/// for <see cref="IProcessRunner.Run"/> and <see cref="IProcessRunner.RunAsync"/>, so one runner serves
	/// a fast linter and a slow compiler. A handle from <see cref="IProcessLauncher.Start"/> is driven by the caller,
	/// so the member has no effect there.
	/// </remarks>
	public TimeSpan? KillConfirmationGracePeriod
	{
		get => _killConfirmationGracePeriod;
		init =>
			_killConfirmationGracePeriod = value is { } period ? ProcessRunnerOptions.ValidateGracePeriod(period, nameof(KillConfirmationGracePeriod)) : null;
	}

	private readonly TimeSpan? _outputDrainGracePeriod;

	/// <summary>
	/// The time to wait for the redirected pipes to close for this run,
	/// or <see langword="null"/> for the runner's setting.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is negative or it is longer than <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// The member overrides <see cref="ProcessRunnerOptions.OutputDrainGracePeriod"/>
	/// for <see cref="IProcessRunner.Run"/> and <see cref="IProcessRunner.RunAsync"/>.
	/// A handle from <see cref="IProcessLauncher.Start"/> is driven by the caller, so the member has no effect there.
	/// </remarks>
	public TimeSpan? OutputDrainGracePeriod
	{
		get => _outputDrainGracePeriod;
		init =>
			_outputDrainGracePeriod = value is { } period ? ProcessRunnerOptions.ValidateGracePeriod(period, nameof(OutputDrainGracePeriod)) : null;
	}

	private readonly TimeSpan? _timeout;

	/// <summary>
	/// The maximum time <see cref="IProcessRunner.Run"/> and <see cref="IProcessRunner.RunAsync"/>
	/// wait for the process before termination is attempted, or <see langword="null"/> to wait indefinitely.
	/// <see cref="Timeout.InfiniteTimeSpan"/> is also accepted and means the same as <see langword="null"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is negative and not <see cref="Timeout.InfiniteTimeSpan"/>, or it is longer
	/// than <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The timeout applies to <see cref="IProcessRunner.Run"/> and <see cref="IProcessRunner.RunAsync"/>;
	/// a handle obtained from <see cref="IProcessLauncher.Start"/> is driven by the caller.
	/// After the timeout elapsed the runner asks the process to stop and waits up to the stop grace period, terminates it if it
	/// did not exit, and then confirms the exit and drains the output, so a call can last up to the timeout plus the stop,
	/// kill-confirmation and output-drain grace periods and the time of the stop request itself. That is about a tenth of a
	/// second on Windows for each request ahead of it, up to one second in a host whose Ctrl+C is disabled, and the listings of the
	/// processes on macOS;
	/// see <see cref="ProcessRunnerOptions"/>.
	/// </para>
	/// <para>
	/// A timeout shorter than one millisecond, including <see cref="TimeSpan.Zero"/>,
	/// is observed with a single non-blocking check: an already-exited process completes the run, and a running process
	/// is terminated instead of waited for.
	/// </para>
	/// </remarks>
	public TimeSpan? Timeout
	{
		get => _timeout;
		init
		{
			if (
				value is { } timeout
				&& timeout != System.Threading.Timeout.InfiniteTimeSpan
				&& (timeout < TimeSpan.Zero || timeout.TotalMilliseconds > int.MaxValue)
			)
			{
				throw new ArgumentOutOfRangeException(nameof(Timeout), value, "The timeout must be non-negative, Timeout.InfiniteTimeSpan, or null.");
			}

			_timeout = value;
		}
	}

	/// <summary>Determines whether the other request describes the same process launch.</summary>
	/// <param name="other">The request to compare with.</param>
	/// <returns><see langword="true"/> when the requests are equal; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The copied collections compare structurally, and the output encodings compare by code page and decoder fallback.
	/// </remarks>
	public bool Equals(ProcessRunRequest? other)
	{
		if (ReferenceEquals(this, other))
			return true;

		if (
			other is null
			|| _fileName != other._fileName
			|| _rawArguments != other._rawArguments
			|| WorkingDirectory != other.WorkingDirectory
			|| UseShellExecute != other.UseShellExecute
			|| CreateNoWindow != other.CreateNoWindow
			|| RedirectStandardOutput != other.RedirectStandardOutput
			|| RedirectStandardError != other.RedirectStandardError
			|| !EncodingsEqual(StandardOutputEncoding, other.StandardOutputEncoding)
			|| !EncodingsEqual(StandardErrorEncoding, other.StandardErrorEncoding)
			|| _timeout != other._timeout
			|| CloseStandardInput != other.CloseStandardInput
			|| StandardInput != other.StandardInput
			|| StandardOutputLineReceived != other.StandardOutputLineReceived
			|| StandardErrorLineReceived != other.StandardErrorLineReceived
			|| _stopGracePeriod != other._stopGracePeriod
			|| _killConfirmationGracePeriod != other._killConfirmationGracePeriod
			|| _outputDrainGracePeriod != other._outputDrainGracePeriod
			|| _argumentList.Count != other._argumentList.Count
			|| _environmentVariables.Count != other._environmentVariables.Count
		)
		{
			return false;
		}

		for (int i = 0; i < _argumentList.Count; i++)
		{
			if (_argumentList[i] != other._argumentList[i])
				return false;
		}

		foreach ((string name, string value) in _environmentVariables)
		{
			if (!other._environmentVariables.TryGetValue(name, out string? otherValue) || otherValue != value)
				return false;
		}

		return true;
	}

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		var hash = new HashCode();

		hash.Add(_fileName);
		hash.Add(_rawArguments);
		hash.Add(WorkingDirectory);
		hash.Add(UseShellExecute);
		hash.Add(CreateNoWindow);
		hash.Add(RedirectStandardOutput);
		hash.Add(RedirectStandardError);
		hash.Add(GetEncodingHashCode(StandardOutputEncoding));
		hash.Add(GetEncodingHashCode(StandardErrorEncoding));
		hash.Add(_timeout);
		hash.Add(CloseStandardInput);
		hash.Add(StandardInput);
		hash.Add(StandardOutputLineReceived);
		hash.Add(StandardErrorLineReceived);
		hash.Add(_stopGracePeriod);
		hash.Add(_killConfirmationGracePeriod);
		hash.Add(_outputDrainGracePeriod);

		foreach (string argument in _argumentList)
			hash.Add(argument);

		// The environment contributes an order-independent hash so equal dictionaries hash equally.
		int environmentHash = 0;

		foreach ((string name, string value) in _environmentVariables)
			environmentHash += HashCode.Combine(name, value);

		hash.Add(environmentHash);

		return hash.ToHashCode();
	}

	// Two encodings describe the same capture when they decode identically: the same code page with the same
	// decoder fallback. Only the decoder participates - the encoding is used to decode captured output, never to
	// encode - so a cosmetic difference such as byte-order-mark emission does not make two launches different.
	private static bool EncodingsEqual(Encoding? first, Encoding? second)
	{
		if (ReferenceEquals(first, second))
			return true;

		if (first is null || second is null)
			return false;

		return first.CodePage == second.CodePage && Equals(first.DecoderFallback, second.DecoderFallback);
	}

	private static int GetEncodingHashCode(Encoding? encoding) =>
		encoding is null ? 0 : HashCode.Combine(encoding.CodePage, encoding.DecoderFallback);
}

/// <summary>Immutable outcome of a process run.</summary>
/// <remarks>
/// <para>
/// <see cref="Outcome"/> reports how the run ended as one value. <see cref="ExitCode"/> is set when the process exited
/// and the exit was observed; the captured output is set when the corresponding stream was redirected and its capture
/// completed within the output-drain grace period.
/// </para>
/// <para>
/// Exit observation is bounded: when a termination attempt cannot be confirmed, <see cref="ExitCode"/> and the captured
/// output are <see langword="null"/> and the process may still be running. <see cref="ProcessId"/> is reported
/// whenever a process handle was produced, so a host can still act on a process whose exit was not observed.
/// </para>
/// </remarks>
public sealed record ProcessRunResult
{
	/// <summary>
	/// How the run ended. <see cref="ExitCode"/> is <see langword="null"/> whenever the exit was not observed.
	/// </summary>
	public required ProcessRunOutcome Outcome { get; init; }

	/// <summary>
	/// The process exit code when the process exited and the exit was observed, or <see langword="null"/> when the exit
	/// could not be observed after termination was attempted.
	/// </summary>
	/// <remarks>
	/// A confirmed termination after a timeout or cancellation reports the platform-specific termination code,
	/// not the process's own result, unless <see cref="StoppedGracefully"/> is <see langword="true"/>: then the
	/// code is the one the process chose when it ended itself after the stop request.
	/// </remarks>
	public int? ExitCode { get; init; }

	/// <summary>
	/// Whether a cancellation or a timeout asked the process to stop and the process exited on its own within the stop grace
	/// period,
	/// so it was not terminated.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The flag is <see langword="false"/> for a process that ran to completion, and for a canceled or timed-out run
	/// that terminated the process: the stop grace period was zero, the request could not be delivered, or the process
	/// ignored it until the period ended.
	/// </para>
	/// <para>
	/// The runner ends the descendants that the process leaves behind. On Windows that is the whole tree. On Linux and macOS it is
	/// the descendants that existed when the stop was requested, so a child that the process forks later and leaves behind is
	/// not seen, and that end is untested there.
	/// A zero <see cref="ProcessRunnerOptions.StopGracePeriod"/> ends the tree at once instead.
	/// </para>
	/// </remarks>
	public bool StoppedGracefully { get; init; }

	/// <summary>
	/// The operating-system process identifier of the launched process, or <see langword="null"/> when no process
	/// handle was produced.
	/// </summary>
	/// <remarks>
	/// The identifier is reported even when the exit could not be observed, so a host can log or act on a process
	/// that may still be running.
	/// </remarks>
	public int? ProcessId { get; init; }

	/// <summary>
	/// The exception that stopped the process from starting, or <see langword="null"/> when the process started.
	/// </summary>
	/// <remarks>
	/// The value is set when <see cref="Outcome"/> is <see cref="ProcessRunOutcome.StartFailed"/>.
	/// </remarks>
	public Exception? Exception { get; init; }

	/// <summary>Whether the process ran to completion and reported a zero exit code.</summary>
	/// <remarks>
	/// The convenience is equivalent to <c>Outcome == ProcessRunOutcome.Exited &amp;&amp; ExitCode == 0</c>;
	/// it is <see langword="false"/> for every other outcome, including an exit whose code could not be observed.
	/// </remarks>
	public bool Succeeded => Outcome == ProcessRunOutcome.Exited && ExitCode == 0;

	/// <summary>The captured standard output, or <see langword="null"/> when the output is unavailable.</summary>
	/// <remarks>
	/// The output is unavailable when standard output was not redirected, when the exit
	/// could not be observed, or when a descendant kept the redirected pipe open beyond the output-drain grace period.
	/// It is also unavailable when its capture failed, for example because the pipe
	/// failed while it was read or the configured encoding rejected a captured byte sequence.
	/// The text holds at most <see cref="ProcessRunnerOptions.MaxCapturedCharactersPerStream"/> characters
	/// unless the bound is removed, and <see cref="StandardOutputTruncated"/> reports whether output beyond the bound
	/// was discarded.
	/// </remarks>
	public string? StandardOutput { get; init; }

	/// <summary>Whether the captured standard output was truncated at the capture bound.</summary>
	/// <remarks>
	/// The flag is <see langword="true"/> only when <see cref="StandardOutput"/> is reported and output
	/// beyond <see cref="ProcessRunnerOptions.MaxCapturedCharactersPerStream"/> was discarded; the reported text
	/// then holds at most the bound, and output of exactly the bound length is not truncated.
	/// </remarks>
	public bool StandardOutputTruncated { get; init; }

	/// <summary>The captured standard error, or <see langword="null"/> when the error output is unavailable.</summary>
	/// <remarks>
	/// The error output is unavailable under the conditions
	/// listed for <see cref="StandardOutput"/>, with standard error in place of standard output. The bound on the text
	/// is the same, and <see cref="StandardErrorTruncated"/> reports whether output beyond it was discarded.
	/// </remarks>
	public string? StandardError { get; init; }

	/// <summary>Whether the captured standard error was truncated at the capture bound.</summary>
	/// <remarks>
	/// See <see cref="StandardOutputTruncated"/>; the flag describes the error stream the same way.
	/// </remarks>
	public bool StandardErrorTruncated { get; init; }

	/// <summary>Returns a compact summary of the outcome without materializing the captured output.</summary>
	/// <returns>The summary text.</returns>
	/// <remarks>
	/// The captured streams are described by their length instead of their content, so a result that holds a large
	/// output can be logged or inspected without copying the text.
	/// </remarks>
	public override string ToString() =>
		$"ProcessRunResult {{ Outcome = {Outcome}, ExitCode = {DescribeNullableInt(ExitCode)}, StoppedGracefully = {StoppedGracefully}, ProcessId = {DescribeNullableInt(ProcessId)}, StandardOutput = {DescribeCapture(StandardOutput, StandardOutputTruncated)}, StandardError = {DescribeCapture(StandardError, StandardErrorTruncated)}, Exception = {DescribeException(Exception)} }}";

	private static string DescribeNullableInt(int? value) => value is { } present ? present.ToString(CultureInfo.InvariantCulture) : "null";

	private static string DescribeException(Exception? exception) => exception is null ? "null" : $"{exception.GetType().Name}: {exception.Message}";

	private static string DescribeCapture(string? capture, bool truncated) =>
		capture is null ? "null" : $"<{capture.Length.ToString(CultureInfo.InvariantCulture)} chars{(truncated ? ", truncated" : string.Empty)}>";
}

/// <summary>Describes how a process run ended.</summary>
/// <remarks>
/// The values are mutually exclusive; <see cref="ProcessRunResult"/> carries the outcome as one value
/// instead of correlated flags, so an impossible combination cannot be observed or constructed.
/// The enum can grow, so a host that switches over it keeps a default branch. That branch assumes that the run did
/// not exit normally and reads <see cref="ProcessRunResult.Exception"/> and <see cref="ProcessRunResult.Succeeded"/>.
/// </remarks>
public enum ProcessRunOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>No process handle was produced, so there was nothing to wait for.</summary>
	/// <remarks>
	/// Shell execution can launch the target through the operating system without returning a process;
	/// the target may still have started.
	/// </remarks>
	NoProcessHandle = 1,

	/// <summary>The token was canceled before the run produced a process handle.</summary>
	/// <remarks>
	/// It was already canceled when the run was requested, so nothing was launched, or it was canceled by the time
	/// a launch that returned no handle completed, so the target may still have started.
	/// </remarks>
	CanceledBeforeStart = 2,

	/// <summary>
	/// The process exited and the exit was observed; <see cref="ProcessRunResult.ExitCode"/> reports the exit code.
	/// </summary>
	Exited = 3,

	/// <summary>
	/// The timeout ended the wait; the process was asked to stop and terminated unless it exited within the stop grace
	/// period, and <see cref="ProcessRunResult.StoppedGracefully"/> tells which.
	/// <see cref="ProcessRunResult.ExitCode"/> is <see langword="null"/> when the termination could not be confirmed.
	/// </summary>
	TimedOut = 4,

	/// <summary>
	/// Cancellation ended the wait; the process was asked to stop and terminated unless it exited within
	/// the stop grace period, and <see cref="ProcessRunResult.StoppedGracefully"/> tells which.
	/// <see cref="ProcessRunResult.ExitCode"/> is <see langword="null"/> when the termination could not be confirmed.
	/// </summary>
	Canceled = 5,

	/// <summary>
	/// The operating system refused to start the process, such as when the executable or the working directory
	/// does not exist or access is denied.
	/// </summary>
	/// <remarks>
	/// Nothing was launched, and <see cref="ProcessRunResult.Exception"/> holds
	/// the <see cref="System.ComponentModel.Win32Exception"/>.
	/// </remarks>
	StartFailed = 6,
}
