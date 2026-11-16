using System.Diagnostics;
using System.Text;
using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Starts a language-server process from <see cref="LanguageServerLaunchOptions"/> and binds it to the lifetime guard.
/// </summary>
/// <remarks>
/// The stdio transport and the TCP transport that starts its server launch the same way, so a setting of the launch
/// options means the same for both.
/// </remarks>
internal static class ServerProcessLauncher
{
	/// <summary>
	/// Starts the server with its standard input, output and error redirected, and binds it to the lifetime guard.
	/// </summary>
	/// <param name="serverExecutablePath">The language-server executable path.</param>
	/// <param name="options">The launch settings.</param>
	/// <param name="logger">The logger that records a binding the guard could not make.</param>
	/// <returns>The running process, which the caller owns.</returns>
	/// <exception cref="InvalidOperationException">The process could not be started.</exception>
	/// <exception cref="System.ComponentModel.Win32Exception">
	/// The operating system could not launch the executable, for example because it does not exist or the working
	/// directory does not exist.
	/// </exception>
	/// <remarks>
	/// A failure while launching, or a guard that throws, ends the process and releases
	/// it before the exception propagates.
	/// </remarks>
	internal static Process Start(string serverExecutablePath, LanguageServerLaunchOptions options, ILogger logger)
	{
		var startInfo = new ProcessStartInfo
		{
			FileName = serverExecutablePath,
			WorkingDirectory = ResolveWorkingDirectory(serverExecutablePath, options),
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardErrorEncoding = Encoding.UTF8,
		};

		for (int i = 0; i < options.ServerArguments.Count; i++)
			startInfo.ArgumentList.Add(options.ServerArguments[i]);

		foreach ((string variableName, string variableValue) in options.EnvironmentVariables)
			startInfo.Environment[variableName] = variableValue;

		IChildProcessLifetimeGuard guard = options.ChildProcessLifetimeGuardFactory?.Invoke() ?? PlatformChildProcessGuard.Instance;

		var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };

		try
		{
			if (!process.Start())
				throw new InvalidOperationException($"The language server process '{serverExecutablePath}' could not be started.");
		}
		catch
		{
			process.Dispose();
			throw;
		}

		try
		{
			LogBinding(logger, guard.Bind(process));
		}
		catch
		{
			// The guard contract is that Bind never throws, but a custom guard can violate it. Terminate the freshly
			// spawned child (a raw disposal does not) and release its redirected streams instead of stranding an unguarded
			// process, then surface the guard failure.
			Kill(process);
			throw;
		}

		return process;
	}

	/// <summary>Ends a process the caller started and still owns, then releases it.</summary>
	/// <param name="process">The process to end.</param>
	/// <remarks>
	/// A process that is already gone, or that cannot be ended, is released all the same.
	/// </remarks>
	internal static void Kill(Process process)
	{
		try
		{
			if (!process.HasExited)
				process.Kill(entireProcessTree: true);
		}
		catch (Exception)
		{
			// The process may already be gone, and the failure the caller is about to rethrow is the one to report; the process is still released.
		}

		try
		{
			process.Dispose();
		}
		catch (Exception)
		{
			// A process that fails to dispose leaves nothing to act on.
		}
	}

	/// <summary>
	/// Logs a failed binding at the debug level, because a process without a guard still runs and is torn
	/// down by the shutdown handshake.
	/// </summary>
	private static void LogBinding(ILogger logger, ChildProcessBindResult binding)
	{
		if (binding.Outcome != ChildProcessBindOutcome.Failed)
			return;

		logger.LogDebug(
			binding.Exception,
			"The child-process lifetime guard did not bind the language-server process ({FailureReason}); the language server will rely on graceful shutdown.",
			binding.FailureReason
		);
	}

	/// <summary>
	/// Resolves the working directory of one launch: the configured directory, or the directory of the executable.
	/// </summary>
	/// <returns>
	/// The working directory; the process current directory when the executable path has no directory part.
	/// </returns>
	private static string ResolveWorkingDirectory(string serverExecutablePath, LanguageServerLaunchOptions options)
	{
		if (options.ServerWorkingDirectory is { } configured)
			return configured;

		string? executableDirectory = Path.GetDirectoryName(serverExecutablePath);
		return string.IsNullOrEmpty(executableDirectory) ? Environment.CurrentDirectory : executableDirectory;
	}
}
