namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Verifies that a run hands output lines to the host while a real child process still runs, and that the capture
/// is unchanged.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class ProcessRunnerOutputStreamingTests
{
	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_StandardOutputLineCallback_ReceivesALineBeforeTheProcessExits()
	{
		var runner = new ProcessRunner();

		var lines = new List<string>();
		var firstLine = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<ProcessRunResult> run = runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.WriteLineThenWaitThenWriteLine("first", "second", TimeSpan.FromSeconds(3)),
				RedirectStandardOutput = true,
				Timeout = TimeSpan.FromSeconds(30),

				StandardOutputLineReceived = line =>
				{
					lock (lines)
						lines.Add(line);

					firstLine.TrySetResult(line);
				},
			},

			TestContext.CancellationToken
		);

		string received = await firstLine.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual("first", received);
		Assert.IsFalse(run.IsCompleted, "The line must arrive while the process still runs.");

		ProcessRunResult result = await run.ConfigureAwait(false);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);

		lock (lines)
			Assert.AreSequenceEqual(["first", "second"], lines);

		Assert.AreEqual("first", result.StandardOutput?.Split('\n')[0].Trim(), "The capture holds the output as before.");
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_StandardErrorLineCallback_ReceivesTheLinesOfStandardError()
	{
		var runner = new ProcessRunner();

		var lines = new List<string>();

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.WriteToStandardError("to the error stream"),
				RedirectStandardError = true,
				Timeout = TimeSpan.FromSeconds(30),

				StandardErrorLineReceived = line =>
				{
					lock (lines)
						lines.Add(line);
				},
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);

		lock (lines)
			Assert.AreEqual("to the error stream", Assert.ContainsSingle(lines).Trim());
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_ALineCallbackThatThrows_DoesNotStopTheRunOrTheCapture()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Echo("still captured"),
				RedirectStandardOutput = true,
				Timeout = TimeSpan.FromSeconds(30),
				StandardOutputLineReceived = static _ => throw new InvalidOperationException("The host failed."),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual("still captured", result.StandardOutput?.Trim());
	}

	public required TestContext TestContext { get; set; }
}
