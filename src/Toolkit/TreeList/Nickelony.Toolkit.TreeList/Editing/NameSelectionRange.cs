namespace Nickelony.Toolkit.TreeList;

/// <summary>A span of a name in the inline box, in UTF-16 code units.</summary>
/// <param name="Start">The zero-based start.</param>
/// <param name="Length">The length; zero places the caret.</param>
public readonly record struct NameSelectionRange(int Start, int Length);
