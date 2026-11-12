using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;

namespace Nickelony.Toolkit.TreeList.Avalonia;

/// <summary>Exposes the list as a tree whose rows on screen are tree items, with the rows that are selected.</summary>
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

	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Tree;

	protected override string GetClassNameCore() => nameof(TreeListView);

	// The panels between the list and its rows are layout, so the children are the rows that nest under no other row, then the scroll bar and
	// the boxes that are open.
	protected override IReadOnlyList<AutomationPeer>? GetChildrenCore() => [.. owner.AutomationChildren.Select(CreatePeerForElement)];

	/// <summary>Drops the children that the peer kept, because rows appeared or vanished.</summary>
	internal void RefreshChildren() => InvalidateChildren();
}
