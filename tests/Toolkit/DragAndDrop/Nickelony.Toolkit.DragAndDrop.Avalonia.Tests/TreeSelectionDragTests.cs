using Avalonia.Controls;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

/// <summary>
/// Covers the items that a drag of a multi-select <see cref="TreeView"/> carries, which the Avalonia seam reads from
/// the whole selection of the tree.
/// </summary>
[STATestClass]
public sealed class TreeSelectionDragTests
{
	[TestMethod]
	public void APressOnARootNodeSelectedWithItsChild_DragsTheRootNodeOnly()
	{
		using DragAndDropTreeTestHost host = new();

		host.Tree.SelectionMode = SelectionMode.Multiple;

		host.Tree.SelectedItems!.Add(host.NodeOf("a"));
		host.Tree.SelectedItems.Add(host.NodeOf("a1"));

		SystemDragRequest? request = host.Start("a");

		Assert.IsNotNull(request);
		Assert.AreSequenceEqual(["a"], request.Session.Items.Select(item => item.ToString()));
	}

	[TestMethod]
	public void APressOnARootNodeSelectedWithANodeOfAnotherParent_DragsTheRootNodeOnly()
	{
		using DragAndDropTreeTestHost host = new();

		host.Expand("b");

		host.Tree.SelectionMode = SelectionMode.Multiple;

		host.Tree.SelectedItems!.Add(host.NodeOf("a"));
		host.Tree.SelectedItems.Add(host.NodeOf("b1"));

		SystemDragRequest? request = host.Start("a");

		Assert.IsNotNull(request);
		Assert.AreSequenceEqual(["a"], request.Session.Items.Select(item => item.ToString()));
	}

	[TestMethod]
	public void APressOnAChildSelectedWithItsParent_DragsTheSiblingsOfTheChildOnly()
	{
		using DragAndDropTreeTestHost host = new();

		host.Tree.SelectionMode = SelectionMode.Multiple;

		host.Tree.SelectedItems!.Add(host.NodeOf("a"));
		host.Tree.SelectedItems.Add(host.NodeOf("a1"));
		host.Tree.SelectedItems.Add(host.NodeOf("a2"));

		SystemDragRequest? request = host.Start("a1");

		Assert.IsNotNull(request);
		Assert.AreSequenceEqual(["a1", "a2"], request.Session.Items.Select(item => item.ToString()));
	}

	[TestMethod]
	public void APressOnASelectedRootNode_DragsTheSelectedRootNodesInTheOrderTheTreeShowsThem()
	{
		using DragAndDropTreeTestHost host = new();

		host.Tree.SelectionMode = SelectionMode.Multiple;

		host.Tree.SelectedItems!.Add(host.NodeOf("c"));
		host.Tree.SelectedItems.Add(host.NodeOf("a"));
		host.Tree.SelectedItems.Add(host.NodeOf("a2"));

		SystemDragRequest? request = host.Start("a");

		Assert.IsNotNull(request);
		Assert.AreSequenceEqual(["a", "c"], request.Session.Items.Select(item => item.ToString()));
	}
}
