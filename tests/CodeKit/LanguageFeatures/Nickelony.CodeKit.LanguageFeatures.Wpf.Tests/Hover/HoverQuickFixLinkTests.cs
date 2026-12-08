using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Covers the WPF link of the quick-fix row: the color it takes, which is the key of the link color that a theme
/// or a host defines, and that pressing it leaves the keyboard focus in the text area.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class HoverQuickFixLinkTests
{
	[TestMethod]
	public void AddQuickFixLink_WithTheTheme_TakesTheLinkColorOfTheKey()
	{
		using var host = new PopupTestHost("first line");

		UIElement panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });

		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: static () => { });

		object? themed = host.Editor.TextArea.FindResource(LanguageFeaturesResourceKeys.FeaturePopupChromeLinkForeground);

		Assert.IsInstanceOfType<SolidColorBrush>(themed);
		Assert.AreSame(themed, HoverQuickFixTestHelpers.LinkForegroundOf(panel));
		Assert.AreEqual(Color.FromRgb(r: 0x00, g: 0x66, b: 0xCC), ((SolidColorBrush)themed).Color, "The Light theme colors the link.");
	}

	[TestMethod]
	public void AddQuickFixLink_WithALinkColorThatTheHostDefinesNearTheTextArea_TakesIt()
	{
		using var host = new PopupTestHost("first line");

		var linkBrush = new SolidColorBrush(Colors.OrangeRed);

		host.Panel.Resources[LanguageFeaturesResourceKeys.FeaturePopupChromeLinkForeground] = linkBrush;

		UIElement panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });

		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: static () => { });

		Assert.AreSame(linkBrush, HoverQuickFixTestHelpers.LinkForegroundOf(panel));
	}

	[TestMethod]
	public void AddQuickFixLink_Link_IsAnUnderlinedHyperlinkThatRunsTheCallbackOnClick()
	{
		using var host = new PopupTestHost("first line");

		UIElement panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });
		int invoked = 0;

		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: () => invoked++);

		HoverQuickFixTestHelpers.ActivateRow(panel);

		Assert.AreEqual(1, invoked);
		Assert.AreEqual("content\nQuick Fix...", HoverQuickFixTestHelpers.TextOf(panel));
	}

	[TestMethod]
	public void AddQuickFixLink_PressingTheLink_LeavesTheKeyboardFocusInTheTextArea()
	{
		using var host = new PopupTestHost("first line");

		UIElement panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });

		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: static () => { });

		host.Panel.Children.Add(panel);
		host.Window.UpdateLayout();

		Assert.IsTrue(host.Editor.TextArea.Focus());
		Assert.IsTrue(host.Editor.TextArea.IsKeyboardFocusWithin);

		HoverQuickFixTestHelpers.PressRow(panel);

		Assert.IsTrue(
			host.Editor.TextArea.IsKeyboardFocusWithin,
			"The press moved the keyboard focus to the link, which closes a popup that shows it."
		);
	}
}
