using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace Nickelony.Toolkit.TreeList.Avalonia;

/// <summary>
/// Exposes a row of the list as a tree item with its name, selection and expand state, and the actions to select, expand and collapse it.
/// </summary>
/// <remarks>
/// Avalonia has no automation property for the level of a tree item, so the peer states the level in the item status.
/// </remarks>
internal sealed class TreeListRowAutomationPeer(TreeListRowElement owner) : ControlAutomationPeer(owner), ISelectionItemProvider, IExpandCollapseProvider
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
			RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, previous?.Descriptor.Label ?? string.Empty, row?.Descriptor.Label ?? string.Empty);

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

	protected override string? GetNameCore() => Element.Row?.Descriptor.Label ?? string.Empty;

	protected override string? GetAutomationIdCore() => Item?.Key?.ToString() ?? string.Empty;

	protected override string? GetItemStatusCore() => Item is { } row ? $"Level {row.Depth + 1}" : null;

	protected override bool IsKeyboardFocusableCore() => false;

	protected override bool HasKeyboardFocusCore() => false;

	// An element that shows no row is a spare of the list, so it is no part of what assistive technology reads.
	protected override bool IsControlElementCore() => Element.Row is not null;

	protected override bool IsContentElementCore() => Element.Row is not null;

	// The pieces of a row are drawn text, which the name of the item already says.
	protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() => [];

	private static ExpandCollapseState GetExpandCollapseState(TreeListRow? row)
	{
		if (row is not { Kind: TreeListRowKind.Item, IsExpandable: true })
			return ExpandCollapseState.LeafNode;

		return row.IsExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
	}
}
