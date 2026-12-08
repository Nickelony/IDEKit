using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
using Nickelony.Testing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Covers the Avalonia link of the quick-fix row: its role for assistive technology and the color it takes from the key
/// of the link color.
/// </summary>
[STATestClass]
public sealed class HoverQuickFixLinkTests
{
	[TestMethod]
	public void AddQuickFixLink_Link_IsAHyperlinkForAssistiveTechnologyThatInvokesTheCallback()
	{
		using var host = new PopupTestHost("first line");

		Control panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });
		int invoked = 0;

		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: () => invoked++);

		Assert.AreEqual(AutomationControlType.Hyperlink, HoverQuickFixTestHelpers.LinkRoleOf(panel));

		HoverQuickFixTestHelpers.ActivateRow(panel);

		Assert.AreEqual(1, invoked);
		Assert.AreEqual("content\nQuick Fix...", HoverQuickFixTestHelpers.TextOf(panel));
	}

	[TestMethod]
	public void AddQuickFixLink_WithTheTheme_ColorsTheLinkWithTheKeyOfTheVariant()
	{
		using var host = new PopupTestHost("first line");

		Control panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });

		host.Panel.Children.Add(panel);
		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: static () => { });
		DispatcherTestHelpers.PumpUntilIdle();

		TextBlock link = HoverQuickFixTestHelpers.LinkOf(panel);

		Assert.AreEqual(Color.FromRgb(r: 0x00, g: 0x66, b: 0xCC), ((ISolidColorBrush)link.Foreground!).Color, "The Light theme colors the link.");

		host.Window.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);

		Assert.AreEqual(
			Color.FromRgb(r: 0x4D, g: 0xA3, b: 0xFF),
			((ISolidColorBrush)link.Foreground!).Color,
			"The link follows a switch of the variant."
		);
	}

	[TestMethod]
	public void AddQuickFixLink_WithALinkColorThatTheHostDefines_TakesIt()
	{
		using var host = new PopupTestHost("first line");

		var linkBrush = new SolidColorBrush(Colors.OrangeRed);

		host.Panel.Resources[LanguageFeaturesResourceKeys.FeaturePopupChromeLinkForeground] = linkBrush;

		Control panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });

		host.Panel.Children.Add(panel);
		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: static () => { });
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreSame(linkBrush, HoverQuickFixTestHelpers.LinkOf(panel).Foreground);
	}

	[TestMethod]
	public void AddQuickFixLink_Link_IsNotFocusable()
	{
		using var host = new PopupTestHost("first line");

		Control panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });

		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: static () => { });

		Assert.IsFalse(
			HoverQuickFixTestHelpers.IsRowFocusable(panel),
			"A focusable link takes the keyboard focus when it is pressed, which closes the popup that shows it before the click."
		);
	}
}
