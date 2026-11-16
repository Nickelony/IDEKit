using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.Tasks;

/// <summary>
/// Holds the two patterns that bracket one cycle of a background task: the line that starts it and the line
/// that ends it.
/// </summary>
/// <remarks>
/// A watch tool such as a compiler in watch mode never exits, so its output carries a begin line and an end
/// line around the problems of each pass. The problems between the two lines are one cycle, which replaces the problems
/// of the cycle before it.
/// </remarks>
public sealed record BackgroundPatternPair
{
	/// <summary>The pattern of the line that starts a cycle.</summary>
	public required Regex Begin { get; init; }

	/// <summary>The pattern of the line that ends a cycle.</summary>
	public required Regex End { get; init; }

	/// <summary>
	/// Whether a cycle is open when the tool starts, for a tool that prints no begin line before its first pass.
	/// </summary>
	/// <remarks>
	/// Without it, the lines before the first begin line are not matched.
	/// </remarks>
	public bool ActiveOnStart { get; init; }
}
