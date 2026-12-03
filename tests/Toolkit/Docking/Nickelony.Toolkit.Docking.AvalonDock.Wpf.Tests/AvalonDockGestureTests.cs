using AvalonDock.Controls;
using AvalonDock.Layout;
using Nickelony.Testing;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockGestureTests
{
	[TestMethod]
	public async Task ADocumentThatTheLibraryMovesToAnotherPane_MovesItsTabToThatGroup()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");
		EditorTab c = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "c", documentUri: TestDocumentUris.Of("c"));

		AvalonDockTestHost.Settle();

		scene.PaneOf("c").Children.Add(scene.DocumentOf("b"));
		AvalonDockTestHost.Settle();

		Assert.AreSame(c.Group, b.Group);
		Assert.AreNotSame(a.Group, b.Group);
		Assert.AreEqual("[a] [c b]", scene.ShowGroups());
	}

	[TestMethod]
	public async Task ADocumentThatTheLibrarySplitsIntoANewPane_GetsAGroupBesideItsOldOne()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		EditorGroup group = b.Group!;

		LayoutDocumentPaneGroup area = Assert.IsInstanceOfType<LayoutDocumentPaneGroup>(scene.PaneOf("a").Parent);
		var created = new LayoutDocumentPane();

		area.Children.Add(created);
		created.Children.Add(scene.DocumentOf("b"));

		AvalonDockTestHost.Settle();

		Assert.AreEqual("[a] [b]", scene.ShowGroups());
		Assert.AreNotSame(group, b.Group);

		EditorSplit split = Assert.IsInstanceOfType<EditorSplit>(scene.Layout.MainArea.Root);

		Assert.AreEqual(EditorSplitOrientation.Columns, split.Orientation);
	}

	[TestMethod]
	public async Task TheOnlyDocumentOfAPaneThatTheLibraryMovesToANewPane_KeepsItsGroup()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

		AvalonDockTestHost.Settle();

		EditorGroup group = b.Group!;

		LayoutDocumentPaneGroup area = Assert.IsInstanceOfType<LayoutDocumentPaneGroup>(scene.PaneOf("a").Parent);
		var created = new LayoutDocumentPane();

		area.Children.Add(created);
		created.Children.Add(scene.DocumentOf("b"));

		AvalonDockTestHost.Settle();

		Assert.AreSame(group, b.Group);
		Assert.AreEqual("[a] [b]", scene.ShowGroups());
		Assert.HasCount(2, scene.Panes.Where(pane => pane.Children.Count > 0).ToArray());
	}

	[TestMethod]
	public async Task ADocumentThatTheLibraryFloats_FloatsItsTabIntoAnAreaOfItsOwn()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		scene.DocumentOf("b").Float();
		AvalonDockTestHost.Settle();

		EditorArea area = Assert.ContainsSingle(scene.Layout.FloatingAreas);

		Assert.AreSame(b.Group, area.Root);
		Assert.AreEqual("[a] [b]", scene.ShowGroups());
		Assert.ContainsSingle(scene.Attached);
	}

	[TestMethod]
	public async Task AFloatingAreaOfTheLayout_OpensAWindowThatHoldsItsDocument()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b);
		AvalonDockTestHost.Settle();

		LayoutDocumentFloatingWindow window = Assert.ContainsSingle(scene.Windows);

		Assert.AreSame(scene.DocumentOf("b"), window.Descendents().OfType<LayoutDocument>().Single());
		Assert.IsTrue(Assert.ContainsSingle(scene.Manager.FloatingWindows).IsVisible);
		Assert.AreEqual("[a] [b]", scene.ShowGroups());
		Assert.HasCount(2, scene.Created);
	}

	[TestMethod]
	public async Task ADocumentThatTheLibraryDocksBack_ReturnsItsTabToTheMainArea()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b);
		AvalonDockTestHost.Settle();

		scene.DocumentOf("b").DockAsDocument();
		AvalonDockTestHost.Settle();

		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.AreEqual("[a b]", scene.ShowGroups());
		Assert.IsEmpty(scene.Windows);
	}

	[TestMethod]
	public async Task TheTabsOfAFloatedGroup_StayTogetherAndKeepTheirContent()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

		_ = scene.Open("c", b.Group);

		AvalonDockTestHost.Settle();

		object? content = scene.DocumentOf("c").Content;
		string before = scene.ShowGroups();

		_ = scene.Layout.Float(b.Group!);
		AvalonDockTestHost.Settle();

		LayoutDocumentFloatingWindow window = Assert.ContainsSingle(scene.Windows);

		Assert.HasCount(2, window.Descendents().OfType<LayoutDocument>().ToArray());
		Assert.AreSame(content, scene.DocumentOf("c").Content);
		Assert.AreEqual(before, scene.ShowGroups());
		Assert.HasCount(3, scene.Created);
	}

	[TestMethod]
	public async Task ACloseThatTheLibraryAsksFor_IsCanceledAndRunThroughTheCloser()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		scene.Manager.GetLayoutItemFromModel(scene.DocumentOf("b")).CloseCommand.Execute(null);

		Assert.IsTrue(b.IsOpen, "The close waits for the closer.");

		AvalonDockTestHost.Settle();

		Assert.IsFalse(b.IsOpen);
		Assert.AreEqual("[a]", scene.ShowGroups());
		Assert.HasCount(1, scene.Documents);
	}
}
