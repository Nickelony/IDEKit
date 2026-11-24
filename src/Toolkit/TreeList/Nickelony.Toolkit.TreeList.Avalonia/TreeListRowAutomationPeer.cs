using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace Nickelony.Toolkit.TreeList.Avalonia;

/// <summary>
/// Exposes a row of the list as a tree item with its name, selection and expand state, and the actions to select,
/// expand and collapse it.
/// </summary>
/// <remarks>
/// Neither toolkit has a UI Automation property for the level of a tree item, so the rows nest
/// the way the tree does: the peer of a row is a child of the peer of the nearest row above it with a smaller depth,
/// and a screen reader derives the level from that nesting.
/// </remarks>
internal sealed class TreeListRowAutomationPeer(TreeListRowElement owner)
	: ControlAutomationPeer(owner),
		ISelectionItemProvider,
		IExpandCollapseProvider
{
	private TreeListRowElement Element => owner;

	/// <summary>The row the element shows, when it shows a row of an item.</summary>
	private TreeListRow? Item => Element.Row is { Kind: TreeListRowKind.Item } row ? row : null;

	/// <inheritdoc/>
	bool ISelectionItemProvider.IsSelected => Item is { IsSelected: true };

	/// <inheritdoc/>
	ISelectionProvider? ISelectionItemProvider.SelectionContainer => CreatePeerForElement(Element.View) as ISelectionProvider;

	/// <inheritdoc/>
	ExpandCollapseState IExpandCollapseProvider.ExpandCollapseState => GetExpandCollapseState(Item);

	/// <inheritdoc/>
	bool IExpandCollapseProvider.ShowsMenu => false;

	/// <inheritdoc/>
	void ISelectionItemProvider.Select()
	{
		if (Item is { } row && LiveIndex(row) is >= 0 and var index)
			Element.View.Controller.SelectRow(index, InputModifiers.None);
	}

	/// <inheritdoc/>
	void ISelectionItemProvider.AddToSelection()
	{
		if (Item is { IsSelected: false } row && LiveIndex(row) is >= 0 and var index)
			Element.View.Controller.SelectRow(index, InputModifiers.Control);
	}

	/// <inheritdoc/>
	void ISelectionItemProvider.RemoveFromSelection()
	{
		if (Item is { IsSelected: true } row && LiveIndex(row) is >= 0 and var index)
			Element.View.Controller.SelectRow(index, InputModifiers.Control);
	}

	/// <inheritdoc/>
	void IExpandCollapseProvider.Expand()
	{
		if (Item is { IsExpandable: true, IsExpanded: false } row && LiveIndex(row) is >= 0 and var index)
			Element.View.Controller.ToggleRow(index);
	}

	/// <inheritdoc/>
	void IExpandCollapseProvider.Collapse()
	{
		if (Item is { IsExpandable: true, IsExpanded: true } row && LiveIndex(row) is >= 0 and var index)
			Element.View.Controller.ToggleRow(index);
	}

	// The index of the row in the list now, which differs from the index it was drawn at while the controller holds back a publish.
	private int LiveIndex(TreeListRow row) => row.Key is { } key ? Element.View.Controller.FindRowIndex(key) : -1;

	/// <summary>Raises the property changes that a new row brings.</summary>
	/// <param name="previous">The row the element showed before.</param>
	/// <param name="row">The row it shows now.</param>
	internal void NotifyRowChanged(TreeListRow? previous, TreeListRow? row)
	{
		if (previous?.Descriptor.Label != row?.Descriptor.Label)
		{
			RaisePropertyChangedEvent(
				AutomationElementIdentifiers.NameProperty,
				previous?.Descriptor.Label ?? string.Empty,
				row?.Descriptor.Label ?? string.Empty
			);
		}

		if ((previous?.IsSelected ?? false) != (row?.IsSelected ?? false))
			RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, previous?.IsSelected ?? false, row?.IsSelected ?? false);

		ExpandCollapseState before = GetExpandCollapseState(previous);
		ExpandCollapseState after = GetExpandCollapseState(row);

		if (before != after)
			RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, before, after);
	}

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() =>
		Item is null ? AutomationControlType.Text : AutomationControlType.TreeItem;

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(TreeListRowElement);

	/// <inheritdoc/>
	protected override string? GetNameCore() => Element.Row?.Descriptor.Label ?? string.Empty;

	/// <inheritdoc/>
	protected override string? GetAutomationIdCore() => Item?.Key?.ToString() ?? string.Empty;

	/// <inheritdoc/>
	protected override bool IsKeyboardFocusableCore() => false;

	/// <inheritdoc/>
	protected override bool HasKeyboardFocusCore() => false;

	// An element that shows no row is a spare of the list, so it is no part of what assistive technology reads.
	/// <inheritdoc/>
	protected override bool IsControlElementCore() => Element.Row is not null;

	/// <inheritdoc/>
	protected override bool IsContentElementCore() => Element.Row is not null;

	// The pieces of a row are drawn text, which the name of the item already says. The rows that nest under this one are its children.
	/// <inheritdoc/>
	protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() => [.. Element.Placement.Rows.Select(CreatePeerForElement)];

	// The parent is read from the nesting each time, because Avalonia connects a peer to the parent that last listed it.
	/// <inheritdoc/>
	protected override AutomationPeer? GetParentCore() =>
		Element.Placement.Parent is { } parent ? CreatePeerForElement(parent) : CreatePeerForElement(Element.View);

	/// <summary>Tells assistive technology that the rows under this row changed.</summary>
	internal void RefreshChildren() => InvalidateChildren();

	private static ExpandCollapseState GetExpandCollapseState(TreeListRow? row)
	{
		if (row is not { Kind: TreeListRowKind.Item, IsExpandable: true })
			return ExpandCollapseState.LeafNode;

		return row.IsExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
	}
}
