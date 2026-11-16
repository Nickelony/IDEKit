namespace Nickelony.Toolkit.Tasks;

/// <summary>Holds the problems that one run of a task, or one cycle of a background task, found.</summary>
/// <param name="TaskName">The <see cref="TaskDefinition.Name"/> of the task.</param>
/// <param name="Problems">
/// The problems, in the order the tool printed them; an empty list says that the run found none.
/// </param>
/// <remarks>
/// A set replaces the previous set of the same task as a whole, so a host that lists problems removes the earlier ones
/// of the task and adds these. An empty set therefore clears the task.
/// </remarks>
public sealed record TaskProblemSet(string TaskName, IReadOnlyList<ProblemMatch> Problems);
