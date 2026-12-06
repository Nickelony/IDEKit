using System.ComponentModel;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>
/// Covers a run of a task that is not a background task: the request to the process runner, the streaming of the lines
/// and the publishing.
/// </summary>
[TestClass]
public sealed class TaskRunnerTests
{
	private static readonly string s_folder = Path.Combine(Path.GetTempPath(), "Project");

	[TestMethod]
	public async Task RunAsync_ExpandsTheVariablesIntoTheProcessRequest()
	{
		var runner = ScriptedProcessRunner.Printing([]);

		var task = new TaskDefinition
		{
			Name = "build",
			Command = "${env:TOOLS}/compiler",
			ArgumentList = ["--in", "${file}", "--root=${workspaceFolder}", "${target}"],
			WorkingDirectory = "${workspaceFolder}/src",
			EnvironmentVariables = new Dictionary<string, string> { ["OUT"] = "${workspaceFolderBasename}.bin" },
		};

		var context = new TaskContext
		{
			WorkspaceFolderPath = s_folder,
			FilePath = Path.Combine(s_folder, "a.lua"),
			Variables = new Dictionary<string, string> { ["target"] = "net8.0" },
			EnvironmentVariables = new Dictionary<string, string> { ["TOOLS"] = "tools" },
		};

		TaskRunResult result = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Definition = task, Context = context },
			TestContext.CancellationToken
		);

		Assert.AreEqual(TaskRunOutcome.Exited, result.Outcome);

		ProcessRunRequest request = runner.Requests.Single();

		Assert.AreEqual("tools/compiler", request.FileName);
		Assert.AreSequenceEqual(["--in", Path.Combine(s_folder, "a.lua"), $"--root={s_folder}", "net8.0"], [.. request.ArgumentList]);

		Assert.AreEqual($"{s_folder}/src", request.WorkingDirectory);
		Assert.AreEqual("Project.bin", request.EnvironmentVariables["OUT"]);
	}

	[TestMethod]
	public async Task RunAsync_RedirectsBothStreamsAndClosesTheInput()
	{
		var runner = ScriptedProcessRunner.Printing([]);

		_ = await new TaskRunner(runner).RunAsync(new TaskRunRequest { Definition = TestMatchers.Task() }, TestContext.CancellationToken);

		ProcessRunRequest request = runner.Requests.Single();

		Assert.IsTrue(request.RedirectStandardOutput);
		Assert.IsTrue(request.RedirectStandardError);
		Assert.IsTrue(request.CloseStandardInput);
		Assert.IsTrue(request.CreateNoWindow);
		Assert.IsFalse(request.UseShellExecute);
	}

	[TestMethod]
	public async Task RunAsync_ATaskWithNoWorkingDirectory_RunsInTheWorkspaceFolder()
	{
		var runner = ScriptedProcessRunner.Printing([]);

		_ = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest
			{
				Definition = TestMatchers.Task(),
				Context = new TaskContext { WorkspaceFolderPath = s_folder },
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(s_folder, runner.Requests.Single().WorkingDirectory);
	}

	[TestMethod]
	public async Task RunAsync_NoWorkingDirectoryAnywhere_InheritsTheWorkingDirectoryOfTheHost()
	{
		var runner = ScriptedProcessRunner.Printing([]);

		_ = await new TaskRunner(runner).RunAsync(new TaskRunRequest { Definition = TestMatchers.Task() }, TestContext.CancellationToken);

		Assert.IsNull(runner.Requests.Single().WorkingDirectory);
	}

	[TestMethod]
	public async Task RunAsync_AnUndefinedVariable_StartsNothingAndNamesIt()
	{
		var runner = ScriptedProcessRunner.Printing([]);

		var task = new TaskDefinition
		{
			Name = "check",
			Command = "tool",
			ArgumentList = ["${file}", "${config:x}", "${file}"],
		};

		TaskRunResult result = await new TaskRunner(runner).RunAsync(new TaskRunRequest { Definition = task }, TestContext.CancellationToken);

		Assert.AreEqual(TaskRunOutcome.UnresolvedVariables, result.Outcome);
		Assert.AreSequenceEqual(["file", "config:x"], [.. result.UnresolvedVariables]);

		Assert.IsEmpty(runner.Requests);
		Assert.IsFalse(result.Succeeded);
	}

	[TestMethod]
	public async Task RunAsync_AnUndefinedVariableInAMatcherFolder_StartsNothing()
	{
		var runner = ScriptedProcessRunner.Printing([]);

		TaskRunResult result = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Definition = TestMatchers.Task(TestMatchers.Flat("${workspaceFolder}/src")) },
			TestContext.CancellationToken
		);

		Assert.AreEqual(TaskRunOutcome.UnresolvedVariables, result.Outcome);
		Assert.IsEmpty(runner.Requests);
	}

	[TestMethod]
	public async Task RunAsync_ACommandThatIsBlankOnceExpanded_FailsToStart()
	{
		var runner = ScriptedProcessRunner.Printing([]);
		var task = new TaskDefinition { Name = "check", Command = "${env:TASKS_TEST_ABSENT}" };
		var context = new TaskContext { EnvironmentVariables = new Dictionary<string, string>() };

		TaskRunResult result = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Definition = task, Context = context },
			TestContext.CancellationToken
		);

		Assert.AreEqual(TaskRunOutcome.StartFailed, result.Outcome);
		Assert.IsInstanceOfType<ArgumentException>(result.Exception);
		Assert.IsEmpty(runner.Requests);
	}

	[TestMethod]
	public async Task RunAsync_Output_PublishesAllTheProblemsOnceWhenTheToolExits()
	{
		var runner = ScriptedProcessRunner.Printing(
			["Building...", "a.cs(1,2): warning W1: first", "b.cs(3,4): error E2: second", "Done."],
			exitCode: 1
		);

		List<TaskProblemSet> published = [];

		TaskRunResult result = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Definition = TestMatchers.Task(TestMatchers.Flat(s_folder)), ProblemsPublished = published.Add },
			TestContext.CancellationToken
		);

		TaskProblemSet set = published.Single();

		Assert.AreEqual("check", set.TaskName);
		Assert.HasCount(2, set.Problems);
		Assert.AreEqual("first", set.Problems[0].Message);
		Assert.AreEqual(LocalPath.Normalize(Path.Combine(s_folder, "b.cs")), set.Problems[1].FilePath);
		Assert.AreEqual(TaskRunOutcome.Exited, result.Outcome);
		Assert.AreEqual(1, result.ExitCode);
		Assert.IsFalse(result.Succeeded);
		Assert.HasCount(2, result.Problems);
	}

	[TestMethod]
	public async Task RunAsync_AToolThatFindsNothing_PublishesAnEmptySetSoTheEarlierProblemsGo()
	{
		var runner = ScriptedProcessRunner.Printing(["Built.", "All good."]);
		List<TaskProblemSet> published = [];

		TaskRunResult result = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Definition = TestMatchers.Task(TestMatchers.Flat()), ProblemsPublished = published.Add },
			TestContext.CancellationToken
		);

		Assert.IsEmpty(published.Single().Problems);
		Assert.IsEmpty(result.Problems);
		Assert.IsTrue(result.Succeeded);
	}

	[TestMethod]
	public async Task RunAsync_Lines_ReachEveryMatcherAndTheOutputCallbackInOrder()
	{
		var runner = new ScriptedProcessRunner(
			(request, _) =>
			{
				request.StandardOutputLineReceived?.Invoke("a.cs(1,2): warning W1: flat");
				request.StandardErrorLineReceived?.Invoke("b.lua");
				request.StandardErrorLineReceived?.Invoke("  4:1  error  report problem  R1");

				return Task.FromResult(new ProcessRunResult { Outcome = ProcessRunOutcome.Exited, ExitCode = 0 });
			}
		);

		List<string> lines = [];
		List<TaskProblemSet> published = [];

		_ = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest
			{
				Definition = TestMatchers.Task(TestMatchers.Flat(), TestMatchers.Report()),
				OutputLineReceived = lines.Add,
				ProblemsPublished = published.Add,
			},

			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["a.cs(1,2): warning W1: flat", "b.lua", "  4:1  error  report problem  R1"], lines);

		Assert.HasCount(2, published.Single().Problems);
		Assert.AreEqual("W1", published.Single().Problems[0].Code);
		Assert.AreEqual("R1", published.Single().Problems[1].Code);
	}

	[TestMethod]
	public async Task RunAsync_AMatcherWithItsOwnFolder_ReadsRelativeNamesAgainstItAfterExpandingIt()
	{
		var runner = ScriptedProcessRunner.Printing(["a.cs(1,2): error E1: text"]);
		List<TaskProblemSet> published = [];

		_ = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest
			{
				Definition = TestMatchers.Task(TestMatchers.Flat("${workspaceFolder}/src")),
				Context = new TaskContext { WorkspaceFolderPath = s_folder },
				ProblemsPublished = published.Add,
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(s_folder, "src", "a.cs")), published.Single().Problems.Single().FilePath);
	}

	[TestMethod]
	public async Task RunAsync_AMatcherWithNoFolder_ReadsRelativeNamesAgainstTheWorkingDirectory()
	{
		var runner = ScriptedProcessRunner.Printing(["a.cs(1,2): error E1: text"]);
		TaskDefinition task = TestMatchers.Task(TestMatchers.Flat()) with { WorkingDirectory = Path.Combine(s_folder, "work") };

		List<TaskProblemSet> published = [];

		_ = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Definition = task, ProblemsPublished = published.Add },
			TestContext.CancellationToken
		);

		Assert.AreEqual(LocalPath.Normalize(Path.Combine(s_folder, "work", "a.cs")), published.Single().Problems.Single().FilePath);
	}

	[TestMethod]
	public async Task RunAsync_ACanceledRun_PublishesNothingAndReportsTheCancellation()
	{
		using var canceled = new CancellationTokenSource();

		var runner = new ScriptedProcessRunner(
			async (request, token) =>
			{
				request.StandardOutputLineReceived?.Invoke("a.cs(1,2): error E1: half of a run");
				await canceled.CancelAsync();

				return new ProcessRunResult { Outcome = ProcessRunOutcome.Canceled };
			}
		);

		List<TaskProblemSet> published = [];

		TaskRunResult result = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Definition = TestMatchers.Task(TestMatchers.Flat()), ProblemsPublished = published.Add },
			canceled.Token
		);

		Assert.AreEqual(TaskRunOutcome.Canceled, result.Outcome);
		Assert.IsNull(result.ExitCode);
		Assert.IsEmpty(published);
		Assert.IsEmpty(result.Problems);
		Assert.IsFalse(result.Succeeded);
	}

	[TestMethod]
	public async Task RunAsync_ATokenCanceledBeforeTheStart_ReportsTheCancellation()
	{
		var runner = new ScriptedProcessRunner((_, _) => Task.FromResult(new ProcessRunResult { Outcome = ProcessRunOutcome.CanceledBeforeStart }));

		TaskRunResult result = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Definition = TestMatchers.Task() },
			new CancellationToken(canceled: true)
		);

		Assert.AreEqual(TaskRunOutcome.Canceled, result.Outcome);
	}

	[TestMethod]
	public async Task RunAsync_ToolThatCannotStart_PublishesNothingAndKeepsTheException()
	{
		var failure = new Win32Exception("not found");

		var runner = new ScriptedProcessRunner(
			(_, _) => Task.FromResult(new ProcessRunResult { Outcome = ProcessRunOutcome.StartFailed, Exception = failure })
		);

		List<TaskProblemSet> published = [];

		TaskRunResult result = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest { Definition = TestMatchers.Task(TestMatchers.Flat()), ProblemsPublished = published.Add },
			TestContext.CancellationToken
		);

		Assert.AreEqual(TaskRunOutcome.StartFailed, result.Outcome);
		Assert.AreSame(failure, result.Exception);
		Assert.IsEmpty(published);
	}

	[TestMethod]
	public async Task RunAsync_ACallbackThatThrows_DoesNotStopTheRunAndGoesToTheFaultReport()
	{
		var runner = ScriptedProcessRunner.Printing(["a.cs(1,2): error E1: first", "b.cs(3,4): error E2: second"]);

		List<Exception> faults = [];
		int lines = 0;

		TaskRunResult result = await new TaskRunner(runner, faults.Add).RunAsync(
			new TaskRunRequest
			{
				Definition = TestMatchers.Task(TestMatchers.Flat()),
				OutputLineReceived = _ => throw new InvalidOperationException($"line {++lines}"),
				ProblemsPublished = _ => throw new InvalidOperationException("published"),
			},

			TestContext.CancellationToken
		);

		Assert.HasCount(2, result.Problems);
		Assert.HasCount(3, faults);
		Assert.AreEqual("line 1", faults[0].Message);
		Assert.AreEqual("line 2", faults[1].Message);
		Assert.AreEqual("published", faults[2].Message);
	}

	[TestMethod]
	public async Task RunAsync_ACallbackThatThrows_ReportsItsFaultOnTheThreadOfTheCallback()
	{
		var runner = ScriptedProcessRunner.Printing(["one", "two"]);

		List<int> callbackThreads = [];
		List<int> faultThreads = [];

		_ = await new TaskRunner(runner, _ => faultThreads.Add(Environment.CurrentManagedThreadId)).RunAsync(
			new TaskRunRequest
			{
				Definition = TestMatchers.Task(),

				OutputLineReceived = _ =>
				{
					callbackThreads.Add(Environment.CurrentManagedThreadId);
					throw new InvalidOperationException("line");
				},
			},

			TestContext.CancellationToken
		);

		Assert.HasCount(2, faultThreads);
		Assert.AreSequenceEqual(callbackThreads, faultThreads);
	}

	[TestMethod]
	public async Task RunAsync_ATaskWithNoMatcher_StillStreamsItsOutput()
	{
		var runner = ScriptedProcessRunner.Printing(["one", "two"]);

		List<string> lines = [];
		List<TaskProblemSet> published = [];

		_ = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest
			{
				Definition = TestMatchers.Task(),
				OutputLineReceived = lines.Add,
				ProblemsPublished = published.Add,
			},

			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["one", "two"], lines);
		Assert.IsEmpty(published.Single().Problems);
	}

	[TestMethod]
	public async Task RunAsync_TwoStreams_ReachTheCallbacksOneLineAtATime()
	{
		int inside = 0;
		int overlaps = 0;
		int received = 0;

		var runner = new ScriptedProcessRunner(
			async (request, token) =>
			{
				var standardOutput = Task.Run(() => Feed(request.StandardOutputLineReceived!, "out"), token);
				var standardError = Task.Run(() => Feed(request.StandardErrorLineReceived!, "err"), token);

				await Task.WhenAll(standardOutput, standardError);

				return new ProcessRunResult { Outcome = ProcessRunOutcome.Exited, ExitCode = 0 };
			}
		);

		_ = await new TaskRunner(runner).RunAsync(
			new TaskRunRequest
			{
				Definition = TestMatchers.Task(TestMatchers.Flat()),

				OutputLineReceived = _ =>
				{
					if (Interlocked.Increment(ref inside) > 1)
						Interlocked.Increment(ref overlaps);

					Thread.SpinWait(200);
					received++;
					Interlocked.Decrement(ref inside);
				},
			},

			TestContext.CancellationToken
		);

		Assert.AreEqual(0, overlaps);
		Assert.AreEqual(400, received);

		static void Feed(Action<string> callback, string stream)
		{
			for (int index = 0; index < 200; index++)
				callback($"{stream} {index}");
		}
	}

	[TestMethod]
	public async Task RunAsync_ANullRequest_Throws()
	{
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			new TaskRunner(ScriptedProcessRunner.Printing([])).RunAsync(null!, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task RunAsync_ABackgroundTaskWithNoCyclePatterns_IsRejectedBeforeAnythingStarts()
	{
		var runner = ScriptedProcessRunner.Printing([]);
		TaskDefinition task = TestMatchers.Task(TestMatchers.Flat()) with { IsBackground = true };

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			new TaskRunner(runner).RunAsync(new TaskRunRequest { Definition = task }, TestContext.CancellationToken)
		);

		Assert.IsEmpty(runner.Requests);
	}

	public required TestContext TestContext { get; set; }
}
