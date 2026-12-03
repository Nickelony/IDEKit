namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Describes how the output of a tool turns into problems: the patterns that read its lines, the severity to assume,
/// and how its file names become paths.
/// </summary>
/// <remarks>
/// <para>
/// A matcher is a description, so one instance serves any number of runs, and <see cref="CreateSession"/> makes
/// the object that reads the lines of one run. The number of patterns follows the output of the tool:
/// </para>
/// <list type="bullet">
/// <item><description>A tool that prints a problem on one line needs one pattern.</description></item>
/// <item>
/// <description>
/// A tool that prints a file name once and then its problems needs two,
/// with <see cref="ProblemPattern.IsLoop"/> on the second.
/// </description>
/// </item>
/// <item>
/// <description>
/// A tool that prints the parts of one problem on consecutive lines needs one pattern for each line.
/// </description>
/// </item>
/// </list>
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
	/// One of these holds:
	/// <list type="bullet">
	/// <item><description>The list is empty or holds a <see langword="null"/> entry.</description></item>
	/// <item><description>A group reference names a group that its regular expression lacks.</description></item>
	/// <item><description>No pattern holds the message.</description></item>
	/// <item><description>A pattern loops and is not the last of two or more patterns.</description></item>
	/// </list>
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
	/// The severity of a problem whose pattern gives none, or gives a word that names no severity;
	/// defaults to <see cref="ProblemSeverity.Error"/>.
	/// </summary>
	public ProblemSeverity DefaultSeverity { get; init; } = ProblemSeverity.Error;

	/// <summary>
	/// How the file name of a problem is read; defaults to <see cref="ProblemFileLocationMode.AutoDetect"/>.
	/// </summary>
	public ProblemFileLocationMode FileLocation { get; init; } = ProblemFileLocationMode.AutoDetect;

	/// <summary>
	/// The folder that a relative file name is relative to; <see langword="null"/> uses the folder
	/// that <see cref="CreateSession"/> receives, which a task sets to its working directory.
	/// </summary>
	public string? BaseDirectory { get; init; }

	/// <summary>
	/// The patterns that bracket the cycles of a background task, or <see langword="null"/> for a matcher
	/// that has none.
	/// </summary>
	public BackgroundPatternPair? Background { get; init; }

	/// <summary>Creates the object that reads the lines of one run.</summary>
	/// <param name="defaultBaseDirectory">
	/// The folder that a relative file name is relative to when <see cref="BaseDirectory"/> is <see langword="null"/>.
	/// </param>
	/// <returns>A session that holds no state yet.</returns>
	public ProblemMatchSession CreateSession(string? defaultBaseDirectory = null) => new(this, _resolved, BaseDirectory ?? defaultBaseDirectory);

	/// <summary>Finds every problem in the lines of one complete output.</summary>
	/// <param name="lines">The lines of the output, in order and without their line terminators.</param>
	/// <param name="defaultBaseDirectory">
	/// The folder that a relative file name is relative to when <see cref="BaseDirectory"/> is <see langword="null"/>.
	/// </param>
	/// <returns>The problems in the order of the lines, or an empty list when none matches.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="lines"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The method reads the problem patterns only, so it knows no cycles. A host that holds the whole output
	/// of a compiler it ran in its own process reads it in one call, and a host that wants the cycles of a background
	/// tool runs the tool through <see cref="TaskRunner"/>.
	/// </remarks>
	public IReadOnlyList<ProblemMatch> FindProblems(IEnumerable<string> lines, string? defaultBaseDirectory = null)
	{
		ArgumentNullException.ThrowIfNull(lines);

		ProblemMatchSession session = CreateSession(defaultBaseDirectory);
		List<ProblemMatch> problems = [];

		foreach (string line in lines)
		{
			if (session.HandleLine(line) is { } problem)
				problems.Add(problem);
		}

		return problems;
	}
}
