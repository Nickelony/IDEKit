#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.DragAndDrop.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the lookless highlight of a drop: the default template is applied once, the theme gives the Light,
/// Dark and high-contrast values, and a key set by the host wins without touching the template.
/// </summary>
[STATestClass]
public sealed class DropHighlightTests
{
	[TestMethod]
	public void Realize_AppliesTheDefaultTemplateOnce_AndMovingTheHighlightAppliesNone()
	{
		DropHighlight highlight = new();

		using IDisposable scope = TestHost.Realize(highlight);

		Assert.AreEqual(1, highlight.TemplateApplyCount);

		for (int frame = 0; frame < 20; frame++)
		{
			highlight.Width = 100.0 + frame;
			highlight.Height = 22.0 * (frame + 1);

			Canvas.SetTop(highlight, frame * 22.0);
			highlight.Measure(new Size(400.0, 800.0));
		}

		Assert.AreEqual(
			1,
			highlight.TemplateApplyCount,
			"The host sizes and places the highlight again for every pointer move, and the template stays."
		);
	}

	[TestMethod]
	public void TheLightTheme_GivesTheLightValuesOfTheKeys()
	{
		DropHighlight highlight = new();

		using IDisposable scope = TestHost.Realize(highlight);

		Assert.AreEqual(Color.FromArgb(a: 0x33, r: 0x00, g: 0x78, b: 0xD4), DragAndDropLookTestHelpers.ColorOf(highlight.Background));
		Assert.AreEqual(Color.FromRgb(0x00, 0x78, 0xD4), DragAndDropLookTestHelpers.ColorOf(highlight.BorderBrush));
		Assert.AreEqual(new Thickness(1.0), highlight.BorderThickness);
		Assert.AreEqual(new CornerRadius(0.0), highlight.CornerRadius);
	}

	[TestMethod]
	public void TheDarkTheme_GivesTheDarkValuesOfTheKeys()
	{
		DropHighlight highlight = new();

		using IDisposable scope = TestHost.Realize(highlight);

		Assert.AreEqual(
			Color.FromArgb(a: 0x40, r: 0x00, g: 0x7F, b: 0xD4),
			DragAndDropLookTestHelpers.ColorOf(DragAndDropLookTestHelpers.DarkValue(highlight, DragAndDropResourceKeys.DropHighlightBackground))
		);

		Assert.AreEqual(
			Color.FromRgb(0x00, 0x7F, 0xD4),
			DragAndDropLookTestHelpers.ColorOf(DragAndDropLookTestHelpers.DarkValue(highlight, DragAndDropResourceKeys.DropHighlightBorderBrush))
		);
	}

	[TestMethod]
	public void TheHighContrastTheme_GivesATranslucentFillAndAnOutlineOfTheHotTrackColor()
	{
		DropHighlight highlight = new();

		using IDisposable scope = TestHost.Realize(highlight);

		object? fill = DragAndDropLookTestHelpers.HighContrastValue(highlight, DragAndDropResourceKeys.DropHighlightBackground);
		object? outline = DragAndDropLookTestHelpers.HighContrastValue(highlight, DragAndDropResourceKeys.DropHighlightBorderBrush);

#if AVALONIA
		Assert.AreEqual(Color.FromArgb(a: 0x66, r: 0xFF, g: 0xFF, b: 0x00), DragAndDropLookTestHelpers.ColorOf(fill));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0x00), DragAndDropLookTestHelpers.ColorOf(outline));
#else
		Assert.AreEqual(SystemColors.HotTrackColor, DragAndDropLookTestHelpers.ColorOf(fill));
		Assert.AreEqual(0.4, ((SolidColorBrush)fill!).Opacity, "The fill is translucent, so the rows under it stay readable.");
		Assert.AreEqual(SystemColors.HotTrackColor, DragAndDropLookTestHelpers.ColorOf(outline));
#endif // AVALONIA
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		DropHighlight highlight = new();

		highlight.Resources[DragAndDropResourceKeys.DropHighlightBorderBrush] = new SolidColorBrush(Colors.Magenta);
		highlight.Resources[DragAndDropResourceKeys.DropHighlightCornerRadius] = new CornerRadius(4.0);

		using IDisposable scope = TestHost.Realize(highlight);

		Assert.AreEqual(Colors.Magenta, DragAndDropLookTestHelpers.ColorOf(highlight.BorderBrush));
		Assert.AreEqual(new CornerRadius(4.0), highlight.CornerRadius);

		Assert.AreEqual(
			Color.FromArgb(a: 0x33, r: 0x00, g: 0x78, b: 0xD4),
			DragAndDropLookTestHelpers.ColorOf(highlight.Background),
			"Only the overridden keys change."
		);

		Assert.AreEqual(1, highlight.TemplateApplyCount);
	}

	[TestMethod]
	public void TheHighlight_TakesNoPointerEvent()
	{
		DropHighlight highlight = new();
		Assert.IsFalse(highlight.IsHitTestVisible);
	}
}
