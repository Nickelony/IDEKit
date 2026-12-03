using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using Nickelony.Toolkit.Subprocess.Windows;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Builds a <see cref="ProcessStartInfo"/> from a <see cref="ProcessRunRequest"/> and starts the process.
/// </summary>
internal sealed class ProcessHandleFactory : IProcessHandleFactory
{
	private static readonly UTF8Encoding s_standardInputEncoding = new(encoderShouldEmitUTF8Identifier: false);

	public IProcessHandle? Create(ProcessRunRequest request, ProcessRunnerOptions options, out IDisposable? descendantScope)
	{
		descendantScope = null;

		bool redirectStandardInput = request.CloseStandardInput || request.StandardInput is not null;

		var startInfo = new ProcessStartInfo
		{
			FileName = request.FileName,
			Arguments = request.RawArguments,
			WorkingDirectory = request.WorkingDirectory,
			UseShellExecute = request.UseShellExecute,
			CreateNoWindow = request.CreateNoWindow,
			RedirectStandardOutput = request.RedirectStandardOutput,
			RedirectStandardError = request.RedirectStandardError,
			RedirectStandardInput = redirectStandardInput,
			StandardInputEncoding = request.StandardInput is null ? null : s_standardInputEncoding,
			StandardOutputEncoding = request.StandardOutputEncoding,
			StandardErrorEncoding = request.StandardErrorEncoding,
		};

		foreach ((string name, string value) in request.EnvironmentVariables)
			startInfo.Environment[name] = value;

		foreach (string argument in request.ArgumentList)
			startInfo.ArgumentList.Add(argument);

		Process? process = StartProcess(startInfo);

		if (process is null)
			return null;

		// A handle that cannot be constructed must not leak the Process object or the scope: both are disposed before the
		// construction failure reaches the caller.
		try
		{
			descendantScope = options.KillDescendantsWithRun && OperatingSystem.IsWindows() ? BindDescendantScope(process) : null;

			return new ProcessHandle(
				process,
				redirectStandardOutput: request.RedirectStandardOutput,
				redirectStandardError: request.RedirectStandardError,
				maxCapturedCharactersPerStream: options.MaxCapturedCharactersPerStream,
				redirectStandardInput,
				standardInput: request.StandardInput,
				standardOutputLineReceived: request.StandardOutputLineReceived,
				standardErrorLineReceived: request.StandardErrorLineReceived
			);
		}
		catch
		{
			descendantScope?.Dispose();
			descendantScope = null;
			process.Dispose();

			throw;
		}
	}

	// On Windows a process that starts while a stop request has the host attached to the console of another child would join that
	// console, and with it the Ctrl+C that is meant for the other child, so the start waits for the request.
	private static Process? StartProcess(ProcessStartInfo startInfo)
	{
		// A shell launch gives a console target a console of its own, so it never joins the console of a stop, and it can block on a prompt.
		if (!OperatingSystem.IsWindows() || startInfo.UseShellExecute)
			return Process.Start(startInfo);

		lock (WindowsStopInterop.ConsoleLock)
			return Process.Start(startInfo);
	}

	// The process joins a job that nothing else shares, so the job ends it and every descendant that it starts after the
	// assignment when the scope is disposed. The assignment is best effort: a refusal leaves the run unbound.
	[SupportedOSPlatform("windows")]
	private static KillOnCloseJobObject? BindDescendantScope(Process process)
	{
		var job = new KillOnCloseJobObject();

		if (job.TryAssign(process, out _))
			return job;

		job.Dispose();

		return null;
	}
}
