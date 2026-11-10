using System.Diagnostics;

namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Verifies the watchdog guard of Linux and macOS. The start-up arguments are checked on every platform, and the tests that run the watchdog
/// name a helper process as the host, so ending the host leaves the test host alive.
/// </summary>
/// <remarks>The watchdog polls once a second, so the tests that wait for it allow several polls.</remarks>
[TestClass]
public sealed class PosixChildProcessGuardTests
{
	private static readonly TimeSpan s_pollAllowance = TimeSpan.FromSeconds(15);
	private static readonly TimeSpan s_stillRunningWindow = TimeSpan.FromSeconds(3);

	[TestMethod]
	public void Bind_ForANullProcess_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new PosixChildProcessGuard().Bind(null!));

	[TestMethod]
	public void CreateWatchdogStartInfo_RunsTheScriptInTheShellWithBothProcessIds()
	{
		ProcessStartInfo startInfo = PosixChildProcessGuard.CreateWatchdogStartInfo(hostProcessId: 4321, childProcessId: 8765);

		Assert.AreEqual("/bin/sh", startInfo.FileName);
		CollectionAssert.AreEqual(new[] { "-c", PosixChildProcessGuard.WatchdogScript, "sh", "4321", "8765" }, startInfo.ArgumentList.ToArray());

		Assert.IsFalse(startInfo.UseShellExecute);
		Assert.IsFalse(startInfo.RedirectStandardOutput);
	}

	[TestMethod]
	public void WatchdogScript_HoldsNoCarriageReturn() => Assert.DoesNotContain("\r", PosixChildProcessGuard.WatchdogScript);

	[TestMethod]
	public void WatchdogScript_ClosesTheInheritedStreamsBeforeAnythingElse() =>
		Assert.StartsWith("exec >/dev/null 2>&1 </dev/null\n", PosixChildProcessGuard.WatchdogScript);

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Bind_OnWindows_GuardsNothingAndStartsNothing()
	{
		using var current = Process.GetCurrentProcess();
		Assert.AreSame(ChildProcessBindResult.NotGuarded, new PosixChildProcessGuard().Bind(current));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void Bind_ForAnExitedProcess_ReportsAFailure()
	{
		using Process exited = StartShell("exit 0");

		Assert.IsTrue(exited.WaitForExit(30_000), "The short child must exit.");

		ChildProcessBindResult result = new PosixChildProcessGuard().Bind(exited);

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
		return Process.Start(new ProcessStartInfo { FileName = "/bin/sh", ArgumentList = { "-c", script }, UseShellExecute = false })
			?? throw new InvalidOperationException("The helper process could not be started.");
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
			using var lookup = Process.Start(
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
