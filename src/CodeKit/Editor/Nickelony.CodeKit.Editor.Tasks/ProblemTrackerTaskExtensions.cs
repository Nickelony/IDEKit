using Nickelony.CodeKit.Editor.Problems;
using Nickelony.Toolkit.Tasks;

namespace Nickelony.CodeKit.Editor.Tasks;

/// <summary>Files the problems that a task found in a <see cref="ProblemTracker"/>.</summary>
public static class ProblemTrackerTaskExtensions
{
	/// <summary>
	/// Replaces the earlier problems of a task with the ones that one run, or one cycle of a background task, found.
	/// </summary>
	/// <param name="tracker">The tracker that lists the problems.</param>
	/// <param name="problems">
	/// The problems of the task, which <see cref="TaskRunRequest.ProblemsPublished"/> hands over.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="tracker"/> or <paramref name="problems"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The task name is the source of each problem, and the set replaces every problem of that source, so a problem
	/// that the tool stops reporting disappears and an empty set clears the task. A problem names its own file,
	/// and a problem with no file lists under the task name.
	/// </para>
	/// <para>
	/// The problems of the task live beside those that <see cref="ProblemTracker.SetDocumentProblems(Toolkit.LocalPaths.DocumentUri, IReadOnlyList{ProblemEntry})"/>
	/// sets for a document, and replace none of them. A line and a column become zero-based, and a problem with no end
	/// is an empty range at its start.
	/// </para>
	/// </remarks>
	public static void SetTaskProblems(this ProblemTracker tracker, TaskProblemSet problems)
	{
		ArgumentNullException.ThrowIfNull(tracker);
		ArgumentNullException.ThrowIfNull(problems);

		tracker.SetSourceProblems(
			problems.TaskName,
			[.. problems.Problems.Select(problem => TaskProblemConversion.ToEntry(problems.TaskName, problem))]
		);
	}
}
