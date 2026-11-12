using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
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
