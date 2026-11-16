namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Describes how the output of a tool turns into problems: its patterns, the severity it assumes and where its file
/// names lead.
/// </summary>
/// <remarks>
/// <para>
/// A matcher is a description, so one instance serves any number of runs,
/// and <see cref="CreateSession"/> makes the object that reads the lines of one run. A tool that prints
/// a problem on one line takes one pattern. A tool that prints a file name once and then its problems takes two,
/// with <see cref="ProblemPattern.IsLoop"/> on the second, and a tool that prints the parts of one problem
/// on consecutive lines takes one pattern for each line.
/// </para>
/// <para>
/// A record compares its collections by reference, and a regular expression has no value equality, so two matchers
/// are equal only when they share their patterns.
/// </para>
/// </remarks>
public sealed record ProblemMatcher
{
	private IReadOnlyList<ProblemPattern> _patterns = [];
	private IReadOnlyList<ResolvedProblemPattern> _resolved = [];

	/// <summary>The patterns of the lines that make up one problem, in the order of the lines.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The list is empty or holds a <see langword="null"/> entry, a group reference names
	/// a group that its regular expression lacks, no pattern holds the message, or a pattern other than the last of two
	/// or more loops.
	/// </exception>
	/// <remarks>
	/// The list is copied when the matcher is constructed.
	/// </remarks>
	public required IReadOnlyList<ProblemPattern> Patterns
	{
		get => _patterns;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(Patterns));

			ProblemPattern[] patterns = [.. value];

			if (patterns.Length == 0 || patterns.Any(static pattern => pattern is null))
				throw new ArgumentException("The patterns name at least one pattern and none is null.", nameof(Patterns));

			ResolvedProblemPattern[] resolved = [.. patterns.Select(ResolvedProblemPattern.Resolve)];

			if (!resolved.Any(static pattern => pattern.HasMessage))
				throw new ArgumentException("No pattern holds the message of the problem.", nameof(Patterns));

			for (int index = 0; index < resolved.Length; index++)
			{
				if (resolved[index].IsLoop && (patterns.Length == 1 || index != resolved.Length - 1))
					throw new ArgumentException("Only the last of two or more patterns may loop.", nameof(Patterns));
			}

			_patterns = Array.AsReadOnly(patterns);
			_resolved = Array.AsReadOnly(resolved);
		}
	}

	/// <summary>
	/// The severity of a problem whose pattern gives none, or gives a word that no severity matches;
	/// <see cref="ProblemSeverity.Error"/> by default.
	/// </summary>
	public ProblemSeverity DefaultSeverity { get; init; } = ProblemSeverity.Error;

	/// <summary>
	/// How the file name of a problem is read; <see cref="ProblemFileLocationMode.Either"/> by default.
	/// </summary>
	public ProblemFileLocationMode FileLocation { get; init; } = ProblemFileLocationMode.Either;

	/// <summary>
	/// The folder that a relative file name is relative to, or <see langword="null"/> for the folder that the session
	/// is created with, which is the working directory of a task.
	/// </summary>
	public string? FileRootPath { get; init; }

	/// <summary>
	/// The patterns that bracket the cycles of a background task, or <see langword="null"/> for a matcher
	/// that has none.
	/// </summary>
	public BackgroundPatternPair? Background { get; init; }

	/// <summary>Creates the object that reads the lines of one run.</summary>
	/// <param name="defaultRootPath">
	/// The folder that a relative file name is relative to when <see cref="FileRootPath"/> is <see langword="null"/>.
	/// </param>
	/// <returns>A session that holds no state yet.</returns>
	public ProblemMatchSession CreateSession(string? defaultRootPath = null) => new(this, _resolved, FileRootPath ?? defaultRootPath);

	/// <summary>Finds every problem in the lines of one complete output.</summary>
	/// <param name="lines">The lines of the output, in order and without their line terminators.</param>
	/// <param name="defaultRootPath">
	/// The folder that a relative file name is relative to when <see cref="FileRootPath"/> is <see langword="null"/>.
	/// </param>
	/// <returns>The problems in the order of the lines, or an empty list when none matches.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="lines"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The method reads the problem patterns only, so a host that runs a compiler in its own process and holds
	/// the whole output reads it in one call, and a host that wants the cycles of a background tool runs the tool
	/// through <see cref="TaskRunner"/>.
	/// </remarks>
	public IReadOnlyList<ProblemMatch> FindProblems(IEnumerable<string> lines, string? defaultRootPath = null)
	{
		ArgumentNullException.ThrowIfNull(lines);

		ProblemMatchSession session = CreateSession(defaultRootPath);
		List<ProblemMatch> problems = [];

		foreach (string line in lines)
		{
			if (session.HandleLine(line) is { } problem)
				problems.Add(problem);
		}

		return problems;
	}
}
