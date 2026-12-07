using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

[TestClass]
public sealed class DragAndDropSeamTests
{
	[TestMethod]
	[DataRow(KeyModifiers.Control, false, InputModifiers.Primary)]
	[DataRow(KeyModifiers.Meta, false, InputModifiers.Secondary)]
	[DataRow(KeyModifiers.Meta, true, InputModifiers.Primary)]
	[DataRow(KeyModifiers.Control, true, InputModifiers.Secondary)]
	[DataRow(KeyModifiers.Alt | KeyModifiers.Shift, true, InputModifiers.Alt | InputModifiers.Shift)]
	[DataRow(KeyModifiers.Alt | KeyModifiers.Meta, true, InputModifiers.Alt | InputModifiers.Primary)]
	public void ReadModifiers_ReportsTheCommandKeyOfThePlatformAsPrimary(KeyModifiers keys, bool isMacOS, InputModifiers expected) =>
		Assert.AreEqual(expected, ItemsControlSeam.ReadModifiers(keys, isMacOS));

	[TestMethod]
	public void MovePreview_OpensThePreviewAtTheFirstPositionAndFollowsFromThere()
	{
		object handle = DragAndDropSeam.CreatePreview(owner: new Border(), model: new DragPreviewModel([], "2 items"), contentTemplate: null);
		var preview = (Window)handle;

		Assert.IsFalse(preview.IsVisible, "A preview with no position yet stays hidden instead of flashing at the corner of the screen.");

		DragAndDropSeam.MovePreview(handle, screenX: 300.0, screenY: 200.0);

		Assert.IsTrue(preview.IsVisible);
		Assert.AreEqual(new PixelPoint(316, 216), preview.Position);

		DragAndDropSeam.MovePreview(handle, screenX: 10.0, screenY: 20.0);

		Assert.AreEqual(new PixelPoint(26, 36), preview.Position);

		DragAndDropSeam.ClosePreview(handle);
	}

	[TestMethod]
	public void TheWindowPreview_FollowsThePositionThatTheSystemReports_AndWhatTheWindowSawOnlyWhenItReportsNone()
	{
		bool reports = true;

		DragPreviewPresenter preview = new(
			(object handle, out double x, out double y) =>
			{
				x = 500.0;
				y = 400.0;

				return reports;
			}
		);

		preview.Show(owner: new Border(), model: new DragPreviewModel([], "2 items"), contentTemplate: null);

		var window = (Window)preview.Handle!;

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
		using HostWindow window = new()
		{
			Width = 300.0,
			Height = 200.0,
			Content = new Border(),
		};

		window.Show();

		DragPreviewOverlay overlay = DragPreviewOverlay.Open((Border)window.Content, new DragPreview())!;

		Assert.IsFalse(DragAndDropSeam.TryReadPointer(overlay, out double x, out double y));
		Assert.AreEqual(0.0, x);
		Assert.AreEqual(0.0, y);

		overlay.Close();
	}

	[TestMethod]
	public void TheOverlayPreview_StartsHidden_FollowsThePositionInTheWindow_AndLeavesTheLayerWhenClosed()
	{
		using HostWindow window = new()
		{
			Width = 300.0,
			Height = 200.0,
			Content = new Border(),
		};

		window.Show();

		DragPreview frame = new();
		DragPreviewOverlay overlay = DragPreviewOverlay.Open((Border)window.Content, frame)!;
		OverlayLayer layer = OverlayLayer.GetOverlayLayer(window)!;

		Assert.IsNotNull(overlay);
		Assert.IsFalse(frame.IsVisible, "A preview with no position yet stays hidden.");
		Assert.IsFalse(frame.IsHitTestVisible, "The preview never takes a pointer event from the content under it.");
		Assert.Contains(overlay.Frame, layer.Children);

		PixelPoint screen = window.PointToScreen(new Point(30.0, 40.0));

		overlay.Move(screen.X, screen.Y);

		Assert.IsTrue(frame.IsVisible);
		Assert.AreEqual(30.0 + DragPreviewOverlay.Offset, Canvas.GetLeft(overlay.Frame));
		Assert.AreEqual(40.0 + DragPreviewOverlay.Offset, Canvas.GetTop(overlay.Frame));

		overlay.Close();

		Assert.DoesNotContain(overlay.Frame, layer.Children);
	}

	[TestMethod]
	public void TheOverlayPreview_TakesTheFontOfTheSource_AsAnInheritedValue()
	{
		using HostWindow window = new()
		{
			Width = 300.0,
			Height = 200.0,
			Content = new ContentControl { FontFamily = new FontFamily("Courier New"), FontSize = 19.0 },
		};

		window.Show();

		var source = (ContentControl)window.Content;
		var model = new DragPreviewModel([], "2 items");
		var overlay = (DragPreviewOverlay)DragAndDropSeam.CreatePreview(source, model, contentTemplate: null, isOverlayNeeded: true);

		Assert.AreEqual(19.0, overlay.Preview.FontSize);
		Assert.AreEqual("Courier New", overlay.Preview.FontFamily.Name);

		overlay.Close();
	}

	[TestMethod]
	public void AStyleOfThePreview_ThatSetsAFont_BeatsTheFontOfTheSource_OnTheOverlay()
	{
		using HostWindow window = new()
		{
			Width = 300.0,
			Height = 200.0,
			Content = new ContentControl { FontFamily = new FontFamily("Courier New"), FontSize = 19.0 },
		};

		window.Show();

		using StyleScope style = AddPreviewFontStyle(fontSize: 33.0);

		var source = (ContentControl)window.Content;
		var model = new DragPreviewModel([], "2 items");
		var overlay = (DragPreviewOverlay)DragAndDropSeam.CreatePreview(source, model, contentTemplate: null, isOverlayNeeded: true);

		window.UpdateLayout();

		Assert.AreEqual(33.0, overlay.Preview.FontSize, "A style of the preview that sets a font wins over the font of the source.");
		Assert.AreEqual("Courier New", overlay.Preview.FontFamily.Name, "A font that no style sets still comes from the source.");

		overlay.Close();
	}

	[TestMethod]
	public void AStyleOfThePreview_ThatSetsAFont_BeatsTheFontOfTheSource_OnTheWindow()
	{
		using StyleScope style = AddPreviewFontStyle(fontSize: 33.0);

		ContentControl source = new() { FontFamily = new FontFamily("Courier New"), FontSize = 19.0 };
		var window = (Window)DragAndDropSeam.CreatePreview(source, new DragPreviewModel([], "2 items"), contentTemplate: null, isOverlayNeeded: false);
		var preview = (DragPreview)window.Content!;

		window.Show();
		window.UpdateLayout();

		Assert.AreEqual(33.0, preview.FontSize, "A style of the preview that sets a font wins over the font of the source.");
		Assert.AreEqual("Courier New", preview.FontFamily.Name, "A font that no style sets still comes from the source.");

		window.Close();
	}

	[TestMethod]
	public void TheOverlay_OfAnElementOutsideAnyWindow_FallsBackToAWindowThatCarriesTheFont()
	{
		ContentControl source = new() { FontFamily = new FontFamily("Courier New"), FontSize = 19.0 };
		object handle = DragAndDropSeam.CreatePreview(source, new DragPreviewModel([], "2 items"), contentTemplate: null, isOverlayNeeded: true);

		var window = (Window)handle;

		Assert.AreEqual(19.0, ((DragPreview)window.Content!).FontSize);

		window.Close();
	}

	[TestMethod]
	public void TheOverlay_OfAnElementOutsideAnyWindow_IsNotOpened() => Assert.IsNull(DragPreviewOverlay.Open(new Border(), new DragPreview()));

	[TestMethod]
	[DataRow("Avalonia.Wayland", true)]
	[DataRow("Avalonia.Wayland.Server", true)]
	[DataRow("Avalonia.X11", false)]
	[DataRow("Avalonia.Native", false)]
	[DataRow("Avalonia.Win32", false)]
	[DataRow("Avalonia.Headless", false)]
	[DataRow(null, false)]
	public void TheOverlay_IsNeededOnlyForTheNativeWaylandPlatform(string? platformNamespace, bool expected) =>
		Assert.AreEqual(expected, DragPreviewOverlay.IsNeededFor(platformNamespace));

	[TestMethod]
	public void TrackPointer_OfAnElementInAWindow_StopsFollowingWhenDisposed()
	{
		using HostWindow window = new()
		{
			Width = 200.0,
			Height = 100.0,
			Content = new Border(),
		};

		window.Show();

		IDisposable tracking = DragAndDropSeam.TrackPointer((Border)window.Content, (_, _) => { });

		tracking.Dispose();
		tracking.Dispose();
	}

	[TestMethod]
	public void TrackPointer_OfAnElementOutsideAnyWindow_FollowsNothing()
	{
		IDisposable tracking = DragAndDropSeam.TrackPointer(new Border(), (_, _) => { });
		tracking.Dispose();
	}

	// A style of the application, which the window of a preview and the overlay layer of a window both reach.
	private static StyleScope AddPreviewFontStyle(double fontSize)
	{
		Style style = new(selector => selector.OfType<DragPreview>()) { Setters = { new Setter(TemplatedControl.FontSizeProperty, fontSize) } };

		Application.Current!.Styles.Add(style);

		return new StyleScope(style);
	}

	private sealed class StyleScope(Style style) : IDisposable
	{
		public void Dispose() => _ = Application.Current!.Styles.Remove(style);
	}
}
