using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Nickelony.Toolkit.TreeList.Wpf;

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
	: FrameworkElementAutomationPeer(owner),
		ISelectionItemProvider,
		IExpandCollapseProvider
{
	private TreeListRowElement Element => owner;

	/// <summary>The row the element shows, when it shows a row of an item.</summary>
	private TreeListRow? Item => Element.Row is { Kind: TreeListRowKind.Item } row ? row : null;

	/// <inheritdoc/>
	bool ISelectionItemProvider.IsSelected => Item is { IsSelected: true };

	/// <inheritdoc/>
	IRawElementProviderSimple? ISelectionItemProvider.SelectionContainer => ProviderFromPeer(CreatePeerForElement(Element.View));

	/// <inheritdoc/>
	ExpandCollapseState IExpandCollapseProvider.ExpandCollapseState => GetExpandCollapseState(Item);

	/// <inheritdoc/>
	public override object? GetPattern(PatternInterface patternInterface)
	{
		return patternInterface switch
		{
			PatternInterface.SelectionItem when Item is not null => this,
			PatternInterface.ExpandCollapse when Item is { IsExpandable: true } => this,
			_ => base.GetPattern(patternInterface),
		};
	}

	/// <inheritdoc/>
	void ISelectionItemProvider.Select()
	{
		if (Item is { } row)
			Element.View.Controller.SelectRow(row.Index, InputModifiers.None);
	}

	/// <inheritdoc/>
	void ISelectionItemProvider.AddToSelection()
	{
		if (Item is { IsSelected: false } row)
			Element.View.Controller.SelectRow(row.Index, InputModifiers.Control);
	}

	/// <inheritdoc/>
	void ISelectionItemProvider.RemoveFromSelection()
	{
		if (Item is { IsSelected: true } row)
			Element.View.Controller.SelectRow(row.Index, InputModifiers.Control);
	}

	/// <inheritdoc/>
	void IExpandCollapseProvider.Expand()
	{
		if (Item is { IsExpandable: true, IsExpanded: false } row)
			Element.View.Controller.ToggleRow(row.Index);
	}

	/// <inheritdoc/>
	void IExpandCollapseProvider.Collapse()
	{
		if (Item is { IsExpandable: true, IsExpanded: true } row)
			Element.View.Controller.ToggleRow(row.Index);
	}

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

	protected override AutomationControlType GetAutomationControlTypeCore() =>
		Item is null ? AutomationControlType.Text : AutomationControlType.TreeItem;

	protected override string GetClassNameCore() => nameof(TreeListRowElement);

	protected override string GetNameCore() => Element.Row?.Descriptor.Label ?? string.Empty;

	// The position and the size count the sibling rows on screen, because the rows of a virtualized list that scrolled out of the viewport have no element.
	protected override int GetPositionInSetCore() => Item is null ? -1 : GetSiblings() is { } siblings ? siblings.IndexOf(Element) + 1 : -1;

	protected override int GetSizeOfSetCore() => Item is null ? -1 : GetSiblings()?.Count ?? -1;

	protected override string GetAutomationIdCore() => Item?.Key?.ToString() ?? string.Empty;

	protected override bool IsKeyboardFocusableCore() => Item is not null;

	protected override bool HasKeyboardFocusCore() => Item is { IsFocused: true } && Element.View.IsKeyboardFocusWithin;

	// An element that shows no row is a spare of the list, so it is no part of what assistive technology reads.
	protected override bool IsControlElementCore() => Element.Row is not null;

	protected override bool IsContentElementCore() => Element.Row is not null;

	// The pieces of a row are drawn text, which the name of the item already says. The rows that nest under this one are its children, so
	// a client derives the level of a row from the number of tree items above it.
	protected override List<AutomationPeer>? GetChildrenCore()
	{
		if (Element.Placement.Rows.Count == 0)
			return null;

		List<AutomationPeer> children = [];

		foreach (TreeListRowElement nested in Element.Placement.Rows)
		{
			if (CreatePeerForElement(nested) is { } peer)
				children.Add(peer);
		}

		return children;
	}

	private List<TreeListRowElement>? GetSiblings()
	{
		IEnumerable<TreeListRowElement> siblings = Element.Placement.Parent is { } parent
			? parent.Placement.Rows
			: Element.View.AutomationChildren.OfType<TreeListRowElement>();

		List<TreeListRowElement> items = [.. siblings.Where(row => row.Row is { Kind: TreeListRowKind.Item })];

		return items.Contains(Element) ? items : null;
	}

	private static ExpandCollapseState GetExpandCollapseState(TreeListRow? row)
	{
		if (row is not { Kind: TreeListRowKind.Item, IsExpandable: true })
			return ExpandCollapseState.LeafNode;

		return row.IsExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
	}
}
