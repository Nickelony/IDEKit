using System.Reflection;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using AvalonDock;
using AvalonDock.Controls;
using AvalonDock.Layout;
using Nickelony.Testing;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.Windowing;
using Nickelony.Toolkit.Windowing.Wpf;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockBehaviorTests
{
	[TestMethod]
	public async Task TheContentOfATab_IsAskedForOnce_AndStaysWhenTheTabChangesGroup()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

		AvalonDockTestHost.Settle();

		object? before = scene.DocumentOf("a").Content;

		scene.Layout.Move(a, b.Group!);
		AvalonDockTestHost.Settle();

		Assert.HasCount(2, scene.Created);
		Assert.AreSame(before, scene.DocumentOf("a").Content);
		Assert.AreSame(scene.PaneOf("a"), scene.PaneOf("b"));
	}

	[TestMethod]
	public async Task Refresh_GivesTheDocumentTheTitleAndTheMarkersThatTheHostAnswersNow()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		AvalonDockTestHost.Settle();

		Assert.IsFalse((bool)scene.DocumentOf("a").GetValue(DocumentTabHeader.IsDirtyProperty));

		_ = scene.Dirty.Add(a);

		scene.Layout.SetTag(a, "renamed");
		scene.Layout.Pin(a);
		scene.Presenter.Refresh();

		LayoutDocument document = scene.DocumentOf("renamed");

		Assert.IsTrue((bool)document.GetValue(DocumentTabHeader.IsDirtyProperty));
		Assert.IsTrue((bool)document.GetValue(DocumentTabHeader.IsPinnedProperty));
		Assert.IsFalse((bool)document.GetValue(DocumentTabHeader.IsPreviewProperty));
	}

	[TestMethod]
	public async Task TheActiveTabOfTheLayout_IsTheSelectedDocumentOfItsPane()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		AvalonDockTestHost.Settle();

		Assert.AreSame(scene.DocumentOf("b"), scene.PaneOf("b").SelectedContent);

		scene.Layout.Activate(a);
		AvalonDockTestHost.Settle();

		Assert.AreSame(scene.DocumentOf("a"), scene.PaneOf("a").SelectedContent);
		Assert.AreSame(scene.DocumentOf("a"), scene.Root.ActiveContent);
	}

	[TestMethod]
	public async Task ASelectionThatAPersonMakes_ActivatesTheTabInTheLayout()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		AvalonDockTestHost.Settle();

		scene.PaneOf("a").SelectedContentIndex = scene.PaneOf("a").IndexOf(scene.DocumentOf("a"));
		scene.DocumentOf("a").IsActive = true;

		AvalonDockTestHost.Settle();

		Assert.AreSame(a, scene.Layout.ActiveTab);
	}

	[TestMethod]
	public async Task AReorderAcrossThePinBorder_IsRepairedInTheLibraryAndKeepsThePinnedTabFirst()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");
		_ = scene.Open("c");

		scene.Layout.Pin(a);
		AvalonDockTestHost.Settle();

		LayoutDocumentPane pane = scene.PaneOf("a");

		pane.MoveChild(pane.IndexOf(scene.DocumentOf("b")), 0);
		AvalonDockTestHost.Settle();

		Assert.AreEqual("[a b c]", scene.ShowGroups());
		Assert.AreSequenceEqual(["a", "b", "c"], [.. pane.Children.Select(content => content.Title)]);
	}

	[TestMethod]
	public async Task AReorderThatTheRulesAllow_ChangesTheStripOfTheLayout()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");
		_ = scene.Open("b");
		_ = scene.Open("c");

		AvalonDockTestHost.Settle();

		LayoutDocumentPane pane = scene.PaneOf("a");

		pane.MoveChild(2, 0);
		AvalonDockTestHost.Settle();

		Assert.AreEqual("[c a b]", scene.ShowGroups());
	}

	[TestMethod]
	public async Task TheStripOfAnOverflowingPane_NeverReordersTheModelWhenTheSelectedTabDoesNotFit()
	{
		await using var scene = new AvalonDockTestHost();

		scene.Window.Width = 260;
		scene.Window.Height = 300;

		string[] names = [.. Enumerable.Range(0, 24).Select(index => "a-document-with-a-long-name-" + index)];

		foreach (string name in names)
			_ = scene.Open(name);

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();
		AvalonDockTestHost.Settle();

		LayoutDocumentPane pane = scene.PaneOf(names[0]);

		Assert.AreSequenceEqual(names, [.. pane.Children.Select(content => content.Title)]);
		Assert.AreEqual(scene.DocumentOf(names[^1]), pane.SelectedContent);
		Assert.AreEqual("[" + string.Join(' ', names) + "]", scene.ShowGroups());

		TabItem[] visible = [.. FindVisual<TabItem>(scene.Manager).Where(static tab => tab.Visibility == System.Windows.Visibility.Visible)];

		Assert.IsTrue(visible.Any(static tab => tab.IsSelected), "The selected tab shows although it does not fit.");
	}

	[TestMethod]
	public async Task AFloatingAreaWithBounds_OpensItsWindowAtTheBoundsAndAWindowThatMoves_ChangesTheAreaBounds()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		EditorArea area = scene.Layout.Float(b, new WindowBounds(X: 140, Y: 160, Width: 640, Height: 480));

		AvalonDockTestHost.Settle();

		LayoutFloatingWindowControl control = Assert.ContainsSingle(scene.Manager.FloatingWindows);
		WindowBounds opened = control.GetBounds();

		Assert.IsLessThan(8, Math.Abs(opened.Width - 640), $"The window opens at the width of the area, not {opened}.");
		Assert.IsLessThan(8, Math.Abs(opened.Height - 480));

		control.Left += 37;
		control.Top += 21;

		AvalonDockTestHost.Settle();

		Assert.AreEqual(control.GetBounds(), area.Bounds, "The area takes the bounds of the window after a person moves it.");
	}

	[TestMethod]
	public async Task TheCloseOfAFloatingWindowThatHoldsSeveralDocuments_ClosesTheirTabsAndTheArea()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

		_ = scene.Open("c", b.Group);

		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b.Group!);
		AvalonDockTestHost.Settle();

		LayoutDocumentFloatingWindowControl control = Assert.IsInstanceOfType<LayoutDocumentFloatingWindowControl>(
			Assert.ContainsSingle(scene.Manager.FloatingWindows)
		);

		control.CloseWindowCommand.Execute(null);

		Assert.IsTrue(b.IsOpen, "The tabs close after the closer ran.");

		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.AreEqual("[a]", scene.ShowGroups());
		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.IsEmpty(scene.Windows);
	}

	[TestMethod]
	public async Task AFloatingWindowThatItsCloseButtonClosed_LeavesNoEmptyWindowBehind()
	{
		using var logger = new RecordingLogger();
		await using var scene = new AvalonDockTestHost(logger);

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b);
		AvalonDockTestHost.Settle();

		LayoutFloatingWindowControl control = Assert.ContainsSingle(scene.Manager.FloatingWindows);

		// The library cancels this close and asks for the documents to close, which is what the button of the window does.
		control.Close();

		AvalonDockTestHost.Settle();
		AvalonDockTestHost.Settle();

		Assert.AreEqual("[a]", scene.ShowGroups());
		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.IsEmpty(scene.Windows);
		Assert.IsEmpty(scene.Manager.FloatingWindows, "No window without a document stays open.");
		Assert.IsEmpty(scene.Root.FloatingWindows, "The model of the library holds no window that a later restore would show again.");
		Assert.IsFalse(control.IsVisible);
		Assert.AreEqual(1, scene.Detached);
		Assert.IsFalse(logger.HasEntryAtLeast(Microsoft.Extensions.Logging.LogLevel.Error), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public async Task AWindowThatTheLayoutClosesInTheTurnItOpened_IsNeverShownAfterItClosed()
	{
		using var logger = new RecordingLogger();
		await using var scene = new AvalonDockTestHost(logger);

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b);
		scene.Layout.Move(b, a.Group!);

		AvalonDockTestHost.Settle();

		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.IsEmpty(scene.Windows);
		Assert.IsEmpty(scene.Manager.FloatingWindows);
		Assert.AreEqual("[a b]", scene.ShowGroups());
		Assert.IsFalse(logger.HasEntryAtLeast(Microsoft.Extensions.Logging.LogLevel.Error), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public async Task TheHeaderOfATab_NamesItsTab()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		LayoutDocumentTabItem header = FindVisual<LayoutDocumentTabItem>(scene.Manager).First(candidate => candidate.Model == scene.DocumentOf("a"));

		Assert.AreSame(a, scene.Presenter.TabOfHeader(header));
		Assert.IsNull(scene.Presenter.TabOfHeader(scene.Window));
	}

	[TestMethod]
	public async Task EachTabOfAPane_TakesTheTitleOfItsDocumentAsItsAutomationName()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");
		_ = scene.Open("b");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();
		AvalonDockTestHost.Settle();

		string[] names = [.. FindVisual<TabItem>(scene.Manager).Select(AutomationProperties.GetName).Where(static name => name.Length > 0)];

		Assert.AreSequenceEqual(["a", "b"], names);
	}

	[TestMethod]
	public async Task APressOfTheRightButtonOnTheHeaderOfATab_GivesTheManagerTheMenuThatTheHostAnswersForThatTab()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		foreach (EditorTab tab in new[] { a, b, a })
		{
			LayoutDocumentTabItem header = FindVisual<LayoutDocumentTabItem>(scene.Manager)
				.First(candidate => candidate.Model == scene.DocumentOf((string)tab.Tag!));

			scene.Presenter.PrepareTabMenu(header);

			Assert.AreSequenceEqual(
				["Pin " + tab.Tag],
				[.. scene.Manager.DocumentContextMenu.Items.OfType<MenuItem>().Select(item => (string)item.Header)]
			);
		}

		Assert.AreSequenceEqual([a, b, a], scene.MenuTabs);
	}

	[TestMethod]
	public async Task ANullAnswerAfterAMenu_GivesTheManagerTheMenuOfAvalonDockAgain()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.NoMenuTabs.Add(b);

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		ContextMenu? ownMenu = scene.Manager.DocumentContextMenu;

		Assert.IsNotNull(ownMenu, "The theme of the library gives the manager a menu of its own.");

		scene.Presenter.PrepareTabMenu(HeaderOf(scene, a));

		Assert.AreNotSame(ownMenu, scene.Manager.DocumentContextMenu);

		scene.Presenter.PrepareTabMenu(HeaderOf(scene, b));

		Assert.AreSame(ownMenu, scene.Manager.DocumentContextMenu, "A null answer shows the menu of AvalonDock, not the menu built for tab a.");
		Assert.AreEqual(System.Windows.DependencyProperty.UnsetValue, scene.Manager.ReadLocalValue(DockingManager.DocumentContextMenuProperty));
	}

	[TestMethod]
	public async Task ANullAnswerAfterAMenu_GivesTheManagerTheMenuTheHostSetBeforeTheFirstAnswer()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.NoMenuTabs.Add(b);

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		var hostMenu = new ContextMenu();

		scene.Manager.DocumentContextMenu = hostMenu;
		scene.Presenter.PrepareTabMenu(HeaderOf(scene, a));

		Assert.AreNotSame(hostMenu, scene.Manager.DocumentContextMenu);

		scene.Presenter.PrepareTabMenu(HeaderOf(scene, b));

		Assert.AreSame(hostMenu, scene.Manager.DocumentContextMenu);
	}

	[TestMethod]
	public async Task Dispose_GivesTheManagerTheMenuItHeldBeforeTheFirstAnswer()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		ContextMenu? ownMenu = scene.Manager.DocumentContextMenu;

		scene.Presenter.PrepareTabMenu(HeaderOf(scene, a));

		Assert.AreNotSame(ownMenu, scene.Manager.DocumentContextMenu);

		scene.Presenter.Dispose();

		Assert.AreSame(ownMenu, scene.Manager.DocumentContextMenu);
		Assert.AreEqual(System.Windows.DependencyProperty.UnsetValue, scene.Manager.ReadLocalValue(DockingManager.DocumentContextMenuProperty));
	}

	[TestMethod]
	public async Task Dispose_GivesTheManagerTheMenuTheHostSetBeforeTheFirstAnswer()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab a = scene.Open("a");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		var hostMenu = new ContextMenu();

		scene.Manager.DocumentContextMenu = hostMenu;
		scene.Presenter.PrepareTabMenu(HeaderOf(scene, a));
		scene.Presenter.Dispose();

		Assert.AreSame(hostMenu, scene.Manager.DocumentContextMenu);
	}

	[TestMethod]
	public async Task ANullAnswerBeforeAnyMenu_LeavesTheMenuTheHostBoundToTheManager()
	{
		await using var scene = new AvalonDockTestHost();

		EditorTab b = scene.Open("b");

		scene.NoMenuTabs.Add(b);

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		var hostMenu = new ContextMenu();

		_ = BindingOperations.SetBinding(scene.Manager, DockingManager.DocumentContextMenuProperty, new Binding { Source = hostMenu });

		scene.Presenter.PrepareTabMenu(HeaderOf(scene, b));

		Assert.AreSame(hostMenu, scene.Manager.DocumentContextMenu);
		Assert.IsTrue(BindingOperations.IsDataBound(scene.Manager, DockingManager.DocumentContextMenuProperty), "The binding of the host stays.");
	}

	[TestMethod]
	public async Task AMenuTheHostBoundToTheManager_ComesBackAfterANullAnswerAndAfterDispose()
	{
		await using var scene = new AvalonDockTestHost();

		var hostMenu = new ContextMenu();

		_ = scene.Open("a");
		scene.NoMenuTabs.Add(scene.Open("b"));

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		_ = BindingOperations.SetBinding(scene.Manager, DockingManager.DocumentContextMenuProperty, new Binding { Source = hostMenu });

		AssertHostMenuComesBack(scene, hostMenu);

		Assert.IsTrue(BindingOperations.IsDataBound(scene.Manager, DockingManager.DocumentContextMenuProperty), "The binding of the host stays.");
	}

	[TestMethod]
	public async Task AMenuTheHostReferencedAsAResource_ComesBackAfterANullAnswerAndAfterDispose()
	{
		await using var scene = new AvalonDockTestHost();

		var hostMenu = new ContextMenu();

		_ = scene.Open("a");
		scene.NoMenuTabs.Add(scene.Open("b"));

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		scene.Manager.Resources["HostTabMenu"] = hostMenu;
		scene.Manager.SetResourceReference(DockingManager.DocumentContextMenuProperty, "HostTabMenu");

		AssertHostMenuComesBack(scene, hostMenu);
	}

	[TestMethod]
	public async Task AfterDispose_ThePresenterStopsFollowingTheLayout()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		AvalonDockTestHost.Settle();

		scene.Presenter.Dispose();

		_ = scene.Open("b");
		AvalonDockTestHost.Settle();

		Assert.HasCount(1, scene.Documents);
	}

	[TestMethod]
	public async Task AFloatingWindow_IsHandedToTheHostWhenItOpensAndReleasedWhenItCloses()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b);
		AvalonDockTestHost.Settle();

		_ = Assert.ContainsSingle(scene.Attached);
		Assert.AreEqual(0, scene.Detached);

		scene.DocumentOf("b").DockAsDocument();
		AvalonDockTestHost.Settle();

		Assert.AreEqual(1, scene.Detached);
	}

	[TestMethod]
	public async Task AFloatingWindowThatClosed_HoldsNoHandlerOfThePresenter()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		AvalonDockTestHost.Settle();

		_ = scene.Layout.Float(b);
		AvalonDockTestHost.Settle();

		System.Windows.Window window = Assert.ContainsSingle(scene.Attached);

		Assert.IsGreaterThan(0, PresenterHandlersOf(window).Count);

		scene.DocumentOf("b").DockAsDocument();
		AvalonDockTestHost.Settle();

		Assert.AreEqual(1, scene.Detached);
		Assert.IsEmpty(PresenterHandlersOf(window));
	}

	// The handlers that the presenter's assembly owns on the window: the routed ones of SizeChanged and the delegates of the events that Window keeps in fields.
	private static List<Delegate> PresenterHandlersOf(System.Windows.Window window)
	{
		var handlers = new List<Delegate>();

		object? store = typeof(System.Windows.UIElement)
			.GetProperty("EventHandlersStore", BindingFlags.Instance | BindingFlags.NonPublic)!
			.GetValue(window);

		if (
			store
				?.GetType()
				.GetMethod("GetRoutedEventHandlers", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
				?.Invoke(store, [System.Windows.FrameworkElement.SizeChangedEvent])
			is System.Windows.RoutedEventHandlerInfo[] routed
		)
		{
			handlers.AddRange(routed.Select(info => info.Handler));
		}

		foreach (string name in new[] { "Closed", "LocationChanged", "StateChanged" })
		{
			if (typeof(System.Windows.Window).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(window) is Delegate field)
				handlers.AddRange(field.GetInvocationList());
		}

		return [.. handlers.Where(handler => handler.Method.DeclaringType?.Assembly == typeof(EditorAvalonDockPresenter).Assembly)];
	}

	private static LayoutDocumentTabItem HeaderOf(AvalonDockTestHost scene, EditorTab tab) =>
		FindVisual<LayoutDocumentTabItem>(scene.Manager).First(candidate => candidate.Model == scene.DocumentOf((string)tab.Tag!));

	// The manager holds the menu already, and the host answers a menu for tab a and none for tab b.
	private static void AssertHostMenuComesBack(AvalonDockTestHost scene, ContextMenu hostMenu)
	{
		EditorTab a = scene.Layout.Groups.SelectMany(static group => group.Tabs).Single(static tab => (string)tab.Tag! == "a");
		EditorTab b = scene.Layout.Groups.SelectMany(static group => group.Tabs).Single(static tab => (string)tab.Tag! == "b");

		Assert.AreSame(hostMenu, scene.Manager.DocumentContextMenu);

		scene.Presenter.PrepareTabMenu(HeaderOf(scene, a));

		Assert.AreNotSame(hostMenu, scene.Manager.DocumentContextMenu);

		scene.Presenter.PrepareTabMenu(HeaderOf(scene, b));

		Assert.AreSame(hostMenu, scene.Manager.DocumentContextMenu, "A null answer gives back the menu that the manager had.");

		scene.Presenter.PrepareTabMenu(HeaderOf(scene, a));

		Assert.AreNotSame(hostMenu, scene.Manager.DocumentContextMenu);

		scene.Presenter.Dispose();

		Assert.AreSame(hostMenu, scene.Manager.DocumentContextMenu, "Dispose gives back the menu that the manager had.");
	}

	private static IEnumerable<T> FindVisual<T>(System.Windows.DependencyObject root)
		where T : System.Windows.DependencyObject
	{
		int count = VisualTreeHelper.GetChildrenCount(root);

		for (int i = 0; i < count; i++)
		{
			System.Windows.DependencyObject child = VisualTreeHelper.GetChild(root, i);

			if (child is T match)
				yield return match;

			foreach (T nested in FindVisual<T>(child))
				yield return nested;
		}
	}
}
