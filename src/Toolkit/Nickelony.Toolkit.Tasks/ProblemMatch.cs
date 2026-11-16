namespace Nickelony.Toolkit.Tasks;

/// <summary>Describes one problem that a matcher found in the output of a tool.</summary>
/// <param name="Severity">How serious the problem is.</param>
/// <param name="Message">What the tool said is wrong.</param>
/// <remarks>
/// A line and a column are one-based, as a tool prints them, and a column counts UTF-16 code units. A member the tool
/// did not print is <see langword="null"/>, so a problem with no line is about the whole file, and a problem
/// with no file is about the run.
/// </remarks>
public sealed record ProblemMatch(ProblemSeverity Severity, string Message)
{
	/// <summary>
	/// The normalized full path of the file, or <see langword="null"/> when the tool named none or the file location
	/// rule found none.
	/// </summary>
	public string? FilePath { get; init; }

	/// <summary>The line the problem starts on, counted from 1.</summary>
	public int? LineNumber { get; init; }

	/// <summary>The column the problem starts at, counted from 1.</summary>
	public int? ColumnNumber { get; init; }

	/// <summary>The line the problem ends on, counted from 1.</summary>
	public int? EndLineNumber { get; init; }

	/// <summary>The column the problem ends at, counted from 1.</summary>
	public int? EndColumnNumber { get; init; }

	/// <summary>
	/// The code the tool gave the problem, such as <c>CS0103</c>; <see langword="null"/> when it gave none.
	/// </summary>
	public string? Code { get; init; }
}
