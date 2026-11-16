using Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Core;
using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia.Tests;

[TestClass]
public sealed class DockEditorTargetTests
{
	[TestMethod]
	public void ADockThatHoldsNoDocument_HasNoFocusToReport_AndADocumentThatHasIt_NamesItsDock()
	{
		var factory = new EditorDockFactory();
		var empty = new DocumentDock { Id = "empty", VisibleDockables = factory.CreateList<IDockable>() };
		var document = new Document { Id = "document" };
		var filled = new DocumentDock { Id = "filled", VisibleDockables = factory.CreateList<IDockable>(document) };
		var area = new ProportionalDock { Id = "area", VisibleDockables = factory.CreateList<IDockable>(empty, filled) };
		var root = new RootDock { Id = "root", VisibleDockables = factory.CreateList<IDockable>(area) };

		factory.InitLayout(root);

		var hooks = new EditorDockPresenterHooks { TitleOf = static _ => string.Empty, ContentOf = static _ => new TextBlock() };
		var target = new DockEditorTarget(factory, root, area, hooks);

		root.FocusedDockable = empty;

		Assert.IsNull(target.Describe().ActivePaneKey, "A dock with no document has no group that the layout could make active.");

		root.FocusedDockable = document;

		Assert.AreSame(filled, target.Describe().ActivePaneKey);

		root.FocusedDockable = filled;

		Assert.AreSame(filled, target.Describe().ActivePaneKey);
	}

	[TestMethod]
	public void TheDocumentOfATabThatClosed_IsDroppedAtTheNextRealize()
	{
		var factory = new EditorDockFactory();
		var area = new ProportionalDock { Id = "area", VisibleDockables = factory.CreateList<IDockable>() };
		var root = new RootDock { Id = "root", VisibleDockables = factory.CreateList<IDockable>(area) };

		factory.InitLayout(root);

		var hooks = new EditorDockPresenterHooks { TitleOf = static tab => (string)tab.Tag!, ContentOf = static _ => new TextBlock() };
		var target = new DockEditorTarget(factory, root, area, hooks);
		var map = new DockingMap();
		var layout = new EditorLayout();

		EditorTab a = layout.Open(TestDocumentUris.Of("a"), tag: "a");
		EditorTab b = layout.Open(TestDocumentUris.Of("b"), tag: "b");

		target.Realize(Show(a, b), map);

		Assert.AreEqual(2, target.DocumentCount);

		layout.Remove(b);
		target.Realize(Show(a), map);

		Assert.IsFalse(b.IsOpen);
		Assert.AreEqual(1, target.DocumentCount, "A closed tab that the host still holds keeps no document.");
	}

	private static DockingSnapshot Show(params EditorTab[] tabs)
	{
		return new DockingSnapshot
		{
			Main = new DockingAreaSnapshot
			{
				Root = new DockingNodeSnapshot
				{
					Pane = new DockingPaneSnapshot
					{
						Group = tabs[0].Group,
						Tabs = [.. tabs.Select(static tab => new DockingTabSnapshot { Tab = tab })],
						ActiveIndex = 0,
					},
				},
			},
		};
	}
}
