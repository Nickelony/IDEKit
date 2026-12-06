namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Reads the environment of the login shell of the user, which a host started from the Finder or a desktop launcher
/// does not have.
/// </summary>
/// <remarks>
/// <para>
/// A macOS
/// application opened from the Finder, and a Linux application opened from a desktop launcher, get the bare environment
/// of the session and not the one a terminal has. The <c>PATH</c> then lacks the folders of <c>dotnet</c>, <c>git</c>,
/// <c>node</c> and the language servers a user installed, so the host fails to find a tool
/// that the terminal finds. The reader starts the login shell the way a terminal does, writes its environment to a file
/// and reads it back, and <see cref="LoginShellEnvironmentResult.ApplyToCurrentProcess"/> sets it in the process.
/// </para>
/// <para>
/// The read is a no-op on Windows and in a host started from a terminal (<see cref="IsNeeded"/>), so a host calls
/// it on every platform. The shell runs as a login and interactive shell, which is the only way to run the profile
/// and the rc file, with the markers <c>VSCODE_RESOLVING_ENVIRONMENT</c> and <c>INTELLIJ_ENVIRONMENT_READER</c>
/// set to 1 so a profile that skips what needs a terminal (a multiplexer, a prompt) skips it. Its standard output
/// is discarded and its error stream goes to a file, so a job that the profile leaves running holds no pipe
/// of the read.
/// </para>
/// </remarks>
public sealed class LoginShellEnvironmentReader
{
	private const int MaxQuotedErrorCharacters = 2048;

	private readonly LoginShellEnvironmentOptions _options;
	private readonly IProcessRunner _runner;
	private readonly LoginShellProfile _profile;

	/// <summary>Creates a reader that starts the shell through <see cref="ProcessRunner"/>.</summary>
	/// <param name="options">
	/// The options, or <see langword="null"/> for <see cref="LoginShellEnvironmentOptions.Default"/>.
	/// </param>
	public LoginShellEnvironmentReader(LoginShellEnvironmentOptions? options = null)
		: this(options, new ProcessRunner(), LoginShellProfile.Current) { }

	internal LoginShellEnvironmentReader(LoginShellEnvironmentOptions? options, IProcessRunner runner, LoginShellProfile profile)
	{
		_options = options ?? LoginShellEnvironmentOptions.Default;
		_runner = runner;
		_profile = profile;
	}

	/// <summary>
	/// Whether the host has a login shell to read: it runs on macOS, Linux or FreeBSD, and <c>TERM</c> is not set,
	/// so it was not started from a terminal.
	/// </summary>
	public static bool IsNeeded => LoginShellProfile.Current.IsNeeded;

	/// <summary>Starts the login shell and reads the variables it sets.</summary>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <returns>
	/// The variables and how the read ended; the task does not fault for a shell that fails or does not answer,
	/// and the host keeps its environment.
	/// </returns>
	public async Task<LoginShellEnvironmentResult> ReadAsync(CancellationToken cancellationToken = default)
	{
		if (!_profile.IsNeeded)
			return Result(LoginShellEnvironmentOutcome.NotNeeded);

		string shell = LoginShellLocator.Resolve(_options.ShellPath ?? _profile.GetVariable("SHELL"), _profile.FileExists, _profile.IsMacOS);

		string? environmentFile = null;
		string? errorFile = null;

		try
		{
			environmentFile = Path.GetTempFileName();
			errorFile = Path.GetTempFileName();

			ProcessRunResult run = await _runner.RunAsync(BuildRequest(shell, environmentFile, errorFile), cancellationToken).ConfigureAwait(false);

			return await ConcludeAsync(run, shell, environmentFile, errorFile, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Result(LoginShellEnvironmentOutcome.Canceled, shell);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return Result(LoginShellEnvironmentOutcome.Failed, shell, exception: exception);
		}
		finally
		{
			Delete(environmentFile);
			Delete(errorFile);
		}
	}

	// The shell is started as a login and interactive shell so it runs the profile and the rc file. The script redirects its output before it
	// replaces itself with the shell, and the shell command writes the environment to the file that a variable names, so no quoting reaches it.
	private ProcessRunRequest BuildRequest(string shell, string environmentFile, string errorFile)
	{
		Dictionary<string, string> environment = new(StringComparer.Ordinal)
		{
			[LoginShellEnvironmentParser.EnvironmentFileVariable] = environmentFile,
			[LoginShellEnvironmentParser.ErrorFileVariable] = errorFile,
		};

		foreach (string marker in LoginShellEnvironmentParser.ReadMarkers)
			environment[marker] = "1";

		const string Script =
			$"exec \"$1\" -l -i -c '/usr/bin/env -0 > \"${LoginShellEnvironmentParser.EnvironmentFileVariable}\"' >/dev/null 2>\"${LoginShellEnvironmentParser.ErrorFileVariable}\"";

		return new ProcessRunRequest
		{
			FileName = "/bin/sh",
			ArgumentList = ["-c", Script, "sh", shell],
			EnvironmentVariables = environment,
			CloseStandardInput = true,
			Timeout = _options.Timeout,
		};
	}

	private static async Task<LoginShellEnvironmentResult> ConcludeAsync(
		ProcessRunResult run,
		string shell,
		string environmentFile,
		string errorFile,
		CancellationToken cancellationToken
	)
	{
		switch (run.Outcome)
		{
			case ProcessRunOutcome.Exited when run.ExitCode == 0:
				string text = await File.ReadAllTextAsync(environmentFile, cancellationToken).ConfigureAwait(false);
				Dictionary<string, string> variables = LoginShellEnvironmentParser.Parse(text);

				return variables.Count > 0
					? Result(LoginShellEnvironmentOutcome.Read, shell, variables)
					: Result(LoginShellEnvironmentOutcome.Failed, shell, standardError: await ReadErrorsAsync(errorFile).ConfigureAwait(false));

			case ProcessRunOutcome.TimedOut:
				return Result(LoginShellEnvironmentOutcome.TimedOut, shell, standardError: await ReadErrorsAsync(errorFile).ConfigureAwait(false));

			case ProcessRunOutcome.Canceled
			or ProcessRunOutcome.CanceledBeforeStart:
				return Result(LoginShellEnvironmentOutcome.Canceled, shell);

			default:
				return Result(
					outcome: LoginShellEnvironmentOutcome.Failed,
					shell,
					standardError: await ReadErrorsAsync(errorFile).ConfigureAwait(false),
					exception: run.Exception
				);
		}
	}

	private static LoginShellEnvironmentResult Result(
		LoginShellEnvironmentOutcome outcome,
		string? shell = null,
		Dictionary<string, string>? variables = null,
		string? standardError = null,
		Exception? exception = null
	)
	{
		return new(outcome, Variables: variables ?? [], ShellPath: shell, standardError, exception);
	}

	// The end of the error stream, from the start of a line, since a line cut short could hide that a secret was echoed in it.
	private static async Task<string?> ReadErrorsAsync(string errorFile)
	{
		try
		{
			string text = await File.ReadAllTextAsync(errorFile).ConfigureAwait(false);

			if (text.Length > MaxQuotedErrorCharacters)
			{
				string tail = text[^MaxQuotedErrorCharacters..];
				int firstLine = tail.IndexOf('\n', StringComparison.Ordinal);

				text = firstLine < 0 ? string.Empty : tail[(firstLine + 1)..];
			}

			return text.Length == 0 ? null : text;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The error file only explains a failure, and a read that cannot show it still reports the failure.
			return null;
		}
	}

	private static void Delete(string? path)
	{
		if (path is null)
			return;

		try
		{
			File.Delete(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The temporary folder of the system is cleared in time.
		}
	}
}
