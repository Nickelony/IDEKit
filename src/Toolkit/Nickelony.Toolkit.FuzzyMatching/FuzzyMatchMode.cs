namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>Specifies how a <see cref="FuzzyMatcher"/> reads the label and the description of a candidate.</summary>
/// <remarks>
/// The enum can grow as the matcher reads another kind of candidate, so a host that switches over it keeps
/// a default branch.
/// </remarks>
public enum FuzzyMatchMode
{
	/// <summary>The label is a name, such as a command title, and the description is an optional qualifier.</summary>
	/// <remarks>
	/// The query matches the label first; when it does not, the description followed directly by the label is matched
	/// as one text.
	/// </remarks>
	Text = 0,

	/// <summary>The label is a file name and the description is the folder path that holds it.</summary>
	/// <remarks>
	/// A query without a path separator matches the file name first, so a file name outranks a folder.
	/// A query with a <c>/</c> or a <c>\</c> matches the folder path and the file name as one path, in which the two
	/// separators are equal.
	/// </remarks>
	Path = 1,
}
