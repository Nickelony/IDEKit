namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>
/// Covers a background task: its problems publish at each end line, and each cycle replaces the one before it.
/// </summary>
[TestClass]
public sealed partial class TaskRunnerBackgroundTests
{
	private async Task<(List<TaskProblemSet> Published, TaskRunResult Result)> RunAsync(
		string[] lines,
		ProblemMatcher matcher,
		ProcessRunOutcome outcome = ProcessRunOutcome.Canceled
	)
	{
		var runner = new ScriptedProcessRunner(
			(request, _) =>
			{
				foreach (string line in lines)
					request.StandardOutputLineReceived?.Invoke(line);

				return Task.FromResult(new ProcessRunResult { Outcome = outcome, ExitCode = outcome == ProcessRunOutcome.Exited ? 0 : null });
			}
		);

		List<TaskProblemSet> published = [];
		TaskDefinition task = TestMatchers.Task(matcher) with { IsBackground = true };

		TaskRunResult result = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Task = task, ProblemsPublished = published.Add },
			TestContext.CancellationToken
		);

		return (published, result);
	}

	[TestMethod]
	public async Task RunAsync_EachEndLine_PublishesTheProblemsOfItsCycleAndTheNextCycleReplacesThem()
	{
		string[] output =
		[
			"[watch] start",
			"a.cs(1,2): error E1: first pass",
			"b.cs(3,4): warning W2: first pass too",
			"[watch] end",
			"[watch] start",
			"c.cs(5,6): error E3: second pass",
			"[watch] end",
			"[watch] start",
			"[watch] end",
		];

		(List<TaskProblemSet> published, TaskRunResult result) = await RunAsync(output, TestMatchers.Watching());

		Assert.HasCount(3, published);
		Assert.HasCount(2, published[0].Problems);
		Assert.AreEqual("E3", published[1].Problems.Single().Code);
		Assert.IsEmpty(published[2].Problems, "A cycle that finds nothing publishes an empty set, which clears the task.");
		Assert.IsTrue(published.All(set => set.TaskName == "check"));
		Assert.IsEmpty(result.Problems);
	}

	[TestMethod]
	public async Task RunAsync_TheCycleThatIsOpenWhenTheRunIsCanceled_IsDropped()
	{
		string[] output =
		[
			"[watch] start",
			"a.cs(1,2): error E1: complete pass",
			"[watch] end",
			"[watch] start",
			"b.cs(3,4): error E2: unfinished pass",
		];

		(List<TaskProblemSet> published, TaskRunResult result) = await RunAsync(output, TestMatchers.Watching());

		Assert.HasCount(1, published);
		Assert.AreEqual("E1", published[0].Problems.Single().Code);
		Assert.AreEqual("E1", result.Problems.Single().Code, "The result holds the last complete cycle.");
		Assert.AreEqual(TaskRunOutcome.Canceled, result.Outcome);
	}

	[TestMethod]
	public async Task RunAsync_ATaskWhoseToolExitsWithACycleOpen_DropsIt()
	{
		string[] output = ["[watch] start", "a.cs(1,2): error E1: unfinished pass"];

		(List<TaskProblemSet> published, TaskRunResult result) = await RunAsync(output, TestMatchers.Watching(), ProcessRunOutcome.Exited);

		Assert.IsEmpty(published);
		Assert.AreEqual(TaskRunOutcome.Exited, result.Outcome);
	}

	[TestMethod]
	public async Task RunAsync_LinesBeforeTheFirstBeginLine_AreNotMatched()
	{
		string[] output = ["a.cs(1,2): error E1: before any pass", "[watch] start", "b.cs(3,4): error E2: in a pass", "[watch] end"];

		(List<TaskProblemSet> published, _) = await RunAsync(output, TestMatchers.Watching());

		Assert.AreEqual("E2", published.Single().Problems.Single().Code);
	}

	[TestMethod]
	public async Task RunAsync_ActiveOnStart_MatchesFromTheFirstLine()
	{
		string[] output =
		[
			"a.cs(1,2): error E1: first pass has no begin line",
			"[watch] end",
			"[watch] start",
			"b.cs(3,4): error E2: second pass",
			"[watch] end",
		];

		(List<TaskProblemSet> published, _) = await RunAsync(output, TestMatchers.Watching(activeOnStart: true));

		Assert.HasCount(2, published);
		Assert.AreEqual("E1", published[0].Problems.Single().Code);
		Assert.AreEqual("E2", published[1].Problems.Single().Code);
	}

	[TestMethod]
	public async Task RunAsync_ABeginLineInsideACycle_StartsItOver()
	{
		string[] output = ["[watch] start", "a.cs(1,2): error E1: abandoned", "[watch] start", "b.cs(3,4): error E2: kept", "[watch] end"];

		(List<TaskProblemSet> published, _) = await RunAsync(output, TestMatchers.Watching());

		Assert.AreEqual("E2", published.Single().Problems.Single().Code);
	}

	[TestMethod]
	public async Task RunAsync_AnEndLineWithNoCycleOpen_PublishesNothing()
	{
		(List<TaskProblemSet> published, _) = await RunAsync(["[watch] end", "[watch] end"], TestMatchers.Watching());
		Assert.IsEmpty(published);
	}

	[TestMethod]
	public async Task RunAsync_AMarkerLine_IsNotReadAsAProblem()
	{
		ProblemMatcher matcher = TestMatchers.Watching() with { Patterns = [new ProblemPattern { Regex = WholeLineMessage() }] };

		(List<TaskProblemSet> published, _) = await RunAsync(["[watch] start", "one line", "[watch] end"], matcher);

		Assert.AreEqual("one line", published.Single().Problems.Single().Message);
	}

	[TestMethod]
	public async Task RunAsync_ACycle_StartsItsMultiLineSequencesAgain()
	{
		ProblemMatcher matcher = TestMatchers.Report() with
		{
			Background = new BackgroundPatternPair
			{
				Begin = PassLine(),
				End = DoneLine(),
			},
		};

		// The header of the first cycle never gets a problem line, so the problem line of the second cycle belongs to no file.
		string[] output = ["pass", "a.lua", "done", "pass", "  1:1  error  Orphan  orphan", "done"];

		(List<TaskProblemSet> published, _) = await RunAsync(output, matcher);

		Assert.HasCount(2, published);
		Assert.IsEmpty(published[1].Problems);
	}

	[TestMethod]
	public async Task RunAsync_ANonBackgroundTask_IgnoresTheCyclePatternsOfItsMatchers()
	{
		var runner = ScriptedProcessRunner.Printing(["a.cs(1,2): error E1: one", "[watch] end", "b.cs(3,4): error E2: two"]);
		List<TaskProblemSet> published = [];

		_ = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Task = TestMatchers.Task(TestMatchers.Watching()), ProblemsPublished = published.Add },
			TestContext.CancellationToken
		);

		Assert.HasCount(2, published.Single().Problems);
	}

	public required TestContext TestContext { get; set; }

	[GeneratedRegex("^(?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex WholeLineMessage();

	[GeneratedRegex("^pass$", RegexOptions.CultureInvariant)]
	private static partial Regex PassLine();

	[GeneratedRegex("^done$", RegexOptions.CultureInvariant)]
	private static partial Regex DoneLine();
}
