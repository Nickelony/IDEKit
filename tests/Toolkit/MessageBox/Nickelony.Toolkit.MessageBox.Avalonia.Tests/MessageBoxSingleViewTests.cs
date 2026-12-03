using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

/// <summary>
/// Verifies that a box takes any top level as its owner: a top level that is no window, such as the view of a single-view
/// application, shows the box as an overlay in it, and the same answer comes back.
/// </summary>
[TestClass]
public sealed class MessageBoxSingleViewTests
{
	[TestMethod]
	public void ShowAsync_TakesAnyTopLevelAsTheOwner()
	{
		var owner = new ViewTopLevel();

		owner.ApplyTemplate();

		Task<MessageBoxOutcome> outcome = MessageBoxPresenter.ShowAsync(owner, "Save the changes?", buttons: MessageBoxButtons.YesNo);

		ModalOverlay overlay = Assert.ContainsSingle(OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<ModalOverlay>());

		var content = (MessageBoxContent)overlay.Content!;

		MessageBoxPresenterTestHelpers.Click(content.Buttons[1]);

		Assert.AreEqual(MessageBoxOutcome.No, MessageBoxPresenterTestHelpers.Await(outcome));
		Assert.IsEmpty(OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<ModalOverlay>());
	}

	// A top level that is no window, as a host that shows several views has: the headless platform creates no embeddable top level, so the
	// platform implementation of a window stands in, and the template carries the layer manager that gives the top level its overlay layer.
	private sealed class ViewTopLevel : TopLevel
	{
		internal ViewTopLevel()
			: base(PlatformManager.CreateWindow())
		{
			Width = 400;
			Height = 300;

			Template = new FuncControlTemplate<ViewTopLevel>(
				(_, scope) =>
					new VisualLayerManager
					{
						EnableOverlayLayer = true,
						Child = new ContentPresenter { Name = "PART_ContentPresenter" }.RegisterInNameScope(scope),
					}
			);

			Content = new Border();
		}

		protected override Type StyleKeyOverride => typeof(TopLevel);
	}
}
