using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPopupTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Covers the look of the completion tooltip: the Light values of its keys and a host override of a key.
/// </summary>
[STATestClass]
public sealed class CompletionTooltipThemeTests
{
	[TestMethod]
	public void Tooltip_WhileOpen_HasTheLightValuesOfItsKeys()
	{
		using ShownPopup shown = Show();

		ToolTip tooltip = OpenTooltip(shown);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(tooltip.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(tooltip.Foreground));
		Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), ColorOf(tooltip.BorderBrush));
		Assert.AreEqual(new Thickness(1.0), tooltip.BorderThickness);
		Assert.AreEqual(new Thickness(left: 6.0, top: 4.0, right: 6.0, bottom: 4.0), tooltip.Padding);
	}

	[TestMethod]
	public void Tooltip_WithAKeyOverriddenOnTheHostWindow_TakesTheOverride()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("sample");

		using (hostWindow)
		{
			hostWindow.Resources[LanguageFeaturesResourceKeys.CompletionPresenterTooltipBackground] = new SolidColorBrush(
				Color.FromRgb(0x12, 0x34, 0x56)
			);

			var popup = new CompletionPopup(editor.TextArea);

			popup.Show();

			ToolTip tooltip = OpenTooltip(new ShownPopup(editor, hostWindow, popup));

			Assert.AreEqual(Color.FromRgb(0x12, 0x34, 0x56), ColorOf(tooltip.Background));
		}
	}

	// The style of the tooltip applies once the popup holds it in the visual tree.
	private static ToolTip OpenTooltip(ShownPopup shown)
	{
		ToolTip tooltip = shown.Popup.Tooltip;

		tooltip.Content = new TextBlock { Text = "documentation" };
		shown.Popup.IsTooltipOpen = true;

		DispatcherTestHelpers.PumpUntil(() => tooltip.IsEffectivelyVisible && tooltip.Bounds.Width > 0.0);

		return tooltip;
	}

	private static Color ColorOf(object? brush) => ((ISolidColorBrush)brush!).Color;
}
