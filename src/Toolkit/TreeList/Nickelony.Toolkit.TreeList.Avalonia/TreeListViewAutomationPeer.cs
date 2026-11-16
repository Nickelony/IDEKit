using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;

namespace Nickelony.Toolkit.TreeList.Avalonia;

/// <summary>Exposes the list as a tree whose rows on screen are tree items, with the rows that are selected.</summary>
/// <remarks>
/// A client walks from sibling to sibling by asking the parent of a peer for its children, so every child
/// that this peer lists must name this peer as its parent. The stock peers of the scroll bar and the boxes name
/// the panel of the template, which lists the rows after them, so with those peers a walk from the last child would go
/// back into the rows without end, and a search of the list would never return. The template builds the scroll bar
/// and the boxes from <see cref="TreeListScrollBar"/> and <see cref="TreeListEditBox"/>, whose peers name the list.
/// </remarks>
internal sealed class TreeListViewAutomationPeer(TreeListView owner) : ControlAutomationPeer(owner), ISelectionProvider
{
	/// <inheritdoc/>
	bool ISelectionProvider.CanSelectMultiple => owner.Controller.SelectionMode == TreeListSelectionMode.Extended;

	/// <inheritdoc/>
	bool ISelectionProvider.IsSelectionRequired => false;

	/// <inheritdoc/>
	IReadOnlyList<AutomationPeer> ISelectionProvider.GetSelection()
	{
		List<AutomationPeer> selected = [];

		foreach (TreeListRowElement row in owner.RealizedRows)
		{
			if (row.Row is { Kind: TreeListRowKind.Item, IsSelected: true })
				selected.Add(CreatePeerForElement(row));
		}

		return selected;
	}

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Tree;

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(TreeListView);

	// The panels between the list and its rows are layout, so the children are the rows that nest under no other row, then the scroll bar and
	// the boxes that are open.
	/// <inheritdoc/>
	protected override IReadOnlyList<AutomationPeer>? GetChildrenCore() => [.. owner.AutomationChildren.Select(CreatePeerForElement)];

	/// <summary>Drops the children that the peer kept, because rows appeared or vanished.</summary>
	internal void RefreshChildren() => InvalidateChildren();
}
