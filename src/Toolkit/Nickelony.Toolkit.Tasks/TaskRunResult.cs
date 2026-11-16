namespace Nickelony.Toolkit.Tasks;

/// <summary>Holds how the run of a task ended, and the problems it published last.</summary>
public sealed record TaskRunResult
{
	private static readonly IReadOnlyList<ProblemMatch> s_noProblems = [];
	private static readonly IReadOnlyList<string> s_noNames = [];

	private IReadOnlyList<ProblemMatch> _problems = s_noProblems;
	private IReadOnlyList<string> _unresolvedVariables = s_noNames;

	/// <summary>How the run ended.</summary>
	public required TaskRunOutcome Outcome { get; init; }

	/// <summary>
	/// The exit code of the tool
	/// when <see cref="Outcome"/> is <see cref="TaskRunOutcome.Exited"/>; otherwise, <see langword="null"/>.
	/// </summary>
	public int? ExitCode { get; init; }

	/// <summary>Whether the tool exited with the exit code zero.</summary>
	public bool Succeeded => Outcome == TaskRunOutcome.Exited && ExitCode == 0;

	/// <summary>The problems of the last set the run published, or an empty list when it published none.</summary>
	/// <remarks>
	/// For a background task these are the problems of its last complete cycle.
	/// </remarks>
	public IReadOnlyList<ProblemMatch> Problems
	{
		get => _problems;
		init => _problems = value ?? s_noProblems;
	}

	/// <summary>
	/// The names of the variables that nothing defined, which <see cref="TaskRunOutcome.UnresolvedVariables"/> reports.
	/// </summary>
	public IReadOnlyList<string> UnresolvedVariables
	{
		get => _unresolvedVariables;
		init => _unresolvedVariables = value ?? s_noNames;
	}

	/// <summary>The exception that stopped the tool from starting, or <see langword="null"/> when it started.</summary>
	public Exception? Exception { get; init; }
}
