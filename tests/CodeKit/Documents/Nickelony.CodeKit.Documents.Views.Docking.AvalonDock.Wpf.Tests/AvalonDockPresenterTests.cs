using System.Windows.Controls;
using AvalonDock.Layout;
using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.Testing;

namespace Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf.Tests;

[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockPresenterTests
{
	[TestMethod]
	public async Task TheTabsOfTheLayout_AreTheDocumentsOfOneDocumentPaneForEachGroup()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");
		_ = scene.Layout.Split(tab: a, kind: EditorSplitKind.Right, tag: "c", documentUri: TestDocumentUris.Of("c"));

		AvalonDockTestHost.Settle();

		Assert.AreEqual("[a b] [c]", scene.ShowGroups());
		Assert.HasCount(3, scene.Documents);
		Assert.AreSame(scene.PaneOf("a"), scene.PaneOf("b"));
		Assert.AreNotSame(scene.PaneOf("a"), scene.PaneOf("c"));
	}

	[TestMethod]
	public async Task ASplitOfTheLayout_IsANestedGroupWithTheOrientationOfTheSplit()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Layout.Split(tab: a, kind: EditorSplitKind.Down, tag: "b", documentUri: TestDocumentUris.Of("b"));

		AvalonDockTestHost.Settle();

		LayoutDocumentPaneGroup group = Assert.IsInstanceOfType<LayoutDocumentPaneGroup>(scene.PaneOf("a").Parent);

		Assert.AreEqual(Orientation.Vertical, group.Orientation);
		Assert.AreSame(group, scene.PaneOf("b").Parent);
	}
}
