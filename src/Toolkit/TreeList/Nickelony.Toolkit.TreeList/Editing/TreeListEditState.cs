namespace Nickelony.Toolkit.TreeList;

/// <summary>The inline edit in progress, as an adapter shows it.</summary>
/// <param name="Kind">Whether the box renames an item or names a new one.</param>
/// <param name="RowIndex">The index of the row that holds the box: the renamed item or the placeholder.</param>
/// <param name="IsContainer">Whether the item is a container, which selects the whole name.</param>
/// <param name="Text">The text in the box.</param>
/// <param name="Selection">The part of the text that starts out selected.</param>
public sealed record TreeListEditState(
	TreeListEditKind Kind,
	int RowIndex,
	bool IsContainer,
	string Text,
	NameSelectionRange Selection
)
{
	/// <summary>The problem with the text, or <see langword="null"/> when it is acceptable.</summary>
	public TreeListEditIssue? Issue { get; init; }

	/// <summary>Whether a commit is running, so the box ignores further commits.</summary>
	public bool IsCommitting { get; init; }
}
