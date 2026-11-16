namespace Nickelony.Toolkit.TreeList;

/// <summary>Specifies how the text of a filter matches the label of a row.</summary>
public enum TreeListFilterMode
{
	/// <summary>The label holds the text, ignoring case. This is the default.</summary>
	Substring = 0,

	/// <summary>
	/// The characters of the text appear in the label in order, ignoring case, as the quick open of an editor matches
	/// a name.
	/// </summary>
	Fuzzy = 1,
}
