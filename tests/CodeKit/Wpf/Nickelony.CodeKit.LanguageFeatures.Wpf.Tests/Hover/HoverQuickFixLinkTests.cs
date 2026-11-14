using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>Covers the WPF link of the quick-fix row: the color it takes, which follows the frame of the popup unless a host defines one.</summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class HoverQuickFixLinkTests
{
	private static readonly ComponentResourceKey s_linkForegroundKey = new(typeof(FeaturePopupChrome), "FeaturePopupChromeLinkForeground");

	[TestMethod]
	public void AddQuickFixLink_WithoutALinkColor_TakesTheTextColorOfTheFrame()
	{
		using var host = new PopupTestHost("first line");

		UIElement panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });

		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: static () => { });

		object? frameForeground = host.Editor.TextArea.FindResource(LanguageFeaturesResourceKeys.FeaturePopupChromeForeground);

		Assert.IsInstanceOfType<Brush>(frameForeground);
		Assert.AreSame(frameForeground, HoverQuickFixTestHelpers.LinkForegroundOf(panel));
	}

	[TestMethod]
	public void AddQuickFixLink_WithALinkColorThatTheHostDefinesNearTheTextArea_TakesIt()
	{
		using var host = new PopupTestHost("first line");

		var linkBrush = new SolidColorBrush(Colors.OrangeRed);

		host.Panel.Resources[s_linkForegroundKey] = linkBrush;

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
}
