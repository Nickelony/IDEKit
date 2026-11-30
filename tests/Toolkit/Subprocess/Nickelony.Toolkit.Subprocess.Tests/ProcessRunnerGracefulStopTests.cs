namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Verifies the stop request on real processes: a child that ends itself when asked, a child that ignores the request, a zero
/// grace period, and a host that has a console. The scripted cases are in <see cref="ProcessRunnerStopTests"/>.
/// </summary>
/// <remarks>
/// Each case runs the runner inside the fake host, because a console control event reaches every process on the console it is sent
/// on, and the test host must not be one of them.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class ProcessRunnerGracefulStopTests
{
	// The child ends itself within a moment of the request, and the run returns as soon as it does, so the period is only the bound
	// of a child that never answers; it is not a time the test waits.
	private static readonly TimeSpan s_generousPeriod = TestPolling.DefaultTimeout;

	[TestMethod]
	[Timeout(120_000, CooperativeCancellation = true)]
	public async Task RunAsync_CanceledChildThatEndsOnTheRequest_StopsGracefullyWithItsOwnExitCode()
	{
		StopHostTestHelpers.Report report = await StopHostTestHelpers.RunAsync("exit", s_generousPeriod, hostHasConsole: false, TestContext.CancellationToken);

		Assert.AreEqual("Canceled", report.Outcome);
		Assert.IsTrue(report.StoppedGracefully, "The child ended itself when asked, so it was not terminated.");
		Assert.AreEqual(42, report.ExitCode);
		CollectionAssert.AreEqual(new[] { "ready", "stopping" }, report.Output.ToArray());
	}

	[TestMethod]
	[Timeout(120_000, CooperativeCancellation = true)]
	public async Task RunAsync_ASecondCancellationInTheSameHost_StopsTheChildGracefullyToo()
	{
		StopHostTestHelpers.Report report = await StopHostTestHelpers.RunAsync(
			"exit",
			s_generousPeriod,
			hostHasConsole: false,
			TestContext.CancellationToken,
			twice: true
		);

		Assert.IsTrue(report.StoppedGracefully);
		Assert.AreEqual(42, report.ExitCode);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(120_000, CooperativeCancellation = true)]
	[DataRow("forward-break", DisplayName = "a Ctrl+Break")]
	[DataRow("forward-ctrl-c", DisplayName = "a Ctrl+C beyond the one the host sent")]
	public async Task RunAsync_ChildThatForwardsTheStopToItsConsole_SparesTheHost(string mode)
	{
		// The forwarded event reaches every process that is attached to the console of the child, the host among them while it is
		// attached, and the host must not end. Its report line is the proof.
		StopHostTestHelpers.Report report = await StopHostTestHelpers.RunAsync(mode, s_generousPeriod, hostHasConsole: false, TestContext.CancellationToken);

		Assert.IsTrue(report.StoppedGracefully);
		Assert.AreEqual(42, report.ExitCode);
	}

	[TestMethod]
	[Timeout(120_000, CooperativeCancellation = true)]
	public async Task RunAsync_CanceledChildThatIgnoresTheRequest_IsTerminatedAfterThePeriod()
	{
		// The request reaches the child within a moment, and the child answers it with a line; the period is the liveness timeout of the
		// tests, so a loaded machine cannot make the kill come first.
		StopHostTestHelpers.Report report = await StopHostTestHelpers.RunAsync("ignore", s_generousPeriod, hostHasConsole: false, TestContext.CancellationToken);

		Assert.AreEqual("Canceled", report.Outcome);
		Assert.IsFalse(report.StoppedGracefully, "The child ignored the request, so the runner terminated it.");
		Assert.IsNotNull(report.ExitCode);
		Assert.AreNotEqual(42, report.ExitCode);
		CollectionAssert.Contains(report.Output.ToArray(), "ignored", "The request reached the child, which answered it and kept running.");
	}

	[TestMethod]
	[Timeout(120_000, CooperativeCancellation = true)]
	public async Task RunAsync_CanceledChildThatEndsAndLeavesADescendant_EndsTheDescendantAndKeepsTheOutput()
	{
		// The descendant shares the pipe of the child, so a run that left it alive would report no output after the drain period.
		StopHostTestHelpers.Report report = await StopHostTestHelpers.RunAsync("leave", s_generousPeriod, hostHasConsole: false, TestContext.CancellationToken);

		Assert.IsTrue(report.StoppedGracefully);
		Assert.AreEqual(42, report.ExitCode);
		Assert.AreEqual("ended", report.Descendant, "The run ends the descendants of a process that ended itself.");
		CollectionAssert.Contains(report.Output.ToArray(), "stopping", "The capture survived the descendant that held the pipe.");
	}

	[TestMethod]
	[Timeout(120_000, CooperativeCancellation = true)]
	public async Task RunAsync_CanceledWithAZeroPeriod_TerminatesAtOnceWithoutAskingTheChild()
	{
		StopHostTestHelpers.Report report = await StopHostTestHelpers.RunAsync("exit", TimeSpan.Zero, hostHasConsole: false, TestContext.CancellationToken);

		Assert.AreEqual("Canceled", report.Outcome);
		Assert.IsFalse(report.StoppedGracefully);
		Assert.IsNotNull(report.ExitCode);
		Assert.AreNotEqual(42, report.ExitCode, "A child that was never asked would not end itself with its own code.");
		CollectionAssert.DoesNotContain(report.Output.ToArray(), "stopping");
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(120_000, CooperativeCancellation = true)]
	public async Task RunAsync_CanceledByAHostWithAConsole_TerminatesTheChildAndSparesTheHost()
	{
		// A Ctrl+C on the console of the host would reach the host and everything that shares the console, so the runner sends none.
		// The report line is the proof that the host survived the run.
		StopHostTestHelpers.Report report = await StopHostTestHelpers.RunAsync("exit", s_generousPeriod, hostHasConsole: true, TestContext.CancellationToken);

		Assert.AreEqual("Canceled", report.Outcome);
		Assert.IsFalse(report.StoppedGracefully);
		Assert.AreNotEqual(42, report.ExitCode);
		CollectionAssert.DoesNotContain(report.Output.ToArray(), "stopping");
	}

	public required TestContext TestContext { get; set; }
}
