using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Pins, without a shown window, that the quick-fix link of the hover takes no keyboard focus, which is what keeps the
/// popup open while the link is pressed.
/// </summary>
[STATestClass]
public sealed class HoverQuickFixLinkFocusTests
{
	[TestMethod]
	public void AddQuickFixLink_Link_IsNotFocusable()
	{
		TextEditor editor = TestHost.CreateEditor("first line");

		UIElement panel = HoverSeam.CreateQuickFixPanel(new TextBlock { Text = "content" });

		HoverSeam.AddQuickFixLink(panel, textArea: editor.TextArea, label: "Quick Fix...", invoked: static () => { });

		Assert.IsFalse(
			HoverQuickFixTestHelpers.IsRowFocusable(panel),
			"A focusable link takes the keyboard focus when it is pressed, which closes the popup that shows it before the click."
		);
	}
}
