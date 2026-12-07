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
}
