namespace Nickelony.Toolkit.TreeList;

/// <summary>Specifies how the text of a filter matches the label of a row.</summary>
/// <remarks>
/// The enum can grow as the filter learns another way to match a label, and an existing value keeps its meaning.
/// </remarks>
public enum TreeListFilterMode
{
	/// <summary>The label holds the text, ignoring case; the default.</summary>
	Substring = 0,

	/// <summary>
	/// The characters of the text appear in the label in order, ignoring case, as the quick open of an editor matches
	/// a name.
	/// </summary>
	Fuzzy = 1,
}
