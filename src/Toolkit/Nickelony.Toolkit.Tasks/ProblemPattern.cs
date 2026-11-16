using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Describes one line of the output of a tool: a regular expression and the groups that hold the fields of a problem.
/// </summary>
/// <remarks>
/// <para>
/// Each <c>...Group</c>
/// member names a group of <see cref="Regex"/> by its name or by its number, such as <c>"file"</c> or <c>"2"</c>.
/// A member left <see langword="null"/> reads the group that is named like the field, so a regular
/// expression with the groups <c>(?&lt;file&gt;...)</c> and <c>(?&lt;line&gt;\d+)</c> needs no other setting:
/// the default names are <c>file</c>, <c>line</c>, <c>column</c>, <c>endLine</c>, <c>endColumn</c>, <c>severity</c>,
/// <c>code</c> and <c>message</c>. A group that did not take part in the match, or took no text, sets nothing.
/// </para>
/// <para>
/// A matcher checks each reference against the regular expression when it takes the pattern, so a name
/// that the expression lacks is rejected there.
/// </para>
/// </remarks>
public sealed record ProblemPattern
{
	/// <summary>
	/// The regular expression that matches one line, which the host builds with the options and the match timeout
	/// it wants.
	/// </summary>
	/// <remarks>
	/// A match that exceeds the timeout of the expression counts as no match.
	/// </remarks>
	public required Regex Regex { get; init; }

	/// <summary>
	/// Whether the pattern matches again and again after the lines before it matched, as the last pattern of a tool
	/// that prints a file name once and then each problem of the file.
	/// </summary>
	/// <remarks>
	/// Only the last of two or more patterns may loop, which <see cref="ProblemMatcher.Patterns"/> checks.
	/// </remarks>
	public bool IsLoop { get; init; }

	/// <summary>The group that holds the file name, as the tool printed it.</summary>
	public string? FileGroup { get; init; }

	/// <summary>The group that holds the line number where the problem starts.</summary>
	public string? LineGroup { get; init; }

	/// <summary>The group that holds the column where the problem starts.</summary>
	public string? ColumnGroup { get; init; }

	/// <summary>The group that holds the line number where the problem ends.</summary>
	public string? EndLineGroup { get; init; }

	/// <summary>The group that holds the column where the problem ends.</summary>
	public string? EndColumnGroup { get; init; }

	/// <summary>The group that holds the severity word, such as <c>error</c>, <c>warning</c> or <c>note</c>.</summary>
	public string? SeverityGroup { get; init; }

	/// <summary>The group that holds the code of the problem.</summary>
	public string? CodeGroup { get; init; }

	/// <summary>The group that holds the message.</summary>
	public string? MessageGroup { get; init; }
}
