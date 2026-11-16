using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Nickelony.Toolkit.TreeList.Wpf;

/// <summary>Exposes the list as a tree whose realized rows are tree items, with the rows that are selected.</summary>
internal sealed class TreeListViewAutomationPeer(TreeListView owner) : FrameworkElementAutomationPeer(owner), ISelectionProvider
{
	/// <inheritdoc/>
	bool ISelectionProvider.CanSelectMultiple => owner.Controller.SelectionMode == TreeListSelectionMode.Extended;

	/// <inheritdoc/>
	bool ISelectionProvider.IsSelectionRequired => false;

	/// <inheritdoc/>
	public override object? GetPattern(PatternInterface patternInterface) =>
		patternInterface == PatternInterface.Selection ? this : base.GetPattern(patternInterface);

	/// <inheritdoc/>
	IRawElementProviderSimple[] ISelectionProvider.GetSelection() =>
		[.. GetSelectedPeers().Select(ProviderFromPeer).OfType<IRawElementProviderSimple>()];

	/// <summary>Returns the peers of the rows on screen that are selected.</summary>
	internal List<AutomationPeer> GetSelectedPeers()
	{
		List<AutomationPeer> selected = [];

		foreach (TreeListRowElement row in owner.RealizedRows)
		{
			if (row.Row is { Kind: TreeListRowKind.Item, IsSelected: true } && CreatePeerForElement(row) is { } peer)
				selected.Add(peer);
		}

		return selected;
	}

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Tree;

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(TreeListView);

	/// <inheritdoc/>
	protected override List<AutomationPeer>? GetChildrenCore()
	{
		List<AutomationPeer> children = [];

		foreach (UIElement element in owner.AutomationChildren)
		{
			if (CreatePeerForElement(element) is { } peer)
				children.Add(peer);
		}

		return children;
	}
}
