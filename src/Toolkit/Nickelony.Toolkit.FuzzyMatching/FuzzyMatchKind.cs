namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>Specifies which part of a candidate a <see cref="FuzzyMatcher"/> matched, ordered from the weakest match to the strongest.</summary>
/// <remarks>
/// The set is closed. The kind classifies the sum of the bands of every piece of the query, so a query of several pieces reaches
/// <see cref="LabelPrefix"/> when the summed bands do, as the scorer of VS Code sums them. A host that ranks matches compares the kind first and the
/// score second, because a score alone lets a long match of a description outscore a match of a label.
/// </remarks>
public enum FuzzyMatchKind
{
	/// <summary>The query does not match the candidate. A <see cref="FuzzyMatch"/> never carries this kind.</summary>
	None = 0,

	/// <summary>The query matches the description, or the description and the label as one text, and no piece matches the label alone.</summary>
	Description = 1,

	/// <summary>The query matches the label.</summary>
	Label = 2,

	/// <summary>The label starts with the query.</summary>
	LabelPrefix = 3,

	/// <summary>In <see cref="FuzzyMatchMode.Path"/>, the query names the whole path of the candidate.</summary>
	Identity = 4,
}
