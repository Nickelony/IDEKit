using System.IO;
using System.Text.RegularExpressions;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Subprocess;
using Nickelony.Toolkit.Tasks;

namespace Nickelony.Samples;

/// <summary>
/// The tasks of the Run menu, which run the fake compiler through a <see cref="TaskRunner"/>.
/// </summary>
/// <remarks>
/// <para>
/// The tasks show the output in the Output tab and give its problems to the Problems tab, and one of them stays running
/// as a watch task.
/// </para>
/// <para>
/// The tool prints a problem in two forms, which the two matchers read:
/// <c>file(line,column): severity CODE: message</c> on one line, and a file name followed by an indented
/// line for each of its problems. The output of a run replaces the problems of its task as a whole, and each pass
/// of the watch task replaces the problems of the pass before it.
/// </para>
/// <para>
/// The runner calls back on a thread of the pool, so each line and each set of problems is posted to the UI thread,
/// in the order they arrived.
/// </para>
/// </remarks>
internal sealed partial class SampleTasks : IAsyncDisposable
{
	private readonly SampleFiles _files;
	private readonly SampleTabs _tabs;
	private readonly SamplePanels _panels;
	private readonly SampleOutputLog _outputLog;
	private readonly SampleStatusBar _statusBar;
	private readonly IUiDispatcher _dispatcher;
	private readonly TaskRunner _runner;

	private CancellationTokenSource? _watchCancellation;
	private Task? _watchRun;

	/// <param name="files">The files of the sample, whose folder is the workspace folder of every task.</param>
	/// <param name="tabs">The tabs, whose active file is the file of a task.</param>
	/// <param name="panels">Lists the problems that a task found.</param>
	/// <param name="outputLog">Shows the output of a task.</param>
	/// <param name="statusBar">Receives how a task ended.</param>
	/// <param name="dispatcher">The dispatcher of the UI thread, which every callback of a run is posted to.</param>
	internal SampleTasks(
		SampleFiles files,
		SampleTabs tabs,
		SamplePanels panels,
		SampleOutputLog outputLog,
		SampleStatusBar statusBar,
		IUiDispatcher dispatcher
	)
	{
		_files = files;
		_tabs = tabs;
		_panels = panels;
		_outputLog = outputLog;
		_statusBar = statusBar;
		_dispatcher = dispatcher;

		// A watch tool outlives the run that started it, so the process runner ends the descendants of the tool with the run.
		_runner = new TaskRunner(
			new ProcessRunner(new ProcessRunnerOptions { KillDescendantsWithRun = true }),
			reportFault: exception => dispatcher.Post(() => statusBar.Report($"A task callback failed: {exception.Message}"))
		);

		(string command, IReadOnlyList<string> leadingArguments) = FakeCompiler.FindCommand();

		Check = CreateTask(command, leadingArguments, name: "check", mode: FakeCompiler.CheckMode, target: "${workspaceFolder}", matcher: ReadFlat());
		Lint = CreateTask(command, leadingArguments, name: "lint", mode: FakeCompiler.LintMode, target: "${workspaceFolder}", matcher: ReadReport());
		CheckFile = CreateTask(command, leadingArguments, name: "check file", mode: FakeCompiler.CheckMode, target: "${file}", matcher: ReadFlat());

		Watch = CreateTask(
			command,
			leadingArguments,
			name: "watch",
			mode: FakeCompiler.WatchMode,
			target: "${workspaceFolder}",
			matcher: ReadFlatInCycles()
		) with
		{
			IsBackground = true,
		};
	}

	/// <summary>Raised on the UI thread after the watch task started or stopped.</summary>
	internal event EventHandler? WatchingChanged;

	/// <summary>Checks every Lua file of the folder and prints each finding on one line.</summary>
	internal TaskDefinition Check { get; }

	/// <summary>
	/// Lints every Lua file of the folder and prints each file once, with an indented line for each of its findings.
	/// </summary>
	internal TaskDefinition Lint { get; }

	/// <summary>Checks the file of the active tab, which the variable <c>${file}</c> names.</summary>
	internal TaskDefinition CheckFile { get; }

	/// <summary>Checks the folder again each time a file changes, until it is stopped.</summary>
	internal TaskDefinition Watch { get; }

	/// <summary>Whether the watch task is running.</summary>
	internal bool IsWatching => _watchRun is { IsCompleted: false };

	/// <summary>Runs a task to its end and reports how it ended.</summary>
	/// <param name="task">The task to run.</param>
	/// <param name="cancellationToken">A token that can cancel the run.</param>
	internal async Task RunAsync(TaskDefinition task, CancellationToken cancellationToken = default)
	{
		_statusBar.Report($"Running task: {task.Name}");
		_outputLog.Append($"> task {task.Name}", reveal: true);

		TaskRunResult result = await _runner.RunAsync(CreateRequest(task), cancellationToken);

		Report(task, result);
	}

	/// <summary>
	/// Starts the watch task and returns while it runs; a task that is already watching is left as it is.
	/// </summary>
	internal void StartWatch()
	{
		if (IsWatching)
			return;

		_watchCancellation?.Dispose();

		_watchCancellation = new CancellationTokenSource();
		_watchRun = RunAsync(Watch, _watchCancellation.Token);

		WatchingChanged?.Invoke(this, EventArgs.Empty);
		_ = ObserveWatchAsync(_watchRun);
	}

	/// <summary>Stops the watch task and waits for its tool to end.</summary>
	internal async Task StopWatchAsync()
	{
		if (_watchRun is not { } run || _watchCancellation is not { } cancellation)
			return;

		await cancellation.CancelAsync();
		await run;
	}

	public async ValueTask DisposeAsync()
	{
		await StopWatchAsync();
		_watchCancellation?.Dispose();
		_watchCancellation = null;
	}

	// The watch ends when its token is canceled or its tool exits, and either way the commands that start and stop it are enabled again.
	private async Task ObserveWatchAsync(Task run)
	{
		try
		{
			await run;
		}
		finally
		{
			WatchingChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	private TaskRunRequest CreateRequest(TaskDefinition task)
	{
		return new TaskRunRequest
		{
			Definition = task,

			Context = new TaskContext
			{
				WorkspaceFolderPath = _files.RootFolderPath,
				FilePath = _tabs.ActivePane is { IsUntitled: false } pane && File.Exists(pane.FilePath) ? pane.FilePath : null,
			},

			OutputLineReceived = line => _dispatcher.Post(() => _outputLog.Append(line, reveal: false)),
			ProblemsPublished = set => _dispatcher.Post(() => _panels.ShowTaskProblems(set, readText: _tabs.Panes.ReadText)),
		};
	}

	private void Report(TaskDefinition task, TaskRunResult result)
	{
		string text = result.Outcome switch
		{
			TaskRunOutcome.Exited =>
				$"Task {task.Name} finished with exit code {result.ExitCode}: {result.Problems.Count} {(result.Problems.Count == 1 ? "problem" : "problems")}",

			TaskRunOutcome.Canceled => $"Task {task.Name} stopped",

			TaskRunOutcome.UnresolvedVariables =>
				$"Task {task.Name} needs {string.Join(", ", result.UnresolvedVariables.Select(name => $"${{{name}}}"))}: open a file first",

			TaskRunOutcome.StartFailed => $"Task {task.Name} could not start: {result.Exception?.Message}",
			_ => $"Task {task.Name} ended: {result.Outcome}",
		};

		_outputLog.Append(text, reveal: false);
		_statusBar.Report(text);
	}

	private static TaskDefinition CreateTask(
		string command,
		IReadOnlyList<string> leadingArguments,
		string name,
		string mode,
		string target,
		ProblemMatcher matcher
	)
	{
		return new TaskDefinition
		{
			Name = name,
			Command = command,
			ArgumentList = [.. leadingArguments, mode, target],
			Matchers = [matcher],
		};
	}

	// A problem of the check tool is one line: file(line,column): severity CODE: message.
	private static ProblemMatcher ReadFlat() => new ProblemMatcher { Patterns = [new ProblemPattern { Regex = FlatLine() }] };

	// The lint tool prints a file name, then an indented line for each of its findings, which the second pattern repeats for.
	private static ProblemMatcher ReadReport()
	{
		return new ProblemMatcher
		{
			DefaultSeverity = ProblemSeverity.Warning,
			Patterns = [new ProblemPattern { Regex = ReportHeader() }, new ProblemPattern { Regex = ReportLine(), IsLoop = true }],
		};
	}

	// The watch tool prints the lines of the check tool between a begin line and an end line, and a pass replaces the one before it.
	private static ProblemMatcher ReadFlatInCycles()
	{
		return ReadFlat() with
		{
			Background = new BackgroundPatternPair { Begin = WatchBegin(), End = WatchEnd() },
		};
	}

	[GeneratedRegex(@"^(?<file>.+?)\((?<line>\d+),(?<column>\d+)\): (?<severity>\w+) (?<code>\S+): (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex FlatLine();

	[GeneratedRegex(@"^(?<file>\S.*)$", RegexOptions.CultureInvariant)]
	private static partial Regex ReportHeader();

	[GeneratedRegex(@"^\s+(?<line>\d+):(?<column>\d+)\s+(?<severity>\w+)\s+(?<message>.+?)\s{2,}(?<code>\S+)$", RegexOptions.CultureInvariant)]
	private static partial Regex ReportLine();

	[GeneratedRegex(@"^\[watch\] Starting compilation", RegexOptions.CultureInvariant)]
	private static partial Regex WatchBegin();

	[GeneratedRegex(@"^\[watch\] Found ", RegexOptions.CultureInvariant)]
	private static partial Regex WatchEnd();
}
