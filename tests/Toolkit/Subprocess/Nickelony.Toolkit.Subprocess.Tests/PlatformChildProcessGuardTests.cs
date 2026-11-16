using System.Diagnostics;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>Exercises the child-process lifetime guard of each platform directly.</summary>
/// <remarks>
/// Each Windows test creates its own job object, so closing one never terminates a process that the shared job
/// of a caller holds.
/// </remarks>
[TestClass]
[SupportedOSPlatform("windows")]
public sealed class PlatformChildProcessGuardTests
{
	[TestMethod]
	public void Instance_IsOneGuardForTheWholeProcess()
	{
		IChildProcessLifetimeGuard guard = PlatformChildProcessGuard.Instance;
		Assert.AreSame(guard, PlatformChildProcessGuard.Instance);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Instance_OnWindows_IsTheSharedJobObject() => Assert.AreSame(WindowsChildProcessGuard.Instance, PlatformChildProcessGuard.Instance);

	[TestMethod]
	public void WithWatchdog_IsOneGuardForTheWholeProcess()
	{
		IChildProcessLifetimeGuard guard = PlatformChildProcessGuard.WithWatchdog;
		Assert.AreSame(guard, PlatformChildProcessGuard.WithWatchdog);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void WithWatchdog_OnWindows_IsTheSharedJobObject() =>
		Assert.AreSame(WindowsChildProcessGuard.Instance, PlatformChildProcessGuard.WithWatchdog);

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void WithWatchdog_OnLinuxAndMacOS_IsTheWatchdogGuard() =>
		Assert.AreSame(PosixChildProcessGuard.Instance, PlatformChildProcessGuard.WithWatchdog);

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void Bind_OnOtherPlatforms_GuardsNothingAndReportsNothing()
	{
		using var current = Process.GetCurrentProcess();
		Assert.AreSame(ChildProcessBindResult.NotGuarded, PlatformChildProcessGuard.Instance.Bind(current));
	}

	/// <summary>
	/// The job object is process-wide, but its failures are not: each assignment reports in the result
	/// its own caller received, so a later caller gets its own outcome instead of being silenced by whichever caller
	/// initialized the shared job first.
	/// </summary>
	/// <remarks>
	/// A process handle that was never associated with a process makes the assignment fail, which puts one failure
	/// in each caller's result.
	/// </remarks>
	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Bind_ReportsEachCallsFailureInItsOwnResult()
	{
		using var guard = new WindowsChildProcessGuard();

		ChildProcessBindResult first = BindUnassociatedProcessHandle(guard);

		if (ReportsJobObjectInitializationFailure(first))
			Assert.Inconclusive("The host could not create the kill-on-close job object, so the per-call reporting cannot be observed here.");

		Assert.AreEqual(ChildProcessBindOutcome.Failed, first.Outcome, "The first caller's result must carry the failure.");
		Assert.IsNotNull(first.FailureReason);

		ChildProcessBindResult second = BindUnassociatedProcessHandle(guard);

		Assert.AreEqual(ChildProcessBindOutcome.Failed, second.Outcome, "A later caller's result must carry its own failure.");
		Assert.IsNotNull(second.FailureReason);
	}

	/// <summary>
	/// A process whose handle cannot be read fails the assignment, and the result keeps the exception that explains it.
	/// </summary>
	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Bind_ForAProcessWithNoHandle_ReportsTheException()
	{
		using var guard = new WindowsChildProcessGuard();

		ChildProcessBindResult result = BindUnassociatedProcessHandle(guard);

		if (ReportsJobObjectInitializationFailure(result))
			Assert.Inconclusive("The host could not create the kill-on-close job object, so the process handle is never read.");

		Assert.AreEqual(ChildProcessBindOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<InvalidOperationException>(result.Exception);
		Assert.IsNotNull(result.FailureReason);
		Assert.Contains("kill-on-close job object", result.FailureReason);
	}

	/// <summary>
	/// An exited process cannot join a job, so the refusal of the operating system reaches the result with its Win32
	/// error code.
	/// </summary>
	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void Bind_ForAnExitedProcess_ReportsTheAssignmentFailureWithItsErrorCode()
	{
		using var guard = new WindowsChildProcessGuard();
		using Process exited = StartShortChild();

		Assert.IsTrue(exited.WaitForExit(30_000), "The short child must exit.");

		ChildProcessBindResult result = guard.Bind(exited);

		if (ReportsJobObjectInitializationFailure(result))
			Assert.Inconclusive("The host could not create the kill-on-close job object, so the assignment is never attempted.");

		Assert.AreEqual(ChildProcessBindOutcome.Failed, result.Outcome);
		Assert.IsNull(result.Exception);
		Assert.IsNotNull(result.FailureReason);
		Assert.StartsWith("AssignProcessToJobObject failed with Win32 error ", result.FailureReason);
	}

	/// <summary>
	/// A disposed job object assigns nothing, so a late assignment cannot create a job that nothing releases.
	/// </summary>
	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Bind_AfterDispose_AssignsNothing()
	{
		var guard = new WindowsChildProcessGuard();

		guard.Dispose();

		// An assignment would have failed for the unassociated handle and reported it; the disposed job never tried.
		Assert.AreSame(ChildProcessBindResult.NotGuarded, BindUnassociatedProcessHandle(guard));
	}

	/// <summary>
	/// A process assigned to the shared kill-on-close job object is terminated when the job handle is released,
	/// which is the guarantee that prevents a stranded child after a host crash.
	/// </summary>
	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void Bind_AssignedProcess_IsTerminatedWhenTheJobHandleIsReleased()
	{
		using var guard = new WindowsChildProcessGuard();

		using Process child = StartLongRunningChild();

		try
		{
			ChildProcessBindResult result = guard.Bind(child);

			if (result.Outcome == ChildProcessBindOutcome.Failed)
			{
				Assert.Inconclusive(
					"The host refused the job-object assignment (for example an unbreakable enclosing job), so the "
						+ "kill-on-close guarantee cannot be observed here."
				);
			}

			Assert.AreSame(ChildProcessBindResult.Bound, result);

			// Releasing the job handle closes it; a process assigned to a kill-on-close job is terminated.
			guard.Dispose();

			Assert.IsTrue(child.WaitForExit(10_000), "Closing the job handle must terminate the assigned process.");
		}
		finally
		{
			if (!child.HasExited)
				child.Kill(entireProcessTree: true);
		}
	}

	/// <summary>
	/// Passes the job object a handle that cannot be associated with a process, so the assignment fails
	/// without touching a real child.
	/// </summary>
	private static ChildProcessBindResult BindUnassociatedProcessHandle(WindowsChildProcessGuard guard)
	{
		using var unassociated = new Process();
		return guard.Bind(unassociated);
	}

	private static bool ReportsJobObjectInitializationFailure(ChildProcessBindResult result)
	{
		return result.FailureReason is { } reason
			&& (
				reason.StartsWith("CreateJobObject returned NULL", StringComparison.Ordinal)
				|| reason.StartsWith("SetInformationJobObject failed", StringComparison.Ordinal)
			);
	}

	private static Process StartShortChild()
	{
		return Process.Start(
				new ProcessStartInfo
				{
					FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
					Arguments = "/c exit 0",
					UseShellExecute = false,
					CreateNoWindow = true,
				}
			) ?? throw new InvalidOperationException("The short child process could not be started.");
	}

	private static Process StartLongRunningChild()
	{
		return Process.Start(
				new ProcessStartInfo
				{
					FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
					Arguments = "/c ping -n 60 127.0.0.1 > NUL",
					UseShellExecute = false,
					CreateNoWindow = true,
				}
			) ?? throw new InvalidOperationException("The long-running child process could not be started.");
	}
}
