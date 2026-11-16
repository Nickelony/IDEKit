using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.TreeList.Avalonia;

/// <summary>
/// The text box of the template for the rename and the filter box, whose peer reports the list as its parent,
/// so the peer that lists the box and the peer that the box names as its parent are the same one.
/// </summary>
/// <remarks>
/// A client that walks from sibling to sibling asks the parent of a peer for its children. The stock peer
/// names the panel of the template as its parent, and that panel lists the rows after the box, so the walk would return
/// to the rows without end.
/// </remarks>
internal sealed class TreeListEditBox : TextBox
{
	/// <inheritdoc/>
	protected override Type StyleKeyOverride => typeof(TextBox);

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new TreeListEditBoxAutomationPeer(this);
}

/// <summary>The peer of <see cref="TreeListEditBox"/>, which reports the list as its parent.</summary>
internal sealed class TreeListEditBoxAutomationPeer(TreeListEditBox owner) : TextBoxAutomationPeer(owner)
{
	/// <inheritdoc/>
	protected override AutomationPeer? GetParentCore() => owner.FindAncestorOfType<TreeListView>() is { } view ? CreatePeerForElement(view) : null;
}

/// <summary>
/// The scroll bar of the template, whose peer reports the list as its parent for the reason
/// that <see cref="TreeListEditBox"/> gives.
/// </summary>
internal sealed class TreeListScrollBar : ScrollBar
{
	/// <inheritdoc/>
	protected override Type StyleKeyOverride => typeof(ScrollBar);

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new TreeListScrollBarAutomationPeer(this);
}

/// <summary>The peer of <see cref="TreeListScrollBar"/>, which reports the list as its parent.</summary>
internal sealed class TreeListScrollBarAutomationPeer(TreeListScrollBar owner) : ScrollBarAutomationPeer(owner)
{
	/// <inheritdoc/>
	protected override AutomationPeer? GetParentCore() => owner.FindAncestorOfType<TreeListView>() is { } view ? CreatePeerForElement(view) : null;
}
