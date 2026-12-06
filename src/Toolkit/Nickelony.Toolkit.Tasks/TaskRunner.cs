using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Runs the tool of a task, streams its output to the matchers of the task, and publishes the problems they find.
/// </summary>
/// <remarks>
/// <para>
/// The runner expands the variables of the task, starts the tool through an <see cref="IProcessRunner"/>
/// with both output streams redirected, and reads every line through the matchers while the tool runs.
/// Standard input is closed, so a tool that reads it sees the end of its input at once.
/// </para>
/// <para>
/// A run that cannot start reports it in the result and publishes nothing, so a failed start leaves the problems
/// of the run before it in place. The runner is safe to use from several threads, and each run keeps its own state.
/// </para>
/// </remarks>
public sealed class TaskRunner
{
	private readonly IProcessRunner _processRunner;
	private readonly Action<Exception> _reportFault;

	/// <summary>Creates a runner that starts tools through an <see cref="IProcessRunner"/>.</summary>
	/// <param name="processRunner">
	/// Starts the tool; <see langword="null"/> uses a new <see cref="ProcessRunner"/> with its defaults.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception that a callback of a request threw, on the thread-pool thread that ran the callback and one
	/// call at a time; it returns promptly and marshals to a UI thread itself. <see langword="null"/> drops it.
	/// </param>
	public TaskRunner(IProcessRunner? processRunner = null, Action<Exception>? reportFault = null)
	{
		_processRunner = processRunner ?? new ProcessRunner();
		_reportFault = reportFault ?? (static _ => { });
	}

	/// <summary>Runs a task until its tool exits or the token is canceled.</summary>
	/// <param name="request">The task, the values of its variables, and the callbacks.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the run, which is also how a host ends a background task.
	/// </param>
	/// <returns>A task that produces the result of the run.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The task is a background task, and none of its matchers has a <see cref="ProblemMatcher.Background"/> pair;
	/// the run is rejected before anything starts.
	/// </exception>
	/// <remarks>
	/// A token that is canceled is reported as <see cref="TaskRunOutcome.Canceled"/> after the tool and its descendants
	/// were asked to end.
	/// </remarks>
	public async Task<TaskRunResult> RunAsync(TaskRunRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		TaskDefinition task = request.Definition;

		if (task.IsBackground && !task.Matchers.Any(static matcher => matcher.Background is not null))
			throw new ArgumentException("A background task needs a matcher with begin and end patterns.", nameof(request));

		var expansion = new TaskExpansion(request.Context ?? new TaskContext());

		string command = expansion.Expand(task.Command);
		string[] arguments = [.. task.ArgumentList.Select(expansion.Expand)];
		string? workingDirectory = task.WorkingDirectory is { } folder ? expansion.Expand(folder) : expansion.Context.WorkspaceFolderPath;

		var environment = task.EnvironmentVariables.ToDictionary(pair => pair.Key, pair => expansion.Expand(pair.Value));

		(ProblemMatcher Matcher, string? BaseDirectory)[] matchers =
		[
			.. task.Matchers.Select(matcher =>
				(matcher.BaseDirectory is { } baseDirectory ? matcher with { BaseDirectory = expansion.Expand(baseDirectory) } : matcher, workingDirectory)
			),
		];

		if (expansion.UnresolvedVariables.Count > 0)
			return new TaskRunResult { Outcome = TaskRunOutcome.UnresolvedVariables, UnresolvedVariables = [.. expansion.UnresolvedVariables] };

		if (string.IsNullOrWhiteSpace(command))
		{
			return new TaskRunResult
			{
				Outcome = TaskRunOutcome.StartFailed,
				Exception = new ArgumentException("The command of the task is blank once its variables are expanded.", nameof(request)),
			};
		}

		var output = new TaskOutputSession(
			taskName: task.Name,
			isBackground: task.IsBackground,
			matchers,
			outputLineReceived: request.OutputLineReceived,
			problemsPublished: request.ProblemsPublished,
			reportFault: _reportFault
		);

		ProcessRunResult run = await _processRunner
			.RunAsync(
				new ProcessRunRequest
				{
					FileName = command,
					ArgumentList = arguments,
					WorkingDirectory = workingDirectory,
					EnvironmentVariables = environment,
					CreateNoWindow = true,
					CloseStandardInput = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					StandardOutputLineReceived = output.HandleLine,
					StandardErrorLineReceived = output.HandleLine,
				},

				cancellationToken
			)
			.ConfigureAwait(false);

		bool exited = run.Outcome == ProcessRunOutcome.Exited;
		IReadOnlyList<ProblemMatch> problems = output.Complete(exited);

		return new TaskRunResult
		{
			Outcome = run.Outcome switch
			{
				ProcessRunOutcome.Exited => TaskRunOutcome.Exited,
				ProcessRunOutcome.Canceled or ProcessRunOutcome.CanceledBeforeStart => TaskRunOutcome.Canceled,
				_ => TaskRunOutcome.StartFailed,
			},

			ExitCode = exited ? run.ExitCode : null,
			Problems = problems,
			Exception = run.Exception,
		};
	}
}
