using System.Diagnostics;

namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Verifies the watchdog guard of Linux and macOS. The start-up arguments are checked on every platform, and the tests
/// that run the watchdog name a helper process as the host, so ending the host leaves the test host alive.
/// </summary>
/// <remarks>
/// The watchdog polls once a second, so the tests that wait for it allow several polls.
/// </remarks>
[TestClass]
public sealed class PosixChildProcessGuardTests
{
	private static readonly TimeSpan s_pollAllowance = TimeSpan.FromSeconds(15);
	private static readonly TimeSpan s_stillRunningWindow = TimeSpan.FromSeconds(3);

	[TestMethod]
	public void Bind_ForANullProcess_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => PosixChildProcessGuard.Instance.Bind(null!));

	[TestMethod]
	public void CreateWatchdogStartInfo_RunsTheScriptInTheShellWithBothProcessIds()
	{
		ProcessStartInfo startInfo = PosixChildProcessGuard.CreateWatchdogStartInfo(hostProcessId: 4321, childProcessId: 8765);

		Assert.AreEqual("/bin/sh", startInfo.FileName);
		Assert.AreSequenceEqual(["-c", PosixChildProcessGuard.WatchdogScript, "sh", "4321", "8765"], [.. startInfo.ArgumentList]);

		Assert.IsFalse(startInfo.UseShellExecute);
		Assert.IsFalse(startInfo.RedirectStandardOutput);
	}

	[TestMethod]
	public void WatchdogScript_HoldsNoCarriageReturn() => Assert.DoesNotContain("\r", PosixChildProcessGuard.WatchdogScript);

	[TestMethod]
	public void WatchdogScript_ClosesTheInheritedStreamsBeforeAnythingElse() =>
		Assert.StartsWith("exec >/dev/null 2>&1 </dev/null\n", PosixChildProcessGuard.WatchdogScript);

	[TestMethod]
	public void WatchdogScript_IgnoresTheSignalsOfATerminalAndOfAProcessGroupBeforeItWaits()
	{
		string script = PosixChildProcessGuard.WatchdogScript;

		int trap = script.IndexOf("trap '' HUP INT TERM QUIT\n", StringComparison.Ordinal);

		Assert.IsGreaterThan(-1, trap, "The signals that end the host must not end the watchdog.");
		Assert.IsLessThan(script.IndexOf("sleep 1", StringComparison.Ordinal), trap);
	}

	[TestMethod]
	public void WatchdogScript_ChecksTheChildByItsStartTimeInTheLoopAndBeforeEndingIt()
	{
		string script = PosixChildProcessGuard.WatchdogScript;

		Assert.Contains("child_start=$(start_time \"$child\")", script);
		Assert.Contains("while kill -0 \"$host\" && child_alive; do", script);
		Assert.Contains("{ child_alive && end_tree \"$child\"; }", script);

		// Only the function that compares the start time asks whether the child ID is alive, so no check of the ID alone remains.
		Assert.HasCount(2, script.Split("kill -0 \"$child\""));
	}

	[TestMethod]
	public void StartTimeFunction_ReadsTheFieldThatFollowsTheLastClosingParenthesisOfTheStatLine()
	{
		string function = PosixChildProcessGuard.StartTimeFunction;

		// The name of a process sits between parentheses and may hold any character, so the fields are counted from the last ") ".
		Assert.Contains("set -- ${stat##*) }", function);
		Assert.Contains("shift 19", function);
		Assert.Contains("ps -o lstart= -p", function);
	}

	[TestMethod]
	public void BuildWatchdogScript_PlacesTheGivenStartTimeFunctionBeforeTheFirstUse()
	{
		const string stub = "start_time() { echo fixed; }";

		string script = PosixChildProcessGuard.BuildWatchdogScript(stub);

		Assert.IsGreaterThan(-1, script.IndexOf(stub, StringComparison.Ordinal));
		Assert.IsLessThan(script.IndexOf("child_start=", StringComparison.Ordinal), script.IndexOf(stub, StringComparison.Ordinal));
		Assert.AreEqual(PosixChildProcessGuard.WatchdogScript, PosixChildProcessGuard.BuildWatchdogScript(PosixChildProcessGuard.StartTimeFunction));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void StartTimeFunction_OfALiveProcess_IsStableAndDiffersFromAProcessStartedLater()
	{
		using Process first = StartShell("sleep 60");

		// The start time has the resolution of a clock tick on Linux and of a second on macOS.
		Thread.Sleep(1_200);

		using Process second = StartShell("sleep 60");

		try
		{
			string[] times = RunStartTimeFunction(first.Id, first.Id, second.Id);

			Assert.IsNotEmpty(times[0]);
			Assert.AreEqual(times[0], times[1], "The start time of one process must not change between lookups.");
			Assert.AreNotEqual(times[0], times[2], "Two processes started a second apart must not share a start time.");
		}
		finally
		{
			KillQuietly(first);
			KillQuietly(second);
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void StartTimeFunction_OfAProcessThatIsGone_PrintsNothing()
	{
		using Process exited = StartShell("exit 0");

		Assert.IsTrue(exited.WaitForExit(30_000), "The short child must exit.");

		Assert.AreEqual(string.Empty, RunStartTimeFunction(exited.Id)[0]);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void Bind_ChildWhoseStartTimeChanges_IsLeftRunningAfterTheHostEnds()
	{
		using Process host = StartShell("sleep 60");
		using Process child = StartShell("sleep 60");

		string stateFile = Path.Combine(Path.GetTempPath(), $"watchdog-start-time-{Guid.NewGuid():N}");

		File.WriteAllText(stateFile, "first");

		try
		{
			// The stub reads the start time from a file, so changing the file plays the process ID being reused by another process.
			string script = PosixChildProcessGuard.BuildWatchdogScript($"start_time() {{ cat '{stateFile}'; }}");

			Assert.AreSame(ChildProcessBindResult.Bound, PosixChildProcessGuard.Bind(child, host.Id, script));

			Thread.Sleep(1_500);
			File.WriteAllText(stateFile, "second");
			Thread.Sleep(2_500);

			host.Kill();
			host.WaitForExit();

			Assert.IsFalse(
				child.WaitForExit((int)s_stillRunningWindow.TotalMilliseconds),
				"A process that reuses the ID of the child must not be ended."
			);
		}
		finally
		{
			KillQuietly(host);
			KillQuietly(child);

			File.Delete(stateFile);
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[Timeout(90_000, CooperativeCancellation = true)]
	public void Watchdog_SurvivesTheSignalsOfATerminalAndOfAProcessGroup_AndStillEndsTheChild()
	{
		using Process host = StartShell("sleep 60");
		using Process child = StartShell("sleep 60");

		using var watchdog = Process.Start(PosixChildProcessGuard.CreateWatchdogStartInfo(host.Id, child.Id));

		Assert.IsNotNull(watchdog);

		try
		{
			foreach (string signal in new[] { "HUP", "INT", "TERM", "QUIT" })
			{
				Assert.AreEqual(0, RunShell($"kill -{signal} {watchdog.Id}"));
				Assert.IsFalse(watchdog.WaitForExit(1_000), $"The watchdog must ignore SIG{signal}.");
			}

			host.Kill();
			host.WaitForExit();

			Assert.IsTrue(child.WaitForExit((int)s_pollAllowance.TotalMilliseconds), "The watchdog must end the child after the host is gone.");
		}
		finally
		{
			KillQuietly(host);
			KillQuietly(child);
			KillQuietly(watchdog);
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Bind_OnWindows_GuardsNothingAndStartsNothing()
	{
		using var current = Process.GetCurrentProcess();
		Assert.AreSame(ChildProcessBindResult.NotGuarded, PosixChildProcessGuard.Instance.Bind(current));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void Bind_ForAnExitedProcess_ReportsAFailure()
	{
		using Process exited = StartShell("exit 0");

		Assert.IsTrue(exited.WaitForExit(30_000), "The short child must exit.");

		ChildProcessBindResult result = PosixChildProcessGuard.Instance.Bind(exited);

		Assert.AreEqual(ChildProcessBindOutcome.Failed, result.Outcome);
		Assert.IsNotNull(result.FailureReason);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void Bind_ChildOfAHostThatEnds_IsEndedByTheWatchdog()
	{
		using Process host = StartShell("sleep 60");
		using Process child = StartShell("sleep 60");

		try
		{
			Assert.AreSame(ChildProcessBindResult.Bound, PosixChildProcessGuard.Bind(child, host.Id));

			host.Kill();
			host.WaitForExit();

			Assert.IsTrue(child.WaitForExit((int)s_pollAllowance.TotalMilliseconds), "The watchdog must end the child after the host is gone.");
		}
		finally
		{
			KillQuietly(host);
			KillQuietly(child);
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void Bind_ChildOfAHostThatIsStillRunning_IsLeftRunning()
	{
		using Process host = StartShell("sleep 60");
		using Process child = StartShell("sleep 60");

		try
		{
			Assert.AreSame(ChildProcessBindResult.Bound, PosixChildProcessGuard.Bind(child, host.Id));
			Assert.IsFalse(child.WaitForExit((int)s_stillRunningWindow.TotalMilliseconds), "The watchdog must not end a child while its host lives.");
		}
		finally
		{
			KillQuietly(host);
			KillQuietly(child);
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[Timeout(90_000, CooperativeCancellation = true)]
	public void Bind_DescendantsOfTheChild_AreEndedWithIt()
	{
		using Process host = StartShell("sleep 60");
		using Process child = StartShell("sleep 60 & wait");

		int descendantId = 0;

		try
		{
			descendantId = WaitForChildProcessId(child.Id);

			Assert.AreSame(ChildProcessBindResult.Bound, PosixChildProcessGuard.Bind(child, host.Id));

			host.Kill();
			host.WaitForExit();

			Assert.IsTrue(child.WaitForExit((int)s_pollAllowance.TotalMilliseconds), "The watchdog must end the child after the host is gone.");
			Assert.IsTrue(WaitUntilEnded(descendantId, s_pollAllowance), "The watchdog must end the descendant of the child.");
		}
		finally
		{
			KillQuietly(host);
			KillQuietly(child);

			if (descendantId != 0)
				RunShell($"kill -KILL {descendantId}");
		}
	}

	private static Process StartShell(string script)
	{
		return Process.Start(
				new ProcessStartInfo
				{
					FileName = "/bin/sh",
					ArgumentList = { "-c", script },
					UseShellExecute = false,
				}
			) ?? throw new InvalidOperationException("The helper process could not be started.");
	}

	// Runs the function of the watchdog that reads a start time for each of the process IDs and returns what it printed for each.
	private static string[] RunStartTimeFunction(params int[] processIds)
	{
		// Each call prints one line, which is empty for a process that is gone.
		string calls = string.Join("; ", processIds.Select(id => $"echo \"$(start_time {id})\""));

		using Process shell = Process.Start(
			new ProcessStartInfo
			{
				FileName = "/bin/sh",
				ArgumentList = { "-c", $"{PosixChildProcessGuard.StartTimeFunction}\n{calls}" },
				UseShellExecute = false,
				RedirectStandardOutput = true,
			}
		)!;

		string output = shell.StandardOutput.ReadToEnd();

		shell.WaitForExit();

		string[] lines = output.Split('\n');

		return [.. processIds.Select((_, index) => index < lines.Length ? lines[index].Trim() : string.Empty)];
	}

	private static int RunShell(string script)
	{
		using Process shell = StartShell(script);

		shell.WaitForExit();

		return shell.ExitCode;
	}

	// The shell forks the sleep a moment after it starts, so the descendant is polled for.
	private static int WaitForChildProcessId(int parentId)
	{
		DateTime deadline = DateTime.UtcNow + s_pollAllowance;

		while (DateTime.UtcNow < deadline)
		{
			using Process lookup = Process.Start(
				new ProcessStartInfo
				{
					FileName = "/bin/sh",
					ArgumentList = { "-c", $"pgrep -P {parentId} | head -n 1" },
					UseShellExecute = false,
					RedirectStandardOutput = true,
				}
			)!;

			string output = lookup.StandardOutput.ReadToEnd().Trim();

			lookup.WaitForExit();

			if (int.TryParse(output, out int descendantId))
				return descendantId;

			Thread.Sleep(100);
		}

		throw new TimeoutException("The shell never started its descendant.");
	}

	private static bool WaitUntilEnded(int processId, TimeSpan allowance)
	{
		DateTime deadline = DateTime.UtcNow + allowance;

		while (DateTime.UtcNow < deadline)
		{
			if (RunShell($"kill -0 {processId}") != 0)
				return true;

			Thread.Sleep(100);
		}

		return false;
	}

	private static void KillQuietly(Process process)
	{
		try
		{
			if (!process.HasExited)
				process.Kill(entireProcessTree: true);
		}
		catch (InvalidOperationException)
		{
			// The process ended between the check and the kill.
		}
	}
}
