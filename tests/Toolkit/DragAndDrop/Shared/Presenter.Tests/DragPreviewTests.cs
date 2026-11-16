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
/// Verifies the lookless drag preview: the default template draws the label of the model
/// and is applied once, the theme gives the Light, Dark and high-contrast values, and a key set by the host wins
/// without touching the template.
/// </summary>
[STATestClass]
public sealed class DragPreviewTests
{
	[TestMethod]
	public void Realize_DrawsTheLabelOfTheModel_AndANewModelAppliesNoTemplate()
	{
		DragPreview preview = new() { Content = new DragPreviewModel(["a.cs", "b.cs"], "2 items") };

		using IDisposable scope = TestHost.Realize(preview);

		preview.Measure(new Size(400.0, 400.0));

		Assert.AreEqual(1, preview.TemplateApplyCount);
		Assert.AreEqual("2 items", FindText(preview).Text);

		for (int frame = 0; frame < 20; frame++)
		{
			preview.Content = new DragPreviewModel(["a.cs"], $"item {frame}");
			preview.Measure(new Size(400.0, 400.0));
		}

		Assert.AreEqual(1, preview.TemplateApplyCount, "The preview is created once for a drag, and a changed content applies no template.");
		Assert.AreEqual("item 19", FindText(preview).Text);
	}

	[TestMethod]
	public void TheLightTheme_GivesTheLightValuesOfTheKeys()
	{
		DragPreview preview = new() { Content = new DragPreviewModel([], "x") };

		using IDisposable scope = TestHost.Realize(preview);

		Assert.AreEqual(Color.FromArgb(a: 0xF0, r: 0x2D, g: 0x2D, b: 0x30), DragAndDropLookTestHelpers.ColorOf(preview.Background));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), DragAndDropLookTestHelpers.ColorOf(preview.Foreground));
		Assert.AreEqual(Colors.Transparent, DragAndDropLookTestHelpers.ColorOf(preview.BorderBrush));
		Assert.AreEqual(new Thickness(0.0), preview.BorderThickness);
		Assert.AreEqual(new Thickness(left: 8.0, top: 3.0, right: 8.0, bottom: 3.0), preview.Padding);
		Assert.AreEqual(new CornerRadius(3.0), preview.CornerRadius);
		Assert.AreEqual(1.0, preview.Opacity);
	}

	[TestMethod]
	public void TheDarkTheme_GivesTheDarkValuesOfTheKeys()
	{
		DragPreview preview = new();

		using IDisposable scope = TestHost.Realize(preview);

		Assert.AreEqual(
			Color.FromArgb(a: 0xF0, r: 0x3C, g: 0x3C, b: 0x3C),
			DragAndDropLookTestHelpers.ColorOf(DragAndDropLookTestHelpers.DarkValue(preview, DragAndDropResourceKeys.DragPreviewBackground))
		);

		Assert.AreEqual(
			Colors.Transparent,
			DragAndDropLookTestHelpers.ColorOf(DragAndDropLookTestHelpers.DarkValue(preview, DragAndDropResourceKeys.DragPreviewBorderBrush))
		);
	}

	[TestMethod]
	public void TheHighContrastTheme_FramesThePreviewInTheTextColor()
	{
		DragPreview preview = new();

		using IDisposable scope = TestHost.Realize(preview);

		object? background = DragAndDropLookTestHelpers.HighContrastValue(preview, DragAndDropResourceKeys.DragPreviewBackground);
		object? foreground = DragAndDropLookTestHelpers.HighContrastValue(preview, DragAndDropResourceKeys.DragPreviewForeground);
		object? frame = DragAndDropLookTestHelpers.HighContrastValue(preview, DragAndDropResourceKeys.DragPreviewBorderBrush);
		object? thickness = DragAndDropLookTestHelpers.HighContrastValue(preview, DragAndDropResourceKeys.DragPreviewBorderThickness);

#if AVALONIA
		Assert.AreEqual(Colors.Black, DragAndDropLookTestHelpers.ColorOf(background));
		Assert.AreEqual(Colors.White, DragAndDropLookTestHelpers.ColorOf(foreground));
		Assert.AreEqual(Colors.White, DragAndDropLookTestHelpers.ColorOf(frame));
#else
		Assert.AreEqual(SystemColors.WindowColor, DragAndDropLookTestHelpers.ColorOf(background));
		Assert.AreEqual(SystemColors.WindowTextColor, DragAndDropLookTestHelpers.ColorOf(foreground));
		Assert.AreEqual(SystemColors.WindowTextColor, DragAndDropLookTestHelpers.ColorOf(frame));
#endif // AVALONIA

		Assert.AreEqual(
			new Thickness(1.0),
			(Thickness)thickness!,
			"Only high contrast frames the preview, so it stays apart from the windows it passes over."
		);
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		DragPreview preview = new() { Content = new DragPreviewModel([], "x") };

		preview.Resources[DragAndDropResourceKeys.DragPreviewBackground] = new SolidColorBrush(Colors.Magenta);
		preview.Resources[DragAndDropResourceKeys.DragPreviewOpacity] = 0.5;

		using IDisposable scope = TestHost.Realize(preview);

		Assert.AreEqual(Colors.Magenta, DragAndDropLookTestHelpers.ColorOf(preview.Background));
		Assert.AreEqual(0.5, preview.Opacity);
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), DragAndDropLookTestHelpers.ColorOf(preview.Foreground), "Only the overridden keys change.");
		Assert.AreEqual(1, preview.TemplateApplyCount);
	}

	[TestMethod]
	public void ThePreview_TakesNoPointerEvent()
	{
		DragPreview preview = new();
		Assert.IsFalse(preview.IsHitTestVisible);
	}

	[TestMethod]
	public void TheModel_CountsItsItems_AndRejectsMissingArguments()
	{
		DragPreviewModel model = new(["a", "b", "c"], "3 items");

		Assert.AreEqual(3, model.Count);
		Assert.AreEqual("3 items", model.Label);

		Assert.ThrowsExactly<ArgumentNullException>(() => new DragPreviewModel(null!, "x"));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DragPreviewModel([], null!));
	}

	private static TextBlock FindText(DragPreview preview) => TestHost.FindVisualDescendants<TextBlock>(preview).Single();
}
