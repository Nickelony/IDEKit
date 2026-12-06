namespace Nickelony.Toolkit.TreeList;

/// <summary>How many rows of a tree list the user can select.</summary>
/// <remarks>
/// The enum can grow as the list offers another way to select rows, and an existing value keeps its meaning.
/// </remarks>
public enum TreeListSelectionMode
{
	/// <summary>No row is selectable; the current row still moves.</summary>
	None = 0,

	/// <summary>At most one row is selected.</summary>
	Single = 1,

	/// <summary>
	/// The primary modifier toggles a row and shift extends the selection from its anchor.
	/// </summary>
	Extended = 2,
}
