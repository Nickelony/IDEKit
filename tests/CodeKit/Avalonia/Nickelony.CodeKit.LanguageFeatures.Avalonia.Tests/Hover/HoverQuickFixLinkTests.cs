using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
using Nickelony.Testing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>Covers the Avalonia link of the quick-fix row: its role for assistive technology and the color it takes.</summary>
[STATestClass]
public sealed class HoverQuickFixLinkTests
{
	private const string LinkForegroundKey = "FeaturePopupChromeLinkForeground";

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
	public void AddQuickFixLink_WithoutALinkColor_LeavesTheTextColorOfTheFrameToInherit()
	{
		using var host = new PopupTestHost("first line");

		Control panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });

		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: static () => { });

		Assert.IsFalse(HoverQuickFixTestHelpers.LinkOf(panel).IsSet(TextBlock.ForegroundProperty));
	}

	[TestMethod]
	public void AddQuickFixLink_WithALinkColorThatTheHostDefines_TakesIt()
	{
		using var host = new PopupTestHost("first line");

		var linkBrush = new SolidColorBrush(Colors.OrangeRed);

		host.Panel.Resources[LinkForegroundKey] = linkBrush;

		Control panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });

		host.Panel.Children.Add(panel);
		HoverSeam.AddQuickFixLink(panel, textArea: host.Editor.TextArea, label: "Quick Fix...", invoked: static () => { });
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreSame(linkBrush, HoverQuickFixTestHelpers.LinkOf(panel).Foreground);
	}
}
