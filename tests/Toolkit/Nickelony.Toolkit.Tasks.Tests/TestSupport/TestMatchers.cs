namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>Builds the matchers that the tests share, one for each output format of the fake tools.</summary>
internal static class TestMatchers
{
	/// <summary>A tool that prints <c>file(line,column): severity CODE: message</c> on one line.</summary>
	public static ProblemMatcher Flat(string? rootPath = null)
	{
		return new()
		{
			FileRootPath = rootPath,

			Patterns =
			[
				new ProblemPattern
				{
					Regex = new Regex(@"^(?<file>[^(]+)\((?<line>\d+),(?<column>\d+)\): (?<severity>\w+) (?<code>\w+): (?<message>.+)$", RegexOptions.CultureInvariant),
				},
			],
		};
	}

	/// <summary>A tool that prints a file name once, then an indented line for each problem of the file, and a blank line after them.</summary>
	public static ProblemMatcher Report(string? rootPath = null)
	{
		return new()
		{
			FileRootPath = rootPath,

			Patterns =
			[
				new ProblemPattern { Regex = new Regex(@"^(?<file>\S.*)$", RegexOptions.CultureInvariant) },

				new ProblemPattern
				{
					IsLoop = true,
					Regex = new Regex(@"^\s+(?<line>\d+):(?<column>\d+)\s+(?<severity>\w+)\s+(?<message>.+?)\s{2,}(?<code>\S+)$", RegexOptions.CultureInvariant),
				},
			],
		};
	}

	/// <summary>A flat matcher whose tool also prints a begin line and an end line around each pass.</summary>
	public static ProblemMatcher Watching(bool activeOnStart = false)
	{
		return Flat() with
		{
			Background = new BackgroundPatternPair
			{
				Begin = new Regex(@"^\[watch\] start", RegexOptions.CultureInvariant),
				End = new Regex(@"^\[watch\] end", RegexOptions.CultureInvariant),
				ActiveOnStart = activeOnStart,
			},
		};
	}

	public static TaskDefinition Task(params ProblemMatcher[] matchers) => new() { Name = "check", Command = "tool", Matchers = matchers };
}
