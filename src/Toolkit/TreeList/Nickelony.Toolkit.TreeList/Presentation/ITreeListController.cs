namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// The part of a tree list controller that an adapter drives, with no item or key type, so the adapters stay free
/// of generics.
/// </summary>
/// <remarks>
/// An adapter reads the rows of its viewport with <see cref="GetRows"/> when <see cref="StateChanged"/> is raised,
/// and reports the input of the user through the other members. Every member belongs to the thread that created
/// the controller. Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </remarks>
public interface ITreeListController
{
	/// <summary>Raised after the rows, the selection, the current row or the edit changed.</summary>
	event EventHandler? StateChanged;

	/// <summary>Raised when <see cref="BeginFilter"/> asks for text, so the adapter moves the keyboard focus to its filter box.</summary>
	/// <remarks>
	/// <see cref="SetFilterText"/> raises no such event, so a host that filters from a box of its own keeps the focus where it is.
	/// </remarks>
	event EventHandler? FilterInputRequested;

	/// <summary>A number that grows with each change, so an adapter can tell that its rows are stale.</summary>
	int Version { get; }

	/// <summary>The number of visible rows.</summary>
	int RowCount { get; }

	/// <summary>The index of the current row, or -1.</summary>
	int CurrentRowIndex { get; }

	/// <summary>The number of selected items.</summary>
	int SelectedCount { get; }

	/// <summary>How many rows the user can select.</summary>
	TreeListSelectionMode SelectionMode { get; }

	/// <summary>The inline edit in progress, or <see langword="null"/>.</summary>
	TreeListEditState? Edit { get; }

	/// <summary>The text of the filter box, or <see langword="null"/> while the box is closed.</summary>
	/// <remarks>
	/// An empty text keeps every row. Any other text keeps the rows
	/// whose label matches it, by the <see cref="FilterMode"/>, and the ancestors of those rows.
	/// </remarks>
	string? FilterText { get; }

	/// <summary>
	/// How the filter text matches the label of a row;
	/// <see cref="TreeListFilterMode.Substring"/> until <see cref="SetFilterMode"/> changes it.
	/// </summary>
	TreeListFilterMode FilterMode { get; }

	/// <summary>The name of the list for a screen reader.</summary>
	string AccessibleName { get; }

	/// <summary>The name of the filter box for a screen reader.</summary>
	string FilterAccessibleName { get; }

	/// <summary>Returns the rows of a window of the list.</summary>
	/// <param name="start">The index of the first row.</param>
	/// <param name="count">The number of rows; fewer are returned at the end of the list.</param>
	IReadOnlyList<TreeListRow> GetRows(int start, int count);

	/// <summary>Returns the row index of an item by its key, which an adapter reads from a row it drew earlier.</summary>
	/// <param name="key">The key of the item, as <see cref="TreeListRow.Key"/> carries it.</param>
	/// <returns>
	/// The index now, or -1 when the key is not of an item of this list, or the item is hidden below a collapsed node or by the filter.
	/// </returns>
	int FindRowIndex(object key);

	/// <summary>Selects the row that a click or a tap landed on, as the modifier keys say.</summary>
	/// <param name="rowIndex">The index of the row.</param>
	/// <param name="modifiers">The modifier keys held down.</param>
	void SelectRow(int rowIndex, InputModifiers modifiers);

	/// <summary>Handles the press of a pointer button on a row.</summary>
	/// <param name="rowIndex">The index of the row.</param>
	/// <param name="modifiers">The modifier keys held down.</param>
	/// <returns>
	/// <see langword="true"/> when the press landed
	/// on one of several selected rows, so the selection stays until the release, because the press may start a drag
	/// of all of them; otherwise, <see langword="false"/> and the selection changed already.
	/// </returns>
	bool BeginPress(int rowIndex, InputModifiers modifiers);

	/// <summary>Handles the release of a pointer button that started no drag.</summary>
	/// <param name="rowIndex">The index of the row of the press, which the controller reads no more: the press completes on its row by key.</param>
	/// <param name="modifiers">The modifier keys held down.</param>
	void CompletePress(int rowIndex, InputModifiers modifiers);

	/// <summary>Drops the selection that the press of a drag deferred, because the drag carries it.</summary>
	void CancelPress();

	/// <summary>Clears the selection, as a click on empty space does.</summary>
	void ClearSelection();

	/// <summary>Expands or collapses a row, as a click on its expander does.</summary>
	/// <param name="rowIndex">The index of the row.</param>
	void ToggleRow(int rowIndex);

	/// <summary>Activates a row, as a double click does.</summary>
	/// <param name="rowIndex">The index of the row.</param>
	void ActivateRow(int rowIndex);

	/// <summary>Handles a key of the keyboard model.</summary>
	/// <param name="key">The key.</param>
	/// <param name="modifiers">The modifier keys held down.</param>
	/// <param name="pageSize">The number of rows a page holds.</param>
	/// <returns><see langword="true"/> when the controller used the key.</returns>
	bool HandleKey(TreeListKeyKind key, InputModifiers modifiers, int pageSize);

	/// <summary>Handles typed text, which jumps to the next row that starts with the text typed so far.</summary>
	/// <param name="text">The typed text.</param>
	/// <returns><see langword="true"/> when a row matched.</returns>
	bool HandleTextInput(string text);

	/// <summary>Starts the rename of the current row.</summary>
	/// <returns><see langword="true"/> when the row can be renamed.</returns>
	bool BeginRename();

	/// <summary>Tells the controller the text that the inline box holds, which validates it.</summary>
	/// <param name="text">The text.</param>
	void SetEditText(string text);

	/// <summary>Moves the selection of the inline box to the next part of the name.</summary>
	void CycleEditSelection();

	/// <summary>Commits the text of the inline box.</summary>
	/// <param name="text">The text.</param>
	/// <param name="cancellationToken">A token that can cancel the commit.</param>
	/// <returns>
	/// How the commit ended. The box stays open after <see cref="TreeListEditOutcome.Rejected"/> and
	/// <see cref="TreeListEditOutcome.Failed"/>. <see cref="TreeListEditOutcome.Canceled"/> means the token was canceled,
	/// <see cref="TreeListEditOutcome.Unchanged"/> that the box closed with nothing to apply, and
	/// <see cref="TreeListEditOutcome.Ignored"/> that no edit was open or a commit was already running.
	/// </returns>
	Task<TreeListEditOutcome> CommitEditAsync(string text, CancellationToken cancellationToken = default);

	/// <summary>Ends the inline edit without a commit.</summary>
	void CancelEdit();

	/// <summary>Opens the filter box, which keeps the text it holds, and asks the adapter to focus it.</summary>
	/// <remarks>
	/// This is the command of a menu or a key. It raises <see cref="FilterInputRequested"/> after the state change, even when
	/// the box is open already, so the user can type into the box at once.
	/// </remarks>
	void BeginFilter();

	/// <summary>Sets the text of the filter box, which filters the rows and opens the box when it is closed.</summary>
	/// <param name="text">The text; empty keeps every row.</param>
	/// <remarks>
	/// <para>
	/// The call never moves the keyboard focus and never selects text, so a host that filters from a search box of
	/// its own keeps the focus in that box. The adapter shows its filter box unless the host turned it off.
	/// </para>
	/// <para>
	/// A source that implements <see cref="ITreeListFilterSource{TKey}"/> adds the matches in folders
	/// that were never loaded, whose rows appear once the folders above them load.
	/// </para>
	/// </remarks>
	void SetFilterText(string text);

	/// <summary>
	/// Sets how the filter text matches the label of a row, which filters the rows again when a text is set.
	/// </summary>
	/// <param name="mode">The mode.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
	/// <remarks>
	/// The window draws the characters that matched in bold in either mode. A source that implements
	/// <see cref="ITreeListFilterSource{TKey}"/> searches again with the new mode.
	/// </remarks>
	void SetFilterMode(TreeListFilterMode mode);

	/// <summary>
	/// Closes the filter box and shows every row again, with the expand state and the selection from before the filter.
	/// </summary>
	void ClearFilter();
}
