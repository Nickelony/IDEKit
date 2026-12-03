using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// Runs a desktop command-line tool, such as <c>gsettings</c> or <c>xdg-mime</c>, and returns what it printed.
/// </summary>
internal static class DesktopToolRunner
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	/// <summary>Runs the tool with the arguments and waits for it to end.</summary>
	/// <returns>
	/// The standard output of the tool, trimmed; or <see langword="null"/> when the tool is missing, fails,
	/// or prints nothing.
	/// </returns>
	internal static string? RunForOutput(IProcessRunner runner, string tool, params string[] arguments)
	{
		ProcessRunResult result = Run(runner, tool, arguments);
		return result.Succeeded && result.StandardOutput?.Trim() is { Length: > 0 } output ? output : null;
	}

	/// <summary>Runs the tool with the arguments and waits for it to end.</summary>
	internal static ProcessRunResult Run(IProcessRunner runner, string tool, params string[] arguments)
	{
		return runner.Run(
			new ProcessRunRequest
			{
				FileName = tool,
				ArgumentList = arguments,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true,
				CloseStandardInput = true,
				Timeout = s_timeout,
			}
		);
	}
}
