namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>One run of a text that a list draws in a single style: a piece of text and whether it is highlighted.</summary>
/// <param name="Text">The text of the run.</param>
/// <param name="IsHighlighted">
/// Whether the run is one that a highlight range marks, which a list draws emphasized, such as bold.
/// </param>
public readonly record struct HighlightRun(string Text, bool IsHighlighted);
