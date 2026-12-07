using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia.Tests;

[TestClass]
public sealed class EditorDockPinnedTabTests
{
	[TestMethod]
	public async Task ThePinOfATab_DecidesWhetherItsDocumentCanClose()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");

			_ = scene.Open("b");

			DockTestHost.Settle();

			Assert.IsTrue(scene.DocumentOf("a").CanClose);

			scene.Layout.Pin(a);
			DockTestHost.Settle();

			Assert.IsFalse(scene.DocumentOf("a").CanClose, "A pinned tab offers no close gesture.");
			Assert.IsTrue(scene.DocumentOf("b").CanClose);

			scene.Layout.Unpin(a);
			DockTestHost.Settle();

			Assert.IsTrue(scene.DocumentOf("a").CanClose);
		});
	}

	[TestMethod]
	public async Task AMiddleClickOnTheTabOfAPinnedDocument_DoesNotCloseIt()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");
			EditorTab b = scene.Open("b");

			scene.Layout.Pin(a);
			DockTestHost.Settle();
			scene.Window.UpdateLayout();

			// The closes run in the order they were asked, so when the tab that is not pinned has closed, a close of the pinned tab would have run.
			MiddleClick(scene, "a");
			MiddleClick(scene, "b");

			await HeadlessTestHelpers.WaitUntilAsync(
				() =>
				{
					DockTestHost.Settle();
					return !b.IsOpen;
				},

				"The middle click did not close the tab that is not pinned."
			);

			Assert.IsTrue(a.IsOpen, "The middle click does not close a pinned tab.");
		});
	}

	[TestMethod]
	public async Task TheCloserOfTheHost_StillClosesAPinnedTab()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			EditorTab a = scene.Open("a");

			_ = scene.Open("b");

			scene.Layout.Pin(a);
			DockTestHost.Settle();

			_ = await scene.Closer.CloseAsync(a);

			DockTestHost.Settle();

			Assert.IsFalse(a.IsOpen);
			Assert.AreEqual("[b]", scene.ShowGroups());
		});
	}

	[TestMethod]
	public async Task TheCloseOfAWindow_ClosesItsPinnedTabToo()
	{
		await HeadlessTestHelpers.RunAsync(async () =>
		{
			await using var scene = new DockTestHost();

			_ = scene.Open("a");

			EditorTab b = scene.Open("b");

			scene.Layout.Pin(b);
			DockTestHost.Settle();

			scene.Factory.FloatDockable(scene.DocumentOf("b"));
			DockTestHost.Settle();

			Assert.ContainsSingle(scene.Attached).Close();

			await HeadlessTestHelpers.WaitUntilAsync(
				() =>
				{
					DockTestHost.Settle();
					return !b.IsOpen;
				},

				"The pinned tab of the window did not close."
			);

			Assert.AreEqual("[a]", scene.ShowGroups());
		});
	}

	private static void MiddleClick(DockTestHost scene, string name)
	{
		DocumentTabStripItem item = scene
			.Window.GetVisualDescendants()
			.OfType<DocumentTabStripItem>()
			.Single(candidate => candidate.DataContext == scene.DocumentOf(name));

		Point point = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), scene.Window) ?? default;

		scene.Window.MouseDown(point, MouseButton.Middle);
		scene.Window.MouseUp(point, MouseButton.Middle);
	}
}
