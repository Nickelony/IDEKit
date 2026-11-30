using System.Diagnostics;
using System.Globalization;
using System.Reflection;

namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Runs the fake host, a process of its own that runs the fake child through the runner and cancels the run, so a test
/// proves a stop request on real processes without sending a Ctrl+C or a signal to the test host.
/// </summary>
/// <remarks>
/// A Windows console control event reaches every process on the console it is sent on, and the test host is on the console
/// of the tool that started it. The fake host is a Windows application with no console, which is the host that sends the
/// event safely, and it has a console of its own only when a test asks for one.
/// </remarks>
internal static class StopHostTestHelpers
{
	// The host starts a runtime for the child, waits for its line and then waits out the stop grace period, so the bound is a few
	// liveness timeouts.
	private static readonly TimeSpan s_runTimeout = TestPolling.DefaultTimeout * 4;

	/// <summary>Runs the fake child in the given mode under the fake host and reads how the run ended.</summary>
	/// <param name="childMode">The mode of the fake child: <c>exit</c> or <c>ignore</c>.</param>
	/// <param name="stopGracePeriod">The stop grace period of the run.</param>
	/// <param name="hostHasConsole">Whether the host owns a console, as a console application does.</param>
	/// <param name="cancellationToken">A token that can cancel the test.</param>
	/// <param name="twice">Whether the host runs the child a second time and reports that run.</param>
	public static async Task<Report> RunAsync(
		string childMode,
		TimeSpan stopGracePeriod,
		bool hostHasConsole,
		CancellationToken cancellationToken,
		bool twice = false
	)
	{
		string hostAssemblyPath = AssemblyPath("FakeHostAssemblyPath");
		string childAssemblyPath = AssemblyPath("FakeChildAssemblyPath");

		var start = new ProcessStartInfo
		{
			// Only the application of the host has no console: the dotnet launcher is a console program.
			FileName = OperatingSystem.IsWindows() ? Path.ChangeExtension(hostAssemblyPath, ".exe") : "dotnet",
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};

		if (!OperatingSystem.IsWindows())
			start.ArgumentList.Add(hostAssemblyPath);

		start.ArgumentList.Add(childAssemblyPath);
		start.ArgumentList.Add(childMode);
		start.ArgumentList.Add(stopGracePeriod.TotalMilliseconds.ToString(CultureInfo.InvariantCulture));

		if (twice)
			start.ArgumentList.Add("--twice");

		if (hostHasConsole)
			start.ArgumentList.Add("--console");

		using Process host = Process.Start(start) ?? throw new InvalidOperationException("The fake host did not start.");

		try
		{
			Task<string> standardOutput = host.StandardOutput.ReadToEndAsync(cancellationToken);
			Task<string> standardError = host.StandardError.ReadToEndAsync(cancellationToken);

			await host.WaitForExitAsync(cancellationToken).WaitAsync(s_runTimeout, cancellationToken);

			string line = (await standardOutput).Trim();

			return line.Length > 0
				? Parse(line)
				: throw new AssertFailedException($"The fake host reported nothing and exited with code {host.ExitCode}: {await standardError}");
		}
		finally
		{
			if (!host.HasExited)
				host.Kill(entireProcessTree: true);
		}
	}

	private static Report Parse(string line)
	{
		// The output is the last word, because it holds the lines of the child joined without a space.
		Dictionary<string, string> words = line.Split(' ')
			.Select(word => word.Split('=', 2))
			.ToDictionary(pair => pair[0], pair => pair.Length > 1 ? pair[1] : string.Empty);

		return new Report(
			words["outcome"],
			bool.Parse(words["stopped"]),
			words["exit"] == "none" ? null : int.Parse(words["exit"], CultureInfo.InvariantCulture),
			words["descendant"],
			words["output"].Split('|', StringSplitOptions.RemoveEmptyEntries)
		);
	}

	private static string AssemblyPath(string key)
	{
		string? assemblyPath = typeof(StopHostTestHelpers)
			.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
			.FirstOrDefault(attribute => attribute.Key == key)
			?.Value;

		return assemblyPath is { Length: > 0 } && File.Exists(assemblyPath)
			? assemblyPath
			: throw new AssertFailedException($"The assembly '{key}' was not found at '{assemblyPath}'; the test-project build must produce it.");
	}

	/// <summary>How the fake host reported that the run ended.</summary>
	/// <param name="Outcome">The name of the <see cref="ProcessRunOutcome"/>.</param>
	/// <param name="StoppedGracefully">The <see cref="ProcessRunResult.StoppedGracefully"/> of the result.</param>
	/// <param name="ExitCode">The exit code of the child, or <see langword="null"/> when the exit was not observed.</param>
	/// <param name="Descendant">What became of the descendant that the child left behind: <c>none</c>, <c>ended</c> or <c>running</c>.</param>
	/// <param name="Output">The lines the child wrote.</param>
	internal sealed record Report(string Outcome, bool StoppedGracefully, int? ExitCode, string Descendant, IReadOnlyList<string> Output);
}
