using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Verifies the run orchestration of <see cref="ProcessRunner"/>: completion, the outcome values,
/// the timeout and cancellation paths, the zero-timeout probe, termination fallback and unobserved exits,
/// bounded output capture, and request pass-through. Real-process behavior is verified
/// in <see cref="ProcessRunnerRealProcessTests"/>.
/// </summary>
[TestClass]
public sealed class ProcessRunnerTests
{
	private static readonly TimeSpan s_grace = TimeSpan.FromMilliseconds(250);
	private static readonly ProcessRunnerOptions s_graceOptions = new() { TerminationConfirmationGracePeriod = s_grace, OutputDrainGracePeriod = s_grace };

	// The delayed-exit probe proves the runner awaits a slow kill confirmation instead of assuming the exit.
	// Its simulated confirmation delay (100 ms) must stay far below the grace cap, so a loaded machine, where
	// the delay's continuation can be scheduled late, cannot push the confirmation past the cap.
	private static readonly ProcessRunnerOptions s_delayedExitOptions = new()
	{
		TerminationConfirmationGracePeriod = TimeSpan.FromSeconds(5),
		OutputDrainGracePeriod = TimeSpan.FromSeconds(5),
	};

	[TestMethod]
	public void Run_WithoutTimeoutOrCancellation_WaitsUntilExitAndReturnsResult()
	{
		var handle = new FakeProcessHandle { ExitCodeValue = 7 };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle));

		ProcessRunResult result = runner.Run(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(7, result.ExitCode);
		Assert.AreEqual(1, handle.WaitForExitAsyncCalls);
		Assert.AreEqual(0, handle.KillEntireProcessTreeCalls);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public async Task RunAsync_ExitObserved_ReturnsResult()
	{
		var handle = new FakeProcessHandle { ExitCodeValue = 7 };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle));

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(7, result.ExitCode);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public void Run_ExitObserved_ReportsTheProcessIdAndSucceeded()
	{
		var handle = new FakeProcessHandle { ExitCodeValue = 0, ProcessId = 4242 };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle));

		ProcessRunResult result = runner.Run(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreEqual(4242, result.ProcessId);
		Assert.IsTrue(result.Succeeded);
	}

	[TestMethod]
	public void Run_FailureExitCode_IsNotSucceeded()
	{
		var handle = new FakeProcessHandle { ExitCodeValue = 3 };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle));

		ProcessRunResult result = runner.Run(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreEqual(3, result.ExitCode);
		Assert.IsFalse(result.Succeeded);
	}

	[TestMethod]
	public void Run_UnobservedExit_StillReportsTheProcessId()
	{
		var handle = new FakeProcessHandle { ExitsImmediately = false, CompletesExitOnKill = false };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = runner.Run(TestRequests.Default with { Timeout = TimeSpan.FromMilliseconds(50) }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.IsNull(result.ExitCode);
		Assert.AreEqual(4242, result.ProcessId);
		Assert.IsFalse(result.Succeeded);
	}

	[TestMethod]
	public void Run_Timeout_ProcessExitsInTime_DoesNotTerminate()
	{
		var handle = new FakeProcessHandle();
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = runner.Run(TestRequests.Default with { Timeout = TimeSpan.FromSeconds(1) }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(0, handle.KillEntireProcessTreeCalls);
		Assert.AreEqual(0, handle.KillCalls);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public void Run_TimeoutExceeded_TerminatesProcessTreeAndReportsTimedOut()
	{
		var handle = new FakeProcessHandle { ExitsImmediately = false };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = runner.Run(TestRequests.Default with { Timeout = TimeSpan.FromMilliseconds(50) }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.AreEqual(0, result.ExitCode);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
		Assert.AreEqual(0, handle.KillCalls);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public void Run_TimeoutExceeded_WaitsForTheExitBeforeReportingIt()
	{
		// The exit completes only after the kill delay, so reading the exit code proves that the runner awaited
		// the termination confirmation within the grace period instead of assuming the exit.
		var handle = new FakeProcessHandle
		{
			ExitsImmediately = false,
			ExitCodeValue = 7,
			KillExitDelay = TimeSpan.FromMilliseconds(100),
		};

		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_delayedExitOptions);

		ProcessRunResult result = runner.Run(TestRequests.Default with { Timeout = TimeSpan.FromMilliseconds(50) }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.AreEqual(7, result.ExitCode);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public void Run_TimeoutExceeded_CapturesOutputWhenTheExitIsConfirmed()
	{
		var handle = new FakeProcessHandle { ExitsImmediately = false, StandardOutputText = "late output" };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				Timeout = TimeSpan.FromMilliseconds(50),
				RedirectStandardOutput = true,
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.AreEqual(0, result.ExitCode);
		Assert.AreEqual("late output", result.StandardOutput);
	}

	[TestMethod]
	[DynamicData(nameof(TreeKillFailures), DynamicDataDisplayName = nameof(FaultDisplayName))]
	public void Run_TreeKillFails_FallsBackToSingleKill(Exception treeKillFailure)
	{
		var handle = new FakeProcessHandle { ExitsImmediately = false, OnKillEntireProcessTree = () => throw treeKillFailure };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = runner.Run(TestRequests.Default with { Timeout = TimeSpan.FromMilliseconds(50) }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
		Assert.AreEqual(1, handle.KillCalls);
		Assert.AreEqual(0, result.ExitCode);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public void Run_TerminationFails_ReportsUnobservedExit()
	{
		var handle = new FakeProcessHandle
		{
			ExitsImmediately = false,
			OnKillEntireProcessTree = () => throw new InvalidOperationException("tree kill failed"),
			OnKill = () => throw new InvalidOperationException("kill failed"),
		};

		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				Timeout = TimeSpan.FromMilliseconds(50),
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.IsNull(result.ExitCode);
		Assert.IsNull(result.StandardOutput);
		Assert.IsNull(result.StandardError);
		Assert.AreEqual(0, handle.StandardOutputReadCalls);
		Assert.AreEqual(0, handle.StandardErrorReadCalls);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public async Task RunAsync_PreCanceledToken_DoesNotStartProcessAndReportsCanceled()
	{
		var handleFactory = new FakeProcessHandleFactory(_ => new FakeProcessHandle());
		var runner = new ProcessRunner(handleFactory);

		using var cancellation = new CancellationTokenSource();

		cancellation.Cancel();

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.CanceledBeforeStart, result.Outcome);
		Assert.IsNull(result.ExitCode);
		Assert.AreEqual(0, handleFactory.CreateCalls);
	}

	[TestMethod]
	public async Task RunAsync_CanceledWhileWaiting_TerminatesProcessTreeAndReportsCanceled()
	{
		FakeProcessHandle handle = null!;
		using var cancellation = new CancellationTokenSource();
		handle = new FakeProcessHandle { ExitsImmediately = false, OnWaitForExitAsync = cancellation.Cancel };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.Canceled, result.Outcome);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public void Run_ZeroTimeout_ProcessAlreadyExited_ReportsExitWithoutTermination()
	{
		var handle = new FakeProcessHandle { ExitCodeValue = 3 };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = runner.Run(TestRequests.Default with { Timeout = TimeSpan.Zero }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(3, result.ExitCode);
		Assert.AreEqual(1, handle.TimedWaitForExitCalls);
		Assert.AreEqual(0, handle.WaitForExitAsyncCalls);
		Assert.AreEqual(0, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	public void Run_ZeroTimeout_ProcessStillRunning_TerminatesAndReportsTimedOut()
	{
		var handle = new FakeProcessHandle { ExitsImmediately = false };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = runner.Run(TestRequests.Default with { Timeout = TimeSpan.Zero }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.AreEqual(0, result.ExitCode);
		Assert.AreEqual(1, handle.TimedWaitForExitCalls);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	public void Run_HandleFactoryWithoutHandle_ReportsNoProcessHandle()
	{
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => null));

		ProcessRunResult result = runner.Run(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.NoProcessHandle, result.Outcome);
		Assert.IsNull(result.ExitCode);
		Assert.IsNull(result.ProcessId);
		Assert.IsFalse(result.Succeeded);
	}

	[TestMethod]
	public void Run_StartException_Propagates()
	{
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => throw new InvalidOperationException("process start failed")));
		Assert.ThrowsExactly<InvalidOperationException>(() => runner.Run(TestRequests.Default, TestContext.CancellationToken));
	}

	[TestMethod]
	public void Run_PlatformNotSupportedOnStart_Propagates()
	{
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => throw new PlatformNotSupportedException("no process support")));
		Assert.ThrowsExactly<PlatformNotSupportedException>(() => runner.Run(TestRequests.Default, TestContext.CancellationToken));
	}

	[TestMethod]
	public void Run_Win32ExceptionOnStart_ReportsStartFailedWithTheException()
	{
		var failure = new Win32Exception(2, "The system cannot find the file specified.");
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => throw failure));

		ProcessRunResult result = runner.Run(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.StartFailed, result.Outcome);
		Assert.AreSame(failure, result.Exception);
		Assert.IsNull(result.ExitCode);
		Assert.IsNull(result.ProcessId);
		Assert.IsFalse(result.Succeeded);
	}

	[TestMethod]
	public async Task RunAsync_Win32ExceptionOnStart_ReportsStartFailedWithTheException()
	{
		var failure = new Win32Exception(5, "Access is denied.");
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => throw failure));

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.StartFailed, result.Outcome);
		Assert.AreSame(failure, result.Exception);
	}

	[TestMethod]
	public void Start_Win32ExceptionOnStart_Propagates()
	{
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => throw new Win32Exception(2)));
		Assert.ThrowsExactly<Win32Exception>(() => runner.Start(TestRequests.Default));
	}

	[TestMethod]
	public void Run_WhenWaitThrows_PropagatesTerminatesAndDisposes()
	{
		var handle = new FakeProcessHandle
		{
			ExitsImmediately = false,
			OnWaitForExitAsync = () => throw new InvalidOperationException("process wait failed"),
		};

		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		Assert.ThrowsExactly<InvalidOperationException>(() => runner.Run(TestRequests.Default, TestContext.CancellationToken));

		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public void Run_CapturesStandardOutputAndError()
	{
		var handle = new FakeProcessHandle { StandardOutputText = "output", StandardErrorText = "error" };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle));

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual("output", result.StandardOutput);
		Assert.AreEqual("error", result.StandardError);
		Assert.AreEqual(1, handle.StandardOutputReadCalls);
		Assert.AreEqual(1, handle.StandardErrorReadCalls);
	}

	[TestMethod]
	public void Run_OutputNotRequested_DoesNotReadCapturedStreams()
	{
		var handle = new FakeProcessHandle { StandardOutputText = "output", StandardErrorText = "error" };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle));

		ProcessRunResult result = runner.Run(TestRequests.Default, TestContext.CancellationToken);

		Assert.IsNull(result.StandardOutput);
		Assert.IsNull(result.StandardError);
		Assert.AreEqual(0, handle.StandardOutputReadCalls);
		Assert.AreEqual(0, handle.StandardErrorReadCalls);
	}

	[TestMethod]
	public void Run_OutputDrainStaysPending_ReportsOutputUnavailable()
	{
		(ProcessRunResult result, FakeProcessHandle handle, _) = RunWithADrainThatStaysPending();

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(0, result.ExitCode);
		Assert.IsNull(result.StandardOutput);
		Assert.AreEqual(1, handle.StandardOutputReadCalls);
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public void Run_OutputDrainStaysPending_EndsWithinTheGracePeriod()
	{
		(_, _, TimeSpan elapsed) = RunWithADrainThatStaysPending();

		Assert.IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(40), elapsed, $"The capture ended before the drain grace period: {elapsed}.");
		Assert.IsLessThan(TimeSpan.FromSeconds(1), elapsed, $"The capture was not bounded by the drain grace period: {elapsed}.");
	}

	private (ProcessRunResult Result, FakeProcessHandle Handle, TimeSpan Elapsed) RunWithADrainThatStaysPending()
	{
		var handle = new FakeProcessHandle { HoldsCapturedOutput = true };

		var runner = new ProcessRunner(
			new FakeProcessHandleFactory(_ => handle),
			new ProcessRunnerOptions { TerminationConfirmationGracePeriod = s_grace, OutputDrainGracePeriod = TimeSpan.FromMilliseconds(50) }
		);

		var stopwatch = Stopwatch.StartNew();

		ProcessRunResult result = runner.Run(TestRequests.Default with { RedirectStandardOutput = true }, TestContext.CancellationToken);

		stopwatch.Stop();

		return (result, handle, stopwatch.Elapsed);
	}

	[TestMethod]
	public void Run_OutputDrainOverrideOfTheRequest_ReplacesTheDrainPeriodOfTheRunner()
	{
		var handle = new FakeProcessHandle { HoldsCapturedOutput = true };

		var runner = new ProcessRunner(
			new FakeProcessHandleFactory(_ => handle),
			new ProcessRunnerOptions { OutputDrainGracePeriod = TimeSpan.FromSeconds(30) }
		);

		var stopwatch = Stopwatch.StartNew();

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				RedirectStandardOutput = true,
				OutputDrainGracePeriod = TimeSpan.FromMilliseconds(50),
			},

			TestContext.CancellationToken
		);

		stopwatch.Stop();

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.IsNull(result.StandardOutput);
		Assert.IsLessThan(TimeSpan.FromSeconds(10), stopwatch.Elapsed, $"The override did not replace the runner's period: {stopwatch.Elapsed}.");
	}

	[TestMethod]
	public void Run_TerminationOverrideOfTheRequest_ReplacesTheTerminationPeriodOfTheRunner()
	{
		var handle = new FakeProcessHandle { ExitsImmediately = false, CompletesExitOnKill = false };

		var runner = new ProcessRunner(
			new FakeProcessHandleFactory(_ => handle),
			new ProcessRunnerOptions { TerminationConfirmationGracePeriod = TimeSpan.FromSeconds(30) }
		);

		var stopwatch = Stopwatch.StartNew();

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				Timeout = TimeSpan.FromMilliseconds(50),
				TerminationConfirmationGracePeriod = TimeSpan.FromMilliseconds(50),
			},

			TestContext.CancellationToken
		);

		stopwatch.Stop();

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.IsNull(result.ExitCode);
		Assert.IsLessThan(TimeSpan.FromSeconds(10), stopwatch.Elapsed, $"The override did not replace the runner's period: {stopwatch.Elapsed}.");
	}

	[TestMethod]
	public void Run_GracePeriodOverridesNotSet_PassesTheRunnerOptionsToTheFactory()
	{
		var factory = new FakeProcessHandleFactory(_ => new FakeProcessHandle());
		var options = new ProcessRunnerOptions { TerminationConfirmationGracePeriod = s_grace, OutputDrainGracePeriod = s_grace };

		new ProcessRunner(factory, options).Run(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreEqual(options, factory.LastOptions);
		Assert.IsNull(factory.LastRequest?.TerminationConfirmationGracePeriod);
		Assert.IsNull(factory.LastRequest?.OutputDrainGracePeriod);
	}

	[TestMethod]
	public void Run_BothStreamsHeld_ReportsBothCapturesUnavailable()
	{
		(ProcessRunResult result, _) = RunWithBothStreamsHeld();

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.IsNull(result.StandardOutput);
		Assert.IsNull(result.StandardError);
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public void Run_BothStreamsHeld_BoundsTheCaptureByASingleDrainPeriod()
	{
		(_, TimeSpan elapsed) = RunWithBothStreamsHeld();

		Assert.IsGreaterThanOrEqualTo(BothStreamsDrainGracePeriod * 0.8, elapsed, $"The capture ended before the drain grace period: {elapsed}.");
		Assert.IsLessThan(BothStreamsDrainGracePeriod * 1.5, elapsed, $"The captures did not share one drain grace period: {elapsed}.");
	}

	// The runner waits on the system clock, so a fake clock cannot drive the drain. One period against two sequential periods differ
	// by a full period, and a period of a second puts the bound midway between them with a gap that load does not close.
	private static readonly TimeSpan BothStreamsDrainGracePeriod = TimeSpan.FromSeconds(1);

	private (ProcessRunResult Result, TimeSpan Elapsed) RunWithBothStreamsHeld()
	{
		TimeSpan drainGracePeriod = BothStreamsDrainGracePeriod;
		var handle = new FakeProcessHandle { HoldsCapturedOutput = true };

		var runner = new ProcessRunner(
			new FakeProcessHandleFactory(_ => handle),
			new ProcessRunnerOptions { TerminationConfirmationGracePeriod = s_grace, OutputDrainGracePeriod = drainGracePeriod }
		);

		var stopwatch = Stopwatch.StartNew();

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			},

			TestContext.CancellationToken
		);

		stopwatch.Stop();

		return (result, stopwatch.Elapsed);
	}

	[TestMethod]
	public void Run_RequestPassedToHandleFactoryUnchanged()
	{
		var handleFactory = new FakeProcessHandleFactory(_ => new FakeProcessHandle());
		var runner = new ProcessRunner(handleFactory);

		ProcessRunRequest request = TestRequests.Default with
		{
			WorkingDirectory = "work-dir",
			EnvironmentVariables = new Dictionary<string, string> { ["KEY"] = "value" },
			StandardOutputEncoding = Encoding.UTF8,
			RedirectStandardOutput = true,
			Timeout = TimeSpan.FromSeconds(5),
		};

		runner.Run(request, TestContext.CancellationToken);

		Assert.AreSame(request, handleFactory.LastRequest);
		Assert.IsNotNull(handleFactory.LastRequest);
		Assert.AreEqual("work-dir", handleFactory.LastRequest.WorkingDirectory);
		Assert.AreEqual("value", handleFactory.LastRequest.EnvironmentVariables["KEY"]);
		Assert.AreEqual(Encoding.UTF8, handleFactory.LastRequest.StandardOutputEncoding);
		Assert.IsTrue(handleFactory.LastRequest.RedirectStandardOutput);
		Assert.AreEqual(TimeSpan.FromSeconds(5), handleFactory.LastRequest.Timeout);
	}

	[TestMethod]
	public void Start_ReturnsHandleFromHandleFactory()
	{
		var handle = new FakeProcessHandle();
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle));

		IProcessHandle started = runner.Start(TestRequests.Default);

		Assert.AreSame(handle, started);
	}

	[TestMethod]
	public void Start_HandleFactoryReturnsNull_ThrowsInvalidOperationException()
	{
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => null));
		Assert.ThrowsExactly<InvalidOperationException>(() => runner.Start(TestRequests.Default));
	}

	[TestMethod]
	public void Run_ZeroTimeout_TokenCanceledDuringLaunch_ReportsCanceled()
	{
		using var cancellation = new CancellationTokenSource();
		var handle = new FakeProcessHandle { ExitsImmediately = false };

		var runner = new ProcessRunner(
			new FakeProcessHandleFactory(_ =>
			{
				cancellation.Cancel();
				return handle;
			}),

			s_graceOptions
		);

		ProcessRunResult result = runner.Run(TestRequests.Default with { Timeout = TimeSpan.Zero }, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.Canceled, result.Outcome);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	public async Task RunAsync_CanceledWhileWaitingWithTimeout_ReportsCanceled()
	{
		FakeProcessHandle handle = null!;
		using var cancellation = new CancellationTokenSource();
		handle = new FakeProcessHandle { ExitsImmediately = false, OnWaitForExitAsync = cancellation.Cancel };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default with { Timeout = TimeSpan.FromSeconds(30) }, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.Canceled, result.Outcome);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	public void Run_InfiniteTimeout_WaitsUntilExit()
	{
		var handle = new FakeProcessHandle { ExitCodeValue = 4 };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle));

		ProcessRunResult result = runner.Run(TestRequests.Default with { Timeout = Timeout.InfiniteTimeSpan }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(4, result.ExitCode);
		Assert.AreEqual(1, handle.WaitForExitAsyncCalls);
		Assert.AreEqual(0, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	public void Run_WhenWaitAndTerminationFail_PropagatesTheWaitFailure()
	{
		var handle = new FakeProcessHandle
		{
			ExitsImmediately = false,
			OnKillEntireProcessTree = () => throw new AggregateException(new InvalidOperationException("tree kill failed")),
			OnKill = () => throw new AggregateException(new InvalidOperationException("kill failed")),
			OnWaitForExitAsync = () => throw new InvalidOperationException("process wait failed"),
		};

		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		Assert.ThrowsExactly<InvalidOperationException>(() => runner.Run(TestRequests.Default, TestContext.CancellationToken));

		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
		Assert.AreEqual(1, handle.KillCalls);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public void Run_TerminationSucceedsButExitStaysUnobserved_ReportsUnobservedExit()
	{
		var handle = new FakeProcessHandle
		{
			ExitsImmediately = false,
			CompletesExitOnKill = false,
			HoldsCapturedOutput = true,
		};

		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				Timeout = TimeSpan.FromMilliseconds(50),
				RedirectStandardOutput = true,
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.IsNull(result.ExitCode);
		Assert.IsNull(result.StandardOutput);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
		Assert.AreEqual(0, handle.StandardOutputReadCalls);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public async Task RunAsync_TokenCanceledDuringOutputDrain_OutcomeStaysExited()
	{
		(ProcessRunResult result, FakeProcessHandle handle, _) = await RunCanceledDuringTheDrainAsync();

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(0, result.ExitCode);
		Assert.IsNull(result.StandardOutput);
		Assert.AreEqual(0, handle.KillEntireProcessTreeCalls);
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public async Task RunAsync_TokenCanceledDuringOutputDrain_KeepsTheOutputThatArrivesAfterTheCancellation()
	{
		using var cancellation = new CancellationTokenSource();

		var handle = new FakeProcessHandle
		{
			HoldsCapturedOutput = true,
			OnWaitForExitAsync = () => cancellation.CancelAfter(TimeSpan.FromMilliseconds(100)),
		};

		// The output arrives a moment after the cancellation, while the drain grace period of the runner is far from over, so the capture
		// that honors the grace period of its own reads it and the capture that honors the token of the caller does not.
		_ = cancellation.Token.Register(() => _ = Task.Delay(100).ContinueWith(_ => handle.ReleaseStandardOutput("late output"), TaskScheduler.Default));

		var runner = new ProcessRunner(
			new FakeProcessHandleFactory(_ => handle),
			new ProcessRunnerOptions { TerminationConfirmationGracePeriod = s_grace, OutputDrainGracePeriod = TimeSpan.FromSeconds(30) }
		);

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default with { RedirectStandardOutput = true }, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual("late output", result.StandardOutput);
		Assert.AreEqual(0, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public async Task RunAsync_TokenCanceledDuringOutputDrain_KeepsTheDrainGracePeriodOfItsOwn()
	{
		(_, _, TimeSpan elapsed) = await RunCanceledDuringTheDrainAsync();

		// The capture keeps its own drain grace period instead of the caller's token, so the run must outlive the
		// cancellation before it reports the output as unavailable.
		Assert.IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(300), elapsed, $"The capture ended before the drain grace period: {elapsed}.");
	}

	private async Task<(ProcessRunResult Result, FakeProcessHandle Handle, TimeSpan Elapsed)> RunCanceledDuringTheDrainAsync()
	{
		using var cancellation = new CancellationTokenSource();

		var handle = new FakeProcessHandle
		{
			HoldsCapturedOutput = true,
			OnWaitForExitAsync = () => cancellation.CancelAfter(TimeSpan.FromMilliseconds(100)),
		};

		var runner = new ProcessRunner(
			new FakeProcessHandleFactory(_ => handle),
			new ProcessRunnerOptions { TerminationConfirmationGracePeriod = s_grace, OutputDrainGracePeriod = TimeSpan.FromMilliseconds(400) }
		);

		var stopwatch = Stopwatch.StartNew();

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default with { RedirectStandardOutput = true }, cancellation.Token);

		stopwatch.Stop();

		return (result, handle, stopwatch.Elapsed);
	}

	[TestMethod]
	[DynamicData(nameof(CaptureFaults), DynamicDataDisplayName = nameof(FaultDisplayName))]
	public void Run_OutputDrainFails_ReportsOutputUnavailable(Exception captureFault)
	{
		var handle = new FakeProcessHandle { StandardOutputFault = captureFault };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		ProcessRunResult result = runner.Run(TestRequests.Default with { RedirectStandardOutput = true }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(0, result.ExitCode);
		Assert.IsNull(result.StandardOutput);
		Assert.AreEqual(1, handle.StandardOutputReadCalls);
	}

	[TestMethod]
	public void Run_OutputDrainFailsWithOutOfMemory_Propagates()
	{
		var handle = new FakeProcessHandle { StandardOutputFault = new OutOfMemoryException() };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		Assert.ThrowsExactly<OutOfMemoryException>(() =>
			runner.Run(TestRequests.Default with { RedirectStandardOutput = true }, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public void Run_TreeKillFailsWithAnEmptyAggregate_PropagatesInsteadOfFallingBack()
	{
		// An aggregate without inner failures does not describe a partial tree failure, so it is not treated
		// as a termination failure and must not trigger the single-kill fallback.
		var handle = new FakeProcessHandle
		{
			ExitsImmediately = false,
			OnKillEntireProcessTree = () => throw new AggregateException("tree kill failed"),
		};

		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		Assert.ThrowsExactly<AggregateException>(() =>
			runner.Run(TestRequests.Default with { Timeout = TimeSpan.FromMilliseconds(50) }, TestContext.CancellationToken)
		);

		Assert.IsGreaterThan(0, handle.KillEntireProcessTreeCalls, "The tree kill must have been attempted.");
		Assert.AreEqual(0, handle.KillCalls, "The single-kill fallback must not run for an unrecognized failure.");
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public void Run_TreeKillReportsDisposal_PropagatesInsteadOfFallingBack()
	{
		// A disposed handle is a disposal signal, not a termination failure: it must not be swallowed as "the
		// process could not be terminated" and must not fall back to a second kill.
		var handle = new FakeProcessHandle { ExitsImmediately = false, OnKillEntireProcessTree = () => throw new ObjectDisposedException("handle") };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_graceOptions);

		Assert.ThrowsExactly<ObjectDisposedException>(() =>
			runner.Run(TestRequests.Default with { Timeout = TimeSpan.FromMilliseconds(50) }, TestContext.CancellationToken)
		);

		Assert.IsGreaterThan(0, handle.KillEntireProcessTreeCalls, "The tree kill must have been attempted.");
		Assert.AreEqual(0, handle.KillCalls, "The single-kill fallback must not run for a disposal signal.");
	}

	[TestMethod]
	public void Run_CaptureReachedTheBound_ReportsTruncation()
	{
		var handle = new FakeProcessHandle
		{
			StandardOutputText = "out",
			StandardErrorText = "err",
			StandardOutputTruncated = true,
		};

		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle));

		ProcessRunResult result = runner.Run(
			TestRequests.Default with
			{
				RedirectStandardOutput = true,
				RedirectStandardError = true,
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual("out", result.StandardOutput);
		Assert.IsTrue(result.StandardOutputTruncated);
		Assert.AreEqual("err", result.StandardError);
		Assert.IsFalse(result.StandardErrorTruncated);
	}

	[TestMethod]
	public void Run_CaptureUnavailable_DoesNotReportTruncation()
	{
		// A capture that did not finish within its grace period reports no output, so it has nothing to
		// describe as truncated even though the drain already hit the bound.
		var handle = new FakeProcessHandle { HoldsCapturedOutput = true, StandardOutputTruncated = true };

		var runner = new ProcessRunner(
			new FakeProcessHandleFactory(_ => handle),
			new ProcessRunnerOptions { OutputDrainGracePeriod = TimeSpan.FromMilliseconds(50) }
		);

		ProcessRunResult result = runner.Run(TestRequests.Default with { RedirectStandardOutput = true }, TestContext.CancellationToken);

		Assert.IsNull(result.StandardOutput);
		Assert.IsFalse(result.StandardOutputTruncated);
	}

	[TestMethod]
	public void Run_PassesTheConfiguredOptionsToTheHandleFactory()
	{
		var handleFactory = new FakeProcessHandleFactory(_ => new FakeProcessHandle());
		var options = new ProcessRunnerOptions { MaxCapturedCharactersPerStream = 128 };
		var runner = new ProcessRunner(handleFactory, options);

		runner.Run(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreSame(options, handleFactory.LastOptions);
	}

	[TestMethod]
	public void Run_WithoutOptions_PassesTheDefaultOptionsToTheHandleFactory()
	{
		var handleFactory = new FakeProcessHandleFactory(_ => new FakeProcessHandle());
		var runner = new ProcessRunner(handleFactory, options: null);

		runner.Run(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreSame(ProcessRunnerOptions.Default, handleFactory.LastOptions);
	}

	[TestMethod]
	public void Run_WithEndDescendantsWithRun_PassesTheOptionToTheHandleFactory()
	{
		var handleFactory = new FakeProcessHandleFactory(_ => new FakeProcessHandle());
		var options = new ProcessRunnerOptions { EndDescendantsWithRun = true };

		new ProcessRunner(handleFactory, options).Run(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreSame(options, handleFactory.LastOptions);
	}

	[TestMethod]
	public void Start_WithEndDescendantsWithRun_AsksTheHandleFactoryForNoScope()
	{
		var handleFactory = new FakeProcessHandleFactory(_ => new FakeProcessHandle());
		var options = new ProcessRunnerOptions { EndDescendantsWithRun = true, MaxCapturedCharactersPerStream = 7 };

		new ProcessRunner(handleFactory, options).Start(TestRequests.Default);

		Assert.IsNotNull(handleFactory.LastOptions);
		Assert.IsFalse(handleFactory.LastOptions.EndDescendantsWithRun);
		Assert.AreEqual(7, handleFactory.LastOptions.MaxCapturedCharactersPerStream);
	}

	[TestMethod]
	public async Task RunAsync_DescendantScope_EndsBeforeTheOutputIsRead()
	{
		var handle = new FakeProcessHandle { StandardOutputText = "output" };
		var scope = new RecordingScope(() => handle.StandardOutputReadCalls);
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle) { DescendantScope = scope });

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default with { RedirectStandardOutput = true }, TestContext.CancellationToken);

		Assert.AreEqual("output", result.StandardOutput);
		Assert.IsTrue(scope.Disposed);
		Assert.AreEqual(0, scope.OutputReadsAtDispose, "The scope must end before the runner reads the captured output.");
	}

	[TestMethod]
	public async Task RunAsync_DescendantScope_EndsAfterATimeoutTerminatedTheProcess()
	{
		var handle = new FakeProcessHandle { ExitsImmediately = false };
		var scope = new RecordingScope(() => handle.StandardOutputReadCalls);
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle) { DescendantScope = scope });

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				Timeout = TimeSpan.FromMilliseconds(50),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
		Assert.IsTrue(scope.Disposed);
	}

	[TestMethod]
	public async Task RunAsync_DescendantScope_EndsWhenTheWaitFails()
	{
		var handle = new FakeProcessHandle
		{
			ExitsImmediately = false,
			OnWaitForExitAsync = () => throw new InvalidOperationException("The wait failed."),
		};

		var scope = new RecordingScope(() => handle.StandardOutputReadCalls);
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle) { DescendantScope = scope });

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.RunAsync(TestRequests.Default, TestContext.CancellationToken));

		Assert.IsTrue(scope.Disposed);
	}

	private static IEnumerable<object[]> CaptureFaults()
	{
		yield return [new IOException("The pipe has been ended.")];
		yield return [new DecoderFallbackException("The decoder rejected a captured byte sequence.")];
		yield return [new InvalidDataException("The capture failed.")];
	}

	private static IEnumerable<object[]> TreeKillFailures()
	{
		yield return [new InvalidOperationException("tree kill failed")];
		yield return [new NotSupportedException("tree kill is not supported")];
		yield return [new AggregateException("tree kill failed", new InvalidOperationException("tree kill failed"))];
	}

	public static string FaultDisplayName(MethodInfo methodInfo, object[] values) => $"{methodInfo.Name} ({values[0].GetType().Name})";

	public required TestContext TestContext { get; set; }

	private sealed class RecordingScope : IDisposable
	{
		private readonly Func<int> _outputReads;

		public RecordingScope(Func<int> outputReads) => _outputReads = outputReads;

		public bool Disposed { get; private set; }

		/// <summary>The output reads that had started when the scope was first disposed.</summary>
		public int OutputReadsAtDispose { get; private set; }

		public void Dispose()
		{
			if (Disposed)
				return;

			Disposed = true;
			OutputReadsAtDispose = _outputReads();
		}
	}
}
