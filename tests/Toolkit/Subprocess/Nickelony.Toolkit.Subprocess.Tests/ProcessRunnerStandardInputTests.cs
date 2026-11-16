namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Verifies that a run feeds or closes the standard input of a real child process, and that a run
/// without either is unchanged.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class ProcessRunnerStandardInputTests
{
	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_StandardInputText_ReachesAChildThatReadsItsInputToTheEnd()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.CopyStandardInputToStandardOutput(),
				StandardInput = "fed through the input\n",
				RedirectStandardOutput = true,
				Timeout = TimeSpan.FromSeconds(30),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(0, result.ExitCode);
		Assert.AreEqual("fed through the input", result.StandardOutput?.Trim());
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public async Task RunAsync_StandardInputWithNonAsciiText_ReachesTheChildAsUtf8()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.CopyStandardInputToStandardOutput(),
				StandardInput = "\u00e9\n",
				RedirectStandardOutput = true,
				StandardOutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
				Timeout = TimeSpan.FromSeconds(30),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual("\u00e9", result.StandardOutput?.Trim());
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_ClosedStandardInput_EndsAChildThatReadsItsInputToTheEnd()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.CopyStandardInputToStandardOutput(),
				CloseStandardInput = true,
				RedirectStandardOutput = true,
				Timeout = TimeSpan.FromSeconds(30),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(0, result.ExitCode);
		Assert.AreEqual(string.Empty, result.StandardOutput?.Trim());
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_StandardInputTextForAChildThatNeverReadsIt_StillCompletes()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Echo("ignores its input"),
				StandardInput = new string('x', 1_000_000),
				RedirectStandardOutput = true,
				Timeout = TimeSpan.FromSeconds(30),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual("ignores its input", result.StandardOutput?.Trim());
	}

	[TestMethod]
	[Timeout(60_000, CooperativeCancellation = true)]
	public async Task RunAsync_WithoutAStandardInputMember_CapturesAsBefore()
	{
		var runner = new ProcessRunner();

		ProcessRunResult result = await runner.RunAsync(
			TestRequests.Default with
			{
				FileName = TestCommands.ShellFileName,
				RawArguments = TestCommands.Echo("unchanged"),
				RedirectStandardOutput = true,
				Timeout = TimeSpan.FromSeconds(30),
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(ProcessRunOutcome.Exited, result.Outcome);
		Assert.AreEqual("unchanged", result.StandardOutput?.Trim());
	}

	public required TestContext TestContext { get; set; }
}
