namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>
/// Covers a run against a real child process, so the streaming through the process runner is seen end to end.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class TaskRunnerRealProcessTests
{
	private static TaskDefinition ShellTask(string line, params ProblemMatcher[] matchers)
	{
		return OperatingSystem.IsWindows()
			? new TaskDefinition
			{
				Name = "echo",
				Command = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
				ArgumentList = ["/c", $"echo {line}"],
				Matchers = matchers,
			}
			: new TaskDefinition
			{
				Name = "echo",
				Command = "/bin/sh",
				ArgumentList = ["-c", $"echo \"{line}\""],
				Matchers = matchers,
			};
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task RunAsync_ARealTool_StreamsItsOutputThroughTheMatchers()
	{
		List<string> lines = [];
		List<TaskProblemSet> published = [];

		TaskRunResult result = await new TaskRunner().RunAsync(
			new TaskRunRequest
			{
				Definition = ShellTask("src.cs(7,3): warning W9: a real line", TestMatchers.Flat(Path.GetTempPath())),
				OutputLineReceived = lines.Add,
				ProblemsPublished = published.Add,
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(TaskRunOutcome.Exited, result.Outcome);
		Assert.IsTrue(result.Succeeded);
		Assert.AreEqual("src.cs(7,3): warning W9: a real line", lines.Single().Trim());

		ProblemMatch problem = published.Single().Problems.Single();

		Assert.AreEqual(ProblemSeverity.Warning, problem.Severity);
		Assert.AreEqual("W9", problem.Code);
		Assert.AreEqual(7, problem.LineNumber);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task RunAsync_AMissingTool_ReportsStartFailed()
	{
		var task = new TaskDefinition { Name = "missing", Command = Path.Combine(Path.GetTempPath(), $"nickelony-no-such-tool-{Guid.NewGuid():N}") };

		TaskRunResult result = await new TaskRunner().RunAsync(new TaskRunRequest { Definition = task }, TestContext.CancellationToken);

		Assert.AreEqual(TaskRunOutcome.StartFailed, result.Outcome);
		Assert.IsNotNull(result.Exception);
	}

	public required TestContext TestContext { get; set; }
}
