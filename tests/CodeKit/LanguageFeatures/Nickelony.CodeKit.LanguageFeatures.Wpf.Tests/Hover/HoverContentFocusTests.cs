using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers that the hover never takes the keyboard focus, so a focusable element that a host builds into its content,
/// such as a link, keeps the popup open while it is pressed.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class HoverContentFocusTests
{
	[TestMethod]
	public void PressingAFocusableLinkOfTheContent_KeepsThePopupOpenAndTheClickRuns()
	{
		using var host = new PopupTestHost("first line");

		int clicks = 0;

		var link = new Hyperlink(new Run("docs")) { Focusable = true };

		link.Click += (_, _) => clicks++;

		using var presenter = new HoverPresenter(host.Editor.TextArea, (_, _) => new TextBlock(link));

		Assert.IsTrue(host.Editor.TextArea.Focus());

		presenter.Show(new HoverInformation("hover"), null, 0);

		Assert.IsTrue(presenter.IsOpen);

		link.RaiseEvent(
			new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
			{
				RoutedEvent = UIElement.MouseLeftButtonDownEvent,
				Source = link,
			}
		);

		Assert.IsTrue(presenter.IsOpen, "The press moved the keyboard focus into the popup, which closed it before the release.");
		Assert.IsTrue(host.Editor.TextArea.IsKeyboardFocusWithin);

		link.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, link));

		Assert.AreEqual(1, clicks);
	}
}
