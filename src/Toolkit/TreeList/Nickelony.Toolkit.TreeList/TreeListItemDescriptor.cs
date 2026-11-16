namespace Nickelony.Toolkit.TreeList;

/// <summary>What a row shows of an item.</summary>
/// <param name="Label">
/// The text of the row; the inline edit box starts from it unless <see cref="EditText"/> says otherwise.
/// </param>
public sealed record TreeListItemDescriptor(string Label)
{
	/// <summary>The text the inline edit box starts from, or <see langword="null"/> for <see cref="Label"/>.</summary>
	/// <remarks>
	/// A row whose label shows more than the name that the user renames, such as a compact folder row,
	/// sets this to that name.
	/// </remarks>
	public string? EditText { get; init; }

	/// <summary>The key of the icon, which the host maps to an image, or <see langword="null"/> for no icon.</summary>
	public string? IconKey { get; init; }

	/// <summary>The tooltip, or <see langword="null"/> for none.</summary>
	public string? Tooltip { get; init; }

	/// <summary>
	/// The labels of the segments of a compact row, which shows a chain of folders as one row;
	/// empty for an ordinary row.
	/// </summary>
	/// <remarks>
	/// The adapter reports the segment under the pointer, and the drop policy maps it to the folder it stands for.
	/// </remarks>
	public IReadOnlyList<string> Segments { get; init; } = [];

	/// <summary>Whether the row is the dimmed row of an item the user cannot change.</summary>
	public bool IsReadOnly { get; init; }

	/// <summary>
	/// What the item adds to its row, such as the dimmed look of an entry that a filter marks,
	/// or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// A decoration of the same key from <see cref="ITreeListDecorationSource{TKey}"/> replaces it.
	/// </remarks>
	public TreeListDecoration? Decoration { get; init; }

	/// <summary>Whether the item can hold other items even when it has none now, such as an empty folder.</summary>
	/// <remarks>
	/// A container takes a drop inside it and selects its whole name when it is renamed.
	/// </remarks>
	public bool IsContainer { get; init; }
}
