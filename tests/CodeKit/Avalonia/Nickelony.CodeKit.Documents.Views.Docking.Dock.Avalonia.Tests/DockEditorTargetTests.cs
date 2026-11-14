using Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Core;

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
}
