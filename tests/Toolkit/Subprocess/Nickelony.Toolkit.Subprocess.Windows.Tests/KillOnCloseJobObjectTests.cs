using System.Diagnostics;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.Subprocess.Windows.Tests;

/// <summary>
/// Exercises the job object directly; each test creates its own job, so closing one never ends a process
/// that another job holds.
/// </summary>
[TestClass]
[SupportedOSPlatform("windows")]
public sealed class KillOnCloseJobObjectTests
{
	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TryAssign_ForANullProcess_Throws()
	{
		using var job = new KillOnCloseJobObject();
		Assert.ThrowsExactly<ArgumentNullException>(() => job.TryAssign(null!, out _));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void Dispose_EndsTheAssignedProcess()
	{
		using var job = new KillOnCloseJobObject();
		using Process child = StartLongRunningChild();

		try
		{
			if (!job.TryAssign(child, out JobObjectFailure? failure))
			{
				Assert.Inconclusive(
					$"The host refused the job-object assignment, so the kill-on-close guarantee cannot be observed here: {failure?.FailureReason}"
				);
			}

			Assert.IsNull(failure);

			job.Dispose();

			Assert.IsTrue(child.WaitForExit(10_000), "Closing the job handle must terminate the assigned process.");
		}
		finally
		{
			if (!child.HasExited)
				child.Kill(entireProcessTree: true);
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(60_000, CooperativeCancellation = true)]
	public void TryAssign_ForAnExitedProcess_ReportsTheAssignmentFailureWithItsErrorCode()
	{
		using var job = new KillOnCloseJobObject();
		using Process exited = StartShortChild();

		Assert.IsTrue(exited.WaitForExit(30_000), "The short child must exit.");

		bool assigned = job.TryAssign(exited, out JobObjectFailure? failure);

		if (
			failure is { FailureReason: var reason }
			&& (
				reason.StartsWith("CreateJobObject", StringComparison.Ordinal)
				|| reason.StartsWith("SetInformationJobObject", StringComparison.Ordinal)
			)
		)
		{
			Assert.Inconclusive("The host could not create the kill-on-close job object, so the assignment is never attempted.");
		}

		Assert.IsFalse(assigned);
		Assert.IsNotNull(failure);
		Assert.IsNull(failure.Exception);
		Assert.StartsWith("AssignProcessToJobObject failed with Win32 error ", failure.FailureReason);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TryAssign_ForAProcessWithNoHandle_ReportsTheException()
	{
		using var job = new KillOnCloseJobObject();
		using var unassociated = new Process();

		bool assigned = job.TryAssign(unassociated, out JobObjectFailure? failure);

		if (
			failure is { FailureReason: var reason }
			&& (
				reason.StartsWith("CreateJobObject", StringComparison.Ordinal)
				|| reason.StartsWith("SetInformationJobObject", StringComparison.Ordinal)
			)
		)
		{
			Assert.Inconclusive("The host could not create the kill-on-close job object, so the process handle is never read.");
		}

		Assert.IsFalse(assigned);
		Assert.IsNotNull(failure);
		Assert.IsInstanceOfType<InvalidOperationException>(failure.Exception);
		Assert.Contains("kill-on-close job object", failure.FailureReason);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TryAssign_AfterDispose_AssignsNothingAndReportsNoFailure()
	{
		var job = new KillOnCloseJobObject();
		using var unassociated = new Process();

		job.Dispose();

		Assert.IsFalse(job.TryAssign(unassociated, out JobObjectFailure? failure));
		Assert.IsNull(failure);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(120_000, CooperativeCancellation = true)]
	public void TryAssign_WhileAnotherThreadDisposes_NeverReachesAClosedJobHandle()
	{
		using Process exited = StartShortChild();

		Assert.IsTrue(exited.WaitForExit(30_000), "The short child must exit.");

		// The operating system refuses an exited process with access denied (Win32 error 5). A handle that Dispose closed first and the call used
		// afterwards would be refused as invalid (Win32 error 6) or, once the value is reused, as another kind of object.
		for (int round = 0; round < 20_000; round++)
		{
			var job = new KillOnCloseJobObject();
			int spin = round % 64 * 40;

			var disposing = Task.Run(() =>
			{
				Thread.SpinWait(spin);
				job.Dispose();
			});

			job.TryAssign(exited, out JobObjectFailure? failure);
			disposing.Wait();

			if (failure is not null)
				Assert.StartsWith("AssignProcessToJobObject failed with Win32 error 5.", failure.FailureReason, $"Round {round}.");
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Dispose_CalledTwice_IsHarmless()
	{
		var job = new KillOnCloseJobObject();
		using Process exited = StartShortChild();

		Assert.IsTrue(exited.WaitForExit(30_000), "The short child must exit.");

		job.TryAssign(exited, out _);
		job.Dispose();

		job.Dispose();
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
