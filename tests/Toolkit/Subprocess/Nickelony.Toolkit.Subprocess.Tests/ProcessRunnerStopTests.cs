namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Verifies the stop request that a canceled run sends before it terminates the process, against scripted handles:
/// who is asked, how long the process gets, and what the result reports. The real children are in
/// <see cref="ProcessRunnerGracefulStopTests"/>.
/// </summary>
[TestClass]
public sealed class ProcessRunnerStopTests
{
	private static readonly TimeSpan s_period = TimeSpan.FromMilliseconds(200);
	private static readonly ProcessRunnerOptions s_options = new()
	{
		StopGracePeriod = s_period,
		TerminationConfirmationGracePeriod = TimeSpan.FromMilliseconds(250),
		OutputDrainGracePeriod = TimeSpan.FromMilliseconds(250),
	};

	[TestMethod]
	public async Task RunAsync_CanceledAndTheProcessEndsOnTheRequest_ReportsAGracefulStopWithTheCodeOfTheProcess()
	{
		using var cancellation = new CancellationTokenSource();

		var handle = new FakeProcessHandle
		{
			ExitsImmediately = false,
			ExitCodeValue = 42,
			AcceptsStopRequest = true,
			ExitsOnStopRequest = true,
			OnWaitForExitAsync = cancellation.Cancel,
		};

		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options);

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.Canceled, result.Outcome);
		Assert.IsTrue(result.StoppedGracefully);
		Assert.AreEqual(42, result.ExitCode);
		Assert.AreEqual(1, handle.StopRequestCalls);
		Assert.AreEqual(0, handle.KillCalls);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls, "The descendants that a process leaves are ended after it exited.");
		Assert.IsTrue(handle.Disposed);
	}

	[TestMethod]
	public void Run_CanceledAndTheProcessEndsOnTheRequest_ReportsAGracefulStop()
	{
		using var cancellation = new CancellationTokenSource();
		var handle = new FakeProcessHandle { ExitsImmediately = false, AcceptsStopRequest = true, ExitsOnStopRequest = true, OnWaitForExitAsync = cancellation.Cancel };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options);

		ProcessRunResult result = runner.Run(TestRequests.Default, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.Canceled, result.Outcome);
		Assert.IsTrue(result.StoppedGracefully);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	public async Task RunAsync_CanceledAndTheProcessIgnoresTheRequest_TerminatesTheTreeAfterThePeriod()
	{
		using var cancellation = new CancellationTokenSource();
		var handle = new FakeProcessHandle { ExitsImmediately = false, AcceptsStopRequest = true, OnWaitForExitAsync = cancellation.Cancel };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options);

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.Canceled, result.Outcome);
		Assert.IsFalse(result.StoppedGracefully);
		Assert.AreEqual(1, handle.StopRequestCalls);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
		Assert.IsNotNull(result.ExitCode, "The termination was confirmed, so the exit is observed.");
	}

	[TestMethod]
	public async Task RunAsync_CanceledWithAZeroOptionsPeriod_TerminatesAtOnceWithoutAskingTheProcess()
	{
		using var cancellation = new CancellationTokenSource();
		var handle = new FakeProcessHandle { ExitsImmediately = false, AcceptsStopRequest = true, ExitsOnStopRequest = true, OnWaitForExitAsync = cancellation.Cancel };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options with { StopGracePeriod = TimeSpan.Zero });

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.Canceled, result.Outcome);
		Assert.IsFalse(result.StoppedGracefully);
		Assert.AreEqual(0, handle.StopRequestCalls);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	public async Task RunAsync_CanceledWithAZeroRequestPeriod_TerminatesAtOnceAndOverridesTheOptions()
	{
		using var cancellation = new CancellationTokenSource();
		var handle = new FakeProcessHandle { ExitsImmediately = false, AcceptsStopRequest = true, ExitsOnStopRequest = true, OnWaitForExitAsync = cancellation.Cancel };

		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options with { StopGracePeriod = TimeSpan.FromMinutes(10) });

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default with { StopGracePeriod = TimeSpan.Zero }, cancellation.Token);

		Assert.IsFalse(result.StoppedGracefully);
		Assert.AreEqual(0, handle.StopRequestCalls);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	public async Task RunAsync_CanceledWithAPositiveRequestPeriod_AsksTheProcessEvenWhenTheOptionsPeriodIsZero()
	{
		using var cancellation = new CancellationTokenSource();
		var handle = new FakeProcessHandle { ExitsImmediately = false, AcceptsStopRequest = true, ExitsOnStopRequest = true, OnWaitForExitAsync = cancellation.Cancel };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options with { StopGracePeriod = TimeSpan.Zero });

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default with { StopGracePeriod = TimeSpan.FromMinutes(10) }, cancellation.Token);

		Assert.IsTrue(result.StoppedGracefully);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_CanceledAndTheRequestCannotBeDelivered_TerminatesWithoutWaitingForThePeriod()
	{
		using var cancellation = new CancellationTokenSource();
		var handle = new FakeProcessHandle { ExitsImmediately = false, AcceptsStopRequest = false, OnWaitForExitAsync = cancellation.Cancel };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options with { StopGracePeriod = TimeSpan.FromMinutes(10) });

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.Canceled, result.Outcome);
		Assert.IsFalse(result.StoppedGracefully);
		Assert.AreEqual(1, handle.StopRequestCalls);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	public async Task RunAsync_TimedOutAndTheProcessEndsOnTheRequest_ReportsAGracefulStopWithTheCodeOfTheProcess()
	{
		var handle = new FakeProcessHandle { ExitsImmediately = false, ExitCodeValue = 42, AcceptsStopRequest = true, ExitsOnStopRequest = true };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options);

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default with { Timeout = TimeSpan.FromMilliseconds(50) }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.IsTrue(result.StoppedGracefully);
		Assert.AreEqual(42, result.ExitCode);
		Assert.AreEqual(1, handle.StopRequestCalls);
		Assert.AreEqual(0, handle.KillCalls);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls, "The descendants that a process leaves are ended after it exited.");
	}

	[TestMethod]
	public async Task RunAsync_TimedOutAndTheProcessIgnoresTheRequest_TerminatesTheTreeAfterThePeriod()
	{
		var handle = new FakeProcessHandle { ExitsImmediately = false, AcceptsStopRequest = true };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options);

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default with { Timeout = TimeSpan.FromMilliseconds(50) }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.IsFalse(result.StoppedGracefully);
		Assert.AreEqual(1, handle.StopRequestCalls);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
	}

	[TestMethod]
	public async Task RunAsync_TimedOutWithAZeroPeriod_TerminatesAtOnceWithoutAskingTheProcess()
	{
		var handle = new FakeProcessHandle { ExitsImmediately = false, AcceptsStopRequest = true, ExitsOnStopRequest = true };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options with { StopGracePeriod = TimeSpan.Zero });

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default with { Timeout = TimeSpan.FromMilliseconds(50) }, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.TimedOut, result.Outcome);
		Assert.IsFalse(result.StoppedGracefully);
		Assert.AreEqual(0, handle.StopRequestCalls);
		Assert.AreEqual(1, handle.KillEntireProcessTreeCalls);
	}


	[TestMethod]
	public async Task RunAsync_ProcessExitsOnItsOwn_ReportsNoGracefulStop()
	{
		var handle = new FakeProcessHandle { AcceptsStopRequest = true, ExitsOnStopRequest = true };
		var runner = new ProcessRunner(new FakeProcessHandleFactory(_ => handle), s_options);

		ProcessRunResult result = await runner.RunAsync(TestRequests.Default, TestContext.CancellationToken);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.IsFalse(result.StoppedGracefully);
		Assert.AreEqual(0, handle.StopRequestCalls);
	}

	public required TestContext TestContext { get; set; }
}
