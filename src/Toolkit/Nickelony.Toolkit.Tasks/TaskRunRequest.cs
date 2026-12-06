namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Describes one run of a task: the definition, the values of its variables, and the callbacks that follow the run.
/// </summary>
/// <remarks>
/// A callback runs on a thread-pool thread, one call at a time and in order. <see cref="OutputLineReceived"/> runs on the
/// thread that drains the output, <see cref="ProblemsPublished"/> runs there for each cycle of a background task, and a
/// task that is not a background task publishes on the thread that ends the run:
/// <list type="bullet">
/// <item>
/// <description>
/// A callback returns promptly, because the run waits for it: the thread that calls it drains the pipe or ends the run.
/// </description>
/// </item>
/// <item>
/// <description>
/// A callback that throws does not stop the run, and its exception goes to the <c>reportFault</c> action
/// that the <see cref="TaskRunner"/> was constructed with.
/// </description>
/// </item>
/// <item><description>A host that touches a UI marshals to its UI thread.</description></item>
/// </list>
/// </remarks>
public sealed record TaskRunRequest
{
	/// <summary>The task to run.</summary>
	public required TaskDefinition Definition { get; init; }

	/// <summary>
	/// The values that the variables of the task read, or <see langword="null"/> for a context that holds none.
	/// </summary>
	public TaskContext? Context { get; init; }

	/// <summary>
	/// Receives each line the tool writes to its standard output or standard error,
	/// before the matchers read it; <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// The line has no line terminator, and a host that shows the output of the task shows these lines.
	/// </remarks>
	public Action<string>? OutputLineReceived { get; init; }

	/// <summary>
	/// Receives the problems of a run when its tool exits, or of each cycle of a background task at its end line;
	/// <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The set replaces the previous set of the task as a whole. A run that ends because its token was canceled
	/// publishes no set at its end, because the output it read is incomplete, so the problems that the host held
	/// before the cancellation stay, including the complete cycles that a background task published.
	/// </para>
	/// <para>
	/// A task that is not a background task publishes once, when the tool exits,
	/// whatever its exit code is. A background task publishes at each end line of its matchers, and it drops the cycle
	/// that is open when the run ends.
	/// </para>
	/// </remarks>
	public Action<TaskProblemSet>? ProblemsPublished { get; init; }
}
