using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Holds the two patterns that bracket one cycle of a background task: the line that starts it and the line
/// that ends it.
/// </summary>
/// <remarks>
/// A watch tool, such as a compiler in watch mode, never exits, so its output carries a begin line and an end
/// line around the problems of each pass. The problems between the two lines are one cycle, which replaces the problems
/// of the cycle before it.
/// </remarks>
public sealed record BackgroundPatternPair
{
	/// <summary>
	/// The pattern that a line matches to start a cycle, which discards the problems of an open cycle.
	/// </summary>
	public required Regex Begin { get; init; }

	/// <summary>The pattern that a line matches to end a cycle, which publishes the cycle when one is open.</summary>
	public required Regex End { get; init; }

	/// <summary>
	/// Whether a cycle is open when the tool starts, for a tool that prints no begin line before its first pass;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// While it is <see langword="false"/>, the matchers do not read the lines before the first begin line.
	/// </remarks>
	public bool ActiveOnStart { get; init; }
}
