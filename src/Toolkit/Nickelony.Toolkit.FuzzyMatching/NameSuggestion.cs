namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>One known name that a typed name may have been meant for, and how many edits apart the two are.</summary>
/// <param name="Name">The known name, exactly as the host listed it.</param>
/// <param name="Distance">The edit distance from the typed name to <paramref name="Name"/>, where <c>0</c> is the same name.</param>
/// <remarks><see cref="NameSuggester.Suggest"/> returns these, nearest first.</remarks>
public sealed record NameSuggestion(string Name, int Distance);
