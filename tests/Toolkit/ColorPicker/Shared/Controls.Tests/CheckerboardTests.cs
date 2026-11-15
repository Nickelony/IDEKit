using Nickelony.Toolkit.ColorSpaces;

#if AVALONIA
using Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
using HsvColor = Nickelony.Toolkit.ColorSpaces.HsvColor;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the checkerboard behind a color with alpha: the theme gives its two colors and its cell size in every variant, and each surface that
/// shows a color that can be translucent draws that color over the pattern, while an opaque color stays a solid brush.
/// </summary>
[STATestClass]
public sealed class CheckerboardTests
{
	private static readonly ArgbColor s_translucentRed = new(A: 128, R: 255, G: 0, B: 0);
	private static readonly ArgbColor s_lightFirst = ArgbColor.FromRgb(0xFF, 0xFF, 0xFF);
	private static readonly ArgbColor s_lightSecond = ArgbColor.FromRgb(0xD0, 0xD0, 0xD0);
	private static readonly ArgbColor s_magenta = ArgbColor.FromRgb(255, 0, 255);

	[TestMethod]
	public void TheKeys_ExistInEveryVariant()
	{
		var picker = new ColorPicker();

		using IDisposable scope = TestHost.Realize(picker);

		Assert.AreEqual(s_lightFirst, ColorPickerTestHelpers.ColorOf((Brush?)ColorPickerTestHelpers.Lookup(picker, ColorPickerResourceKeys.ColorPickerCheckerboardBrush)));
		Assert.AreEqual(s_lightSecond, ColorPickerTestHelpers.ColorOf((Brush?)ColorPickerTestHelpers.Lookup(picker, ColorPickerResourceKeys.ColorPickerCheckerboardAlternateBrush)));
		Assert.AreEqual(8.0, ColorPickerTestHelpers.Lookup(picker, ColorPickerResourceKeys.ColorPickerCheckerboardSize));

		ArgbColor darkFirst = ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorPickerCheckerboardBrush);
		ArgbColor darkSecond = ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorPickerCheckerboardAlternateBrush);

		Assert.AreEqual(ArgbColor.FromRgb(0x3C, 0x3C, 0x3C), darkFirst);
		Assert.AreNotEqual(darkFirst, darkSecond, "The two cells of the checkerboard differ.");

		object? contrastFirst = ColorPickerTestHelpers.HighContrastValueOf(picker, ColorPickerResourceKeys.ColorPickerCheckerboardBrush);
		object? contrastSecond = ColorPickerTestHelpers.HighContrastValueOf(picker, ColorPickerResourceKeys.ColorPickerCheckerboardAlternateBrush);

		Assert.IsNotNull(contrastFirst);
		Assert.IsNotNull(contrastSecond);
		Assert.AreNotEqual(ColorPickerTestHelpers.ColorOf((Brush?)contrastFirst), ColorPickerTestHelpers.ColorOf((Brush?)contrastSecond));
	}

	[TestMethod]
	public void ASwatchWithAlpha_IsDrawnOverTheCheckerboard_AndAnOpaqueSwatchIsSolid()
	{
		var grid = new ColorSwatchGrid();

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(grid, 200.0, 100.0);

		grid.Palette = new ColorPalette("Basic", [s_translucentRed, ArgbColor.FromRgb(0, 0, 255)]);

		CollectionAssert.AreEqual(new[] { s_lightFirst, s_lightSecond, s_translucentRed }, ColorPickerTestHelpers.DrawnColorsOf(grid.Swatches[0].Brush).ToArray());
		Assert.AreEqual(16.0, ColorPickerTestHelpers.TileSizeOf(grid.Swatches[0].Brush));
		CollectionAssert.AreEqual(new[] { ArgbColor.FromRgb(0, 0, 255) }, ColorPickerTestHelpers.DrawnColorsOf(grid.Swatches[1].Brush).ToArray());
	}

	[TestMethod]
	public void ThePreviewsOfThePicker_DrawTheOpeningAndTheLiveColorOverTheCheckerboard()
	{
		var picker = new ColorPicker { Color = s_translucentRed };

		using IDisposable scope = TestHost.Realize(picker);

		CollectionAssert.AreEqual(new[] { s_lightFirst, s_lightSecond, s_translucentRed }, ColorPickerTestHelpers.DrawnColorsOf(picker.OpeningPart!.Background).ToArray());
		CollectionAssert.AreEqual(new[] { s_lightFirst, s_lightSecond, s_translucentRed }, ColorPickerTestHelpers.DrawnColorsOf(picker.CurrentPart!.Background).ToArray());
	}

	[TestMethod]
	public void TheSwatchOfTheButton_DrawsATranslucentColorOverTheCheckerboard()
	{
		var button = new ColorPickerButton { Color = s_translucentRed };

		using IDisposable scope = TestHost.Realize(button);

		CollectionAssert.AreEqual(new[] { s_lightFirst, s_lightSecond, s_translucentRed }, ColorPickerTestHelpers.DrawnColorsOf(button.SwatchPart!.Background).ToArray());

		button.Color = ArgbColor.FromRgb(1, 2, 3);

		CollectionAssert.AreEqual(new[] { ArgbColor.FromRgb(1, 2, 3) }, ColorPickerTestHelpers.DrawnColorsOf(button.SwatchPart.Background).ToArray());
	}

	[TestMethod]
	public void TheTrackOfTheAlphaSlider_DrawsItsGradientOverTheCheckerboard_AndOtherTracksDoNot()
	{
		var alpha = new ColorSlider { Channel = ColorChannel.Alpha, Color = new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0, Alpha: 0.5) };
		var hue = new ColorSlider { Channel = ColorChannel.Hue };

		using IDisposable alphaScope = ColorPickerTestHelpers.RealizeAt(alpha, 200.0, 20.0);
		using IDisposable hueScope = ColorPickerTestHelpers.RealizeAt(hue, 200.0, 20.0);

		CollectionAssert.AreEqual(new[] { s_lightFirst, s_lightSecond }, ColorPickerTestHelpers.DrawnColorsOf(alpha.TrackPart!.Background).ToArray());

		Assert.HasCount(2, ColorPickerTestHelpers.StopsOf(alpha.TrackPart.Background));
		Assert.IsEmpty(ColorPickerTestHelpers.DrawnColorsOf(hue.TrackPart!.Background));
	}

	[TestMethod]
	public void TheKeysOfTheHost_ChangeTheColorsAndTheCellSize_AndPaintTheSurfacesAgain()
	{
		var picker = new ColorPicker { Color = s_translucentRed };

		using IDisposable scope = TestHost.Realize(picker);

		picker.Resources[ColorPickerResourceKeys.ColorPickerCheckerboardBrush] = new SolidColorBrush(Colors.Magenta);
		picker.Resources[ColorPickerResourceKeys.ColorPickerCheckerboardSize] = 5.0;

		CollectionAssert.AreEqual(new[] { s_magenta, s_lightSecond, s_translucentRed }, ColorPickerTestHelpers.DrawnColorsOf(picker.OpeningPart!.Background).ToArray());
		Assert.AreEqual(10.0, ColorPickerTestHelpers.TileSizeOf(picker.OpeningPart.Background));
	}
}
