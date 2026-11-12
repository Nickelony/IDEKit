using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

[TestClass]
public sealed class TreeListSeamTests
{
	[TestMethod]
	public void MovePreview_OpensThePreviewAtTheFirstPositionAndFollowsFromThere()
	{
		object handle = TreeListSeam.CreatePreview(owner: new Border(), text: "2 items", background: Brushes.Black, foreground: Brushes.White);
		Window preview = (Window)handle;

		Assert.IsFalse(preview.IsVisible, "A preview with no position yet stays hidden instead of flashing at the corner of the screen.");

		TreeListSeam.MovePreview(handle, screenX: 300.0, screenY: 200.0);

		Assert.IsTrue(preview.IsVisible);
		Assert.AreEqual(new PixelPoint(316, 216), preview.Position);

		TreeListSeam.MovePreview(handle, screenX: 10.0, screenY: 20.0);

		Assert.AreEqual(new PixelPoint(26, 36), preview.Position);

		TreeListSeam.ClosePreview(handle);
	}

	[TestMethod]
	public void TheWindowPreview_FollowsThePositionThatTheSystemReports_AndWhatTheWindowSawOnlyWhenItReportsNone()
	{
		bool reports = true;

		TreeListDragPreview preview = new(
			(object handle, out double x, out double y) =>
			{
				x = 500.0;
				y = 400.0;

				return reports;
			}
		);

		preview.Show(new Border(), "2 items", TreeListTheme.Light);

		Window window = (Window)preview.Handle!;

		Assert.AreEqual(new PixelPoint(516, 416), window.Position);

		preview.HandleSeen(10.0, 20.0);

		Assert.AreEqual(new PixelPoint(516, 416), window.Position, "A position the system reports wins over one the window saw.");

		reports = false;
		preview.HandleSeen(300.0, 200.0);

		Assert.AreEqual(new PixelPoint(316, 216), window.Position);

		preview.Close();
	}

	[TestMethod]
	public void TryReadPointer_OfAnOverlay_ReportsNoPosition_BecauseItStaysInsideTheWindow()
	{
		using HostWindow window = new() { Width = 300.0, Height = 200.0, Content = new Border() };

		window.Show();

		TreeListPreviewOverlay overlay = TreeListPreviewOverlay.Open((Border)window.Content, new Border())!;

		Assert.IsFalse(TreeListSeam.TryReadPointer(overlay, out double x, out double y));
		Assert.AreEqual(0.0, x);
		Assert.AreEqual(0.0, y);

		overlay.Close();
	}

	[TestMethod]
	public void TheOverlayPreview_StartsHidden_FollowsThePositionInTheWindow_AndLeavesTheLayerWhenClosed()
	{
		using HostWindow window = new() { Width = 300.0, Height = 200.0, Content = new Border() };

		window.Show();

		Border frame = new();
		TreeListPreviewOverlay overlay = TreeListPreviewOverlay.Open((Border)window.Content, frame)!;
		OverlayLayer layer = OverlayLayer.GetOverlayLayer(window)!;

		Assert.IsNotNull(overlay);
		Assert.IsFalse(frame.IsVisible, "A preview with no position yet stays hidden.");
		Assert.IsFalse(frame.IsHitTestVisible, "The preview never takes a pointer event from the list under it.");
		Assert.Contains(frame, layer.Children);

		PixelPoint screen = window.PointToScreen(new Point(30.0, 40.0));

		overlay.Move(screen.X, screen.Y);

		Assert.IsTrue(frame.IsVisible);
		Assert.AreEqual(30.0 + TreeListPreviewOverlay.Offset, Canvas.GetLeft(frame));
		Assert.AreEqual(40.0 + TreeListPreviewOverlay.Offset, Canvas.GetTop(frame));

		overlay.Close();

		Assert.DoesNotContain(frame, layer.Children);
	}

	[TestMethod]
	public void TheOverlay_OfAnElementOutsideAnyWindow_IsNotOpened() => Assert.IsNull(TreeListPreviewOverlay.Open(new Border(), new Border()));

	[TestMethod]
	[DataRow("Avalonia.Wayland", true)]
	[DataRow("Avalonia.Wayland.Server", true)]
	[DataRow("Avalonia.X11", false)]
	[DataRow("Avalonia.Native", false)]
	[DataRow("Avalonia.Win32", false)]
	[DataRow("Avalonia.Headless", false)]
	[DataRow(null, false)]
	public void TheOverlay_IsNeededOnlyForTheNativeWaylandPlatform(string? platformNamespace, bool expected) =>
		Assert.AreEqual(expected, TreeListPreviewOverlay.IsNeededFor(platformNamespace));

	[TestMethod]
	public void TrackPointer_OfAnElementInAWindow_StopsFollowingWhenDisposed()
	{
		using HostWindow window = new() { Width = 200.0, Height = 100.0, Content = new Border() };

		window.Show();

		IDisposable tracking = TreeListSeam.TrackPointer((Border)window.Content, (_, _) => { });

		tracking.Dispose();
		tracking.Dispose();
	}

	[TestMethod]
	public void TrackPointer_OfAnElementOutsideAnyWindow_FollowsNothing()
	{
		IDisposable tracking = TreeListSeam.TrackPointer(new Border(), (_, _) => { });
		tracking.Dispose();
	}

	[TestMethod]
	public void TheEditBox_ReportsTheComposition_FromThePreeditTextOfItsPresenter()
	{
		TextBox box = TreeListSeam.CreateEditBox();
		List<bool> states = [];

		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		using HostWindow window = new() { Width = 200.0, Height = 100.0, Content = box };

		window.Show();

		TextPresenter presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();

		presenter.PreeditText = "ni";
		presenter.PreeditText = "ni hao";
		presenter.PreeditText = string.Empty;

		CollectionAssert.AreEqual(new[] { true, true, false }, states);
	}
}
