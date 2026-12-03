using Avalonia;
using Avalonia.Controls;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.Windowing;
using Nickelony.Toolkit.Windowing.Avalonia;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia.Tests;

[TestClass]
public sealed class EditorDockGestureTests
{
	[TestMethod]
	public async Task ADocumentThatTheLibraryMovesToAnotherDock_MovesItsTabToThatGroup()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");
			EditorTab b = scene.Open("b");
			EditorTab c = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "c", documentUri: TestDocumentUris.Of("c"));

			DockTestHost.Settle();

			scene.Factory.MoveDockable(
				sourceDock: scene.DockOf("b"),
				targetDock: scene.DockOf("c"),
				sourceDockable: scene.DocumentOf("b"),
				targetDockable: scene.DocumentOf("c")
			);

			DockTestHost.Settle();

			Assert.AreSame(c.Group, b.Group);
			Assert.AreNotSame(a.Group, b.Group);
			Assert.AreEqual("[a] [b c]", scene.ShowGroups().Replace("[c b]", "[b c]", StringComparison.Ordinal));
		});
	}

	[TestMethod]
	public async Task ADocumentThatTheLibrarySplitsIntoANewDock_GetsAGroupBesideItsOldOne()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");
			_ = scene.Open("b");

			DockTestHost.Settle();

			scene.Factory.NewHorizontalDocumentDock(scene.DocumentOf("b"));
			DockTestHost.Settle();

			Assert.AreEqual("[a] [b]", scene.ShowGroups());

			EditorSplit split = Assert.IsInstanceOfType<EditorSplit>(scene.Layout.MainArea.Root);

			Assert.AreEqual(EditorSplitOrientation.Columns, split.Orientation);
		});
	}

	[TestMethod]
	public async Task ADocumentThatTheLibraryFloats_FloatsItsTabIntoAnAreaOfItsOwn()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");

			EditorTab b = scene.Open("b");

			DockTestHost.Settle();

			scene.Factory.FloatDockable(scene.DocumentOf("b"));
			DockTestHost.Settle();

			EditorArea area = Assert.ContainsSingle(scene.Layout.FloatingAreas);

			Assert.AreSame(b.Group, area.Root);
			Assert.AreEqual("[a] [b]", scene.ShowGroups());
		});
	}

	[TestMethod]
	public async Task TheOnlyDocumentOfADockThatTheLibraryFloats_FloatsTheGroupAndKeepsItsIdentity()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");
			EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

			DockTestHost.Settle();

			EditorGroup group = b.Group!;

			scene.Factory.FloatDockable(scene.DocumentOf("b"));
			DockTestHost.Settle();

			Assert.AreSame(group, b.Group);
			Assert.AreSame(group, Assert.ContainsSingle(scene.Layout.FloatingAreas).Root);
			Assert.AreEqual("[a] [b]", scene.ShowGroups());
			Assert.HasCount(2, scene.DocumentDocks);
		});
	}

	[TestMethod]
	public async Task TheOnlyDocumentOfADockThatDropsOnAnEdgeAfterAnEdgeDrop_KeepsItsGroupAndItsContent()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");

			EditorTab b = scene.Open("b");

			_ = scene.Open("c");

			DockTestHost.Settle();

			IDockManager manager = Assert.IsInstanceOfType<DockControl>(scene.Presenter.Root).DockManager;

			// The first drop makes a dock that the library owns, which it removes when its last document leaves.
			Assert.IsTrue(
				manager.ValidateDockable(
					sourceDockable: scene.DocumentOf("b"),
					targetDockable: scene.DockOf("a"),
					action: DragAction.Move,
					operation: DockOperation.Right,
					bExecute: true
				)
			);

			DockTestHost.Settle();

			Assert.AreEqual("[a c] [b]", scene.ShowGroups());

			EditorGroup group = b.Group!;

			Assert.IsTrue(
				manager.ValidateDockable(
					sourceDockable: scene.DocumentOf("b"),
					targetDockable: scene.DockOf("a"),
					action: DragAction.Move,
					operation: DockOperation.Left,
					bExecute: true
				)
			);

			DockTestHost.Settle();

			Assert.AreSame(group, b.Group);
			Assert.AreEqual("[b] [a c]", scene.ShowGroups());
			Assert.AreSame(scene.DockOf("b"), scene.DocumentOf("b").Owner);
			Assert.HasCount(3, scene.Created, "The content of a tab is asked for once.");
			Assert.HasCount(2, scene.DocumentDocks);
		});
	}

	[TestMethod]
	public async Task TheOnlyDocumentOfADockThatTheLibraryMovesToANewDock_KeepsItsGroup()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");
			EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: TestDocumentUris.Of("b"));

			DockTestHost.Settle();

			EditorGroup group = b.Group!;

			scene.Factory.NewHorizontalDocumentDock(scene.DocumentOf("b"));
			DockTestHost.Settle();

			Assert.AreSame(group, b.Group);
			Assert.HasCount(2, scene.Layout.Groups);
			Assert.AreEqual("[a] [b]", scene.ShowGroups());
			Assert.HasCount(2, scene.DocumentDocks, "The emptied dock of the library is gone.");
		});
	}

	[TestMethod]
	public async Task TheOnlyDockOfTheMainAreaThatTheLibraryFloats_LeavesTheMainAreaWithAnEmptyGroup()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");

			DockTestHost.Settle();

			EditorGroup group = a.Group!;

			scene.Factory.FloatDockable(scene.DocumentOf("a"));
			DockTestHost.Settle();

			Assert.AreSame(group, a.Group);
			Assert.AreSame(group, Assert.ContainsSingle(scene.Layout.FloatingAreas).Root);
			Assert.AreEqual("[] [a]", scene.ShowGroups());
			Assert.HasCount(2, scene.DocumentDocks);
		});
	}

	[TestMethod]
	public async Task AFloatingWindowThatAPersonResizesAndMoves_KeepsItsBoundsWhenTheLayoutChanges()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");

			EditorTab b = scene.Open("b");

			DockTestHost.Settle();

			scene.Factory.FloatDockable(scene.DocumentOf("b"));
			DockTestHost.Settle();

			Window host = Assert.ContainsSingle(scene.Attached);
			WindowBounds initial = host.GetBounds();

			host.Position = new PixelPoint(120, 140);
			host.Width = 701;
			host.Height = 502;

			DockTestHost.Settle();

			WindowBounds moved = host.GetBounds();
			EditorArea area = Assert.ContainsSingle(scene.Layout.FloatingAreas);

			Assert.AreNotEqual(initial, moved);
			Assert.AreEqual(moved, area.Bounds, "The layout follows the window that a person resized.");

			_ = scene.Open("c");

			DockTestHost.Settle();

			Assert.AreEqual(moved, host.GetBounds(), "The window keeps its bounds.");
			Assert.AreEqual(moved, area.Bounds);
			Assert.IsTrue(b.IsOpen);
		});
	}

	[TestMethod]
	public async Task AFloatingWindowThatIsMaximized_KeepsTheBoundsItReturnsToInTheLayout()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");
			_ = scene.Open("b");

			DockTestHost.Settle();

			scene.Factory.FloatDockable(scene.DocumentOf("b"));
			DockTestHost.Settle();

			Window host = Assert.ContainsSingle(scene.Attached);

			host.Position = new PixelPoint(120, 140);
			host.Width = 701;
			host.Height = 502;

			DockTestHost.Settle();

			EditorArea area = Assert.ContainsSingle(scene.Layout.FloatingAreas);
			WindowBounds normal = area.Bounds!.Value;

			host.WindowState = WindowState.Maximized;
			host.Position = new PixelPoint(0, 0);
			host.Width = 1280;
			host.Height = 720;

			DockTestHost.Settle();

			Assert.IsTrue(area.IsMaximized);
			Assert.AreEqual(normal, area.Bounds, "A layout saved while the window is maximized reopens it at the bounds it returns to.");
		});
	}

	[TestMethod]
	public async Task ADocumentThatTheLibraryCloses_ClosesItsTabThroughTheCloser()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");

			EditorTab b = scene.Open("b");

			DockTestHost.Settle();

			scene.Factory.CloseDockable(scene.DocumentOf("b"));

			await HeadlessTestHelpers.WaitUntilAsync(
				() =>
				{
					DockTestHost.Settle();
					return !b.IsOpen;
				},

				"The tab did not close."
			);

			Assert.AreEqual("[a]", scene.ShowGroups());
			Assert.HasCount(1, scene.Documents);
		});
	}

	[TestMethod]
	public async Task AFloatingWindow_IsHandedToTheHostOnce_AndTheAttachmentEndsWhenTheWindowCloses()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");

			EditorTab b = scene.Open("b");

			DockTestHost.Settle();

			scene.Factory.FloatDockable(scene.DocumentOf("b"));
			DockTestHost.Settle();

			Assert.ContainsSingle(scene.Attached);
			Assert.AreEqual(0, scene.Detached);

			scene.Factory.CloseWindow(Assert.ContainsSingle(scene.Windows));

			await HeadlessTestHelpers.WaitUntilAsync(
				() =>
				{
					DockTestHost.Settle();
					return scene.Detached == 1;
				},

				"The attachment of the window did not end."
			);

			Assert.IsFalse(b.IsOpen);
			Assert.ContainsSingle(scene.Attached);
		});
	}

	[TestMethod]
	public async Task ADisposedPresenter_EndsTheAttachmentsOfTheWindowsThatAreStillOpen()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");
			_ = scene.Open("b");

			DockTestHost.Settle();

			scene.Factory.FloatDockable(scene.DocumentOf("b"));
			DockTestHost.Settle();

			Assert.ContainsSingle(scene.Attached);
			Assert.AreEqual(0, scene.Detached);

			scene.Presenter.Dispose();

			Assert.AreEqual(1, scene.Detached);

			scene.Presenter.Dispose();

			Assert.AreEqual(1, scene.Detached);
		});
	}

	[TestMethod]
	public async Task AWindowThatADropEmptied_IsLetThroughAndTheTabThatMovedOutStaysOpen()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");
			EditorTab b = scene.Open("b");

			DockTestHost.Settle();

			scene.Factory.FloatDockable(scene.DocumentOf("b"));
			DockTestHost.Settle();

			IDockWindow window = Assert.ContainsSingle(scene.Windows);

			scene.Factory.MoveDockable(
				sourceDock: scene.DockOf("b"),
				targetDock: scene.DockOf("a"),
				sourceDockable: scene.DocumentOf("b"),
				targetDockable: scene.DocumentOf("a")
			);

			Assert.IsTrue(scene.Factory.OnWindowClosing(window), "A window that no document stands in closes at once.");

			await HeadlessTestHelpers.WaitUntilAsync(
				() =>
				{
					DockTestHost.Settle();
					return scene.Layout.FloatingAreas.Count == 0;
				},

				"The floating area did not go."
			);

			Assert.IsTrue(b.IsOpen);
			Assert.AreSame(a.Group, b.Group);
			Assert.AreEqual("[a b]", scene.ShowGroups());
		});
	}

	[TestMethod]
	public async Task AWindowThatTheLibraryCloses_ClosesTheTabsOfItsAreaAsOne()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");

			EditorTab b = scene.Open("b");

			DockTestHost.Settle();

			scene.Factory.FloatDockable(scene.DocumentOf("b"));
			DockTestHost.Settle();

			scene.Factory.CloseWindow(Assert.ContainsSingle(scene.Windows));

			await HeadlessTestHelpers.WaitUntilAsync(
				() =>
				{
					DockTestHost.Settle();
					return !b.IsOpen;
				},

				"The tab of the window did not close."
			);

			Assert.IsEmpty(scene.Layout.FloatingAreas);
			Assert.AreEqual("[a]", scene.ShowGroups());
		});
	}
}
