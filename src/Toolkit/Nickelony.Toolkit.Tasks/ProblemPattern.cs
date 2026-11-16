using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Describes one line of the output of a tool: a regular expression and the groups that hold the fields of a problem.
/// </summary>
/// <remarks>
/// <para>
/// Each <c>...Group</c> member names a group of <see cref="Regex"/> by its name or by its number,
/// such as <c>"file"</c> or <c>"2"</c>. A member left <see langword="null"/> reads the group that is named
/// like the field, so a regular expression with the groups <c>(?&lt;file&gt;...)</c> and <c>(?&lt;line&gt;\d+)</c>
/// needs no other setting.
/// </para>
/// <para>
/// The default names are <c>file</c>, <c>line</c>, <c>column</c>, <c>endLine</c>, <c>endColumn</c>, <c>severity</c>,
/// <c>code</c>, and <c>message</c>. A group that did not take part in the match, or took no text, sets nothing.
/// </para>
/// <para>
/// A matcher checks each reference against the regular expression
/// when its <see cref="ProblemMatcher.Patterns"/> are set, so a name that the expression lacks is rejected there.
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
	/// Whether the pattern matches again on each following line once the patterns before it matched;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// A tool that prints a file name once and then each problem of the file needs a loop on its last pattern.
	/// Only the last of two or more patterns may loop, which <see cref="ProblemMatcher.Patterns"/> checks.
	/// </remarks>
	public bool IsLoop { get; init; }

	/// <summary>
	/// The name or number of the group that holds the file name,
	/// as the tool printed it; <see langword="null"/> reads the group named <c>file</c>.
	/// </summary>
	public string? FileGroup { get; init; }

	/// <summary>
	/// The name or number of the group that holds the line number where the problem starts;
	/// <see langword="null"/> reads the group named <c>line</c>.
	/// </summary>
	public string? LineGroup { get; init; }

	/// <summary>
	/// The name or number of the group that holds the column where the problem starts;
	/// <see langword="null"/> reads the group named <c>column</c>.
	/// </summary>
	public string? ColumnGroup { get; init; }

	/// <summary>
	/// The name or number of the group that holds the line number where the problem ends;
	/// <see langword="null"/> reads the group named <c>endLine</c>.
	/// </summary>
	public string? EndLineGroup { get; init; }

	/// <summary>
	/// The name or number of the group that holds the column where the problem ends;
	/// <see langword="null"/> reads the group named <c>endColumn</c>.
	/// </summary>
	public string? EndColumnGroup { get; init; }

	/// <summary>
	/// The name or number of the group that holds
	/// the severity word, such as <c>error</c>, <c>warning</c>, or <c>note</c>; <see langword="null"/> reads the group
	/// named <c>severity</c>.
	/// </summary>
	public string? SeverityGroup { get; init; }

	/// <summary>
	/// The name or number of the group that holds the code of the problem; <see langword="null"/> reads the group
	/// named <c>code</c>.
	/// </summary>
	public string? CodeGroup { get; init; }

	/// <summary>
	/// The name or number of the group that holds the message; <see langword="null"/> reads the group
	/// named <c>message</c>.
	/// </summary>
	public string? MessageGroup { get; init; }
}
