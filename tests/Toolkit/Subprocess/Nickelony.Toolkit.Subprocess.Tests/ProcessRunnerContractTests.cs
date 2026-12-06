namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Pins the split between waiting for an outcome (<see cref="IProcessRunner"/>) and driving a handle
/// (<see cref="IProcessLauncher"/>).
/// </summary>
[TestClass]
public sealed class ProcessRunnerContractTests
{
	[TestMethod]
	public void ProcessRunner_ImplementsBothInterfaces()
	{
		var runner = new ProcessRunner();

		Assert.IsInstanceOfType<IProcessRunner>(runner);
		Assert.IsInstanceOfType<IProcessLauncher>(runner);
	}

	[TestMethod]
	public async Task AFakeRunner_NeedsNoHandle()
	{
		IProcessRunner runner = new OutcomeOnlyRunner();

		ProcessRunResult result = await runner.RunAsync(new ProcessRunRequest { FileName = "tool" });

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
	}

	[TestMethod]
	public void ARunnerThatWritesOnlyRunAsync_AnswersRunThroughTheDefaultBody()
	{
		var runner = new OutcomeOnlyRunner();
		using var cancellation = new CancellationTokenSource();

		ProcessRunResult result = ((IProcessRunner)runner).Run(new ProcessRunRequest { FileName = "tool" }, cancellation.Token);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(1, runner.RunAsyncCalls);
		Assert.AreEqual(cancellation.Token, runner.LastToken);
	}

	[TestMethod]
	public void ARunnerWhoseRunAsyncFails_RethrowsTheExceptionFromRunUnwrapped()
	{
		var failure = new InvalidOperationException("The run failed.");
		IProcessRunner runner = new OutcomeOnlyRunner { Failure = failure };

		var thrown = Assert.ThrowsExactly<InvalidOperationException>(() => runner.Run(new ProcessRunRequest { FileName = "tool" }));

		Assert.AreSame(failure, thrown);
	}

	private sealed class OutcomeOnlyRunner : IProcessRunner
	{
		public int RunAsyncCalls { get; private set; }

		public Exception? Failure { get; init; }

		public CancellationToken LastToken { get; private set; }

		public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
		{
			RunAsyncCalls++;
			LastToken = cancellationToken;

			if (Failure is { } failure)
				return Task.FromException<ProcessRunResult>(failure);

			return Task.FromResult(new ProcessRunResult { Outcome = ProcessRunOutcome.Exited, ExitCode = 0 });
		}
	}
}
