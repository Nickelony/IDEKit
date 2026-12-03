namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>Builds the matchers that the tests share, one for each output format of the fake tools.</summary>
internal static partial class TestMatchers
{
	/// <summary>A tool that prints <c>file(line,column): severity CODE: message</c> on one line.</summary>
	public static ProblemMatcher Flat(string? baseDirectory = null) =>
		new() { BaseDirectory = baseDirectory, Patterns = [new ProblemPattern { Regex = CompilerDiagnostic() }] };

	/// <summary>
	/// A tool that prints a file name once, then an indented line for each problem of the file, and a blank line
	/// after them.
	/// </summary>
	public static ProblemMatcher Report(string? baseDirectory = null)
	{
		return new()
		{
			BaseDirectory = baseDirectory,
			Patterns = [new ProblemPattern { Regex = FileHeading() }, new ProblemPattern { IsLoop = true, Regex = LintFinding() }],
		};
	}

	/// <summary>A flat matcher whose tool also prints a begin line and an end line around each pass.</summary>
	public static ProblemMatcher Watching(bool activeOnStart = false)
	{
		return Flat() with
		{
			Background = new BackgroundPatternPair
			{
				Begin = WatchStart(),
				End = WatchEnd(),
				ActiveOnStart = activeOnStart,
			},
		};
	}

	public static TaskDefinition Task(params ProblemMatcher[] matchers)
	{
		return new()
		{
			Name = "check",
			Command = "tool",
			Matchers = matchers,
		};
	}

	[GeneratedRegex(@"^(?<file>[^(]+)\((?<line>\d+),(?<column>\d+)\): (?<severity>\w+) (?<code>\w+): (?<message>.+)$", RegexOptions.CultureInvariant)]
	private static partial Regex CompilerDiagnostic();

	[GeneratedRegex(@"^(?<file>\S.*)$", RegexOptions.CultureInvariant)]
	private static partial Regex FileHeading();

	[GeneratedRegex(@"^\s+(?<line>\d+):(?<column>\d+)\s+(?<severity>\w+)\s+(?<message>.+?)\s{2,}(?<code>\S+)$", RegexOptions.CultureInvariant)]
	private static partial Regex LintFinding();

	[GeneratedRegex(@"^\[watch\] start", RegexOptions.CultureInvariant)]
	private static partial Regex WatchStart();

	[GeneratedRegex(@"^\[watch\] end", RegexOptions.CultureInvariant)]
	private static partial Regex WatchEnd();
}
