using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPopupTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers that the pointer reaches the tooltip of the completion popup: the platform makes the window of a tooltip transparent to the pointer, so the wheel of a
/// documentation that is taller than the tooltip went through it to the window below and the documentation could not be scrolled.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class CompletionTooltipPointerTests
{
	private const int ExtendedStyleIndex = -20;
	private const int TransparentStyle = 0x20;

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(IntPtr window, int index);

	private static int GetExtendedStyle(UIElement element) =>
		PresentationSource.FromVisual(element) is HwndSource { Handle: var handle }
			? GetWindowLong(handle, ExtendedStyleIndex)
			: throw new InvalidOperationException("The element is not shown in a window.");

	private static void OpenTooltip(ShownPopup shown)
	{
		shown.Popup.Tooltip.Content = new TextBlock { Text = "documentation" };
		shown.Popup.IsTooltipOpen = true;

		WpfTestHost.PumpDispatcher(shown.Editor.Dispatcher, DispatcherPriority.Background);
	}

	[TestMethod]
	public void OpenTooltip_LetsThePointerReachItsWindow()
	{
		using ShownPopup shown = Show();

		OpenTooltip(shown);

		Assert.AreEqual(0, GetExtendedStyle(shown.Popup.Tooltip) & TransparentStyle, "A transparent window passes the wheel to the window below.");
	}

	[TestMethod]
	public void TheTooltipOpenedAgain_LetsThePointerReachItsNewWindow()
	{
		using ShownPopup shown = Show();

		OpenTooltip(shown);

		shown.Popup.IsTooltipOpen = false;
		WpfTestHost.PumpDispatcher(shown.Editor.Dispatcher, DispatcherPriority.Background);

		OpenTooltip(shown);

		Assert.AreEqual(0, GetExtendedStyle(shown.Popup.Tooltip) & TransparentStyle);
	}
}
