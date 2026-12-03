using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using HsvColor = Nickelony.Toolkit.ColorSpaces.HsvColor;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the lookless square: the default template finds its parts, the theme gives the Light and Dark values,
/// a key of the host wins, the hue tints the surface, a drag and the keys change the saturation and the value
/// while the hue stays, and the thumb follows the color.
/// </summary>
[STATestClass]
public sealed class ColorSquareTests
{
	private const double Width = 200.0;
	private const double Height = 100.0;

	[TestMethod]
	public void Realize_FindsEveryPartOfTheDefaultTemplate()
	{
		var square = new ColorSquare();

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(square, Width, Height);

		Assert.IsNotNull(square.SurfacePart);
		Assert.IsNotNull(square.ThumbPart);
	}

	[TestMethod]
	public void TheLightTheme_GivesTheLightValuesOfTheKeys()
	{
		var square = new ColorSquare();

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(square, Width, Height);

		Assert.AreEqual(ArgbColor.FromRgb(0xA0, 0xA0, 0xA0), ColorPickerTestHelpers.ColorOf(square.BorderBrush));

		Assert.AreEqual(
			ArgbColor.FromRgb(0xA0, 0xA0, 0xA0),
			ColorPickerTestHelpers.ColorOf((Brush?)ColorPickerTestHelpers.Lookup(square, ColorPickerResourceKeys.ColorSquareBorderBrush))
		);
	}

	[TestMethod]
	public void TheDarkTheme_GivesTheDarkValuesOfTheKeys()
	{
		Assert.AreEqual(ArgbColor.FromRgb(0x55, 0x55, 0x55), ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorSquareBorderBrush));

		Assert.AreEqual(
			ArgbColor.FromRgb(0x37, 0x94, 0xFF),
			ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorSquareBorderBrushFocused)
		);
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		var square = new ColorSquare();

		square.Resources[ColorPickerResourceKeys.ColorSquareBorderBrush] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(square, Width, Height);

		Assert.AreEqual(ArgbColor.FromRgb(255, 0, 255), ColorPickerTestHelpers.ColorOf(square.BorderBrush));
	}

	[TestMethod]
	public void TheHue_TintsTheSurfaceAtFullSaturationAndValue()
	{
		var square = new ColorSquare { Color = new HsvColor(Hue: 120.0, Saturation: 0.2, Value: 0.3) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(square, Width, Height);

		Assert.AreEqual(ArgbColor.FromRgb(0, 255, 0), ColorPickerTestHelpers.ColorOf(square.SurfacePart!.Background));

		square.Color = square.Color with { Hue = 240.0 };

		Assert.AreEqual(ArgbColor.FromRgb(0, 0, 255), ColorPickerTestHelpers.ColorOf(square.SurfacePart.Background));
	}

	[TestMethod]
	public void APress_SetsTheSaturationFromTheXAndTheValueFromTheYAndKeepsTheHue()
	{
		var square = new ColorSquare { Color = new HsvColor(Hue: 200.0, Saturation: 1.0, Value: 1.0) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(square, Width, Height);

		// The frame of the square takes one unit on each side, so the surface is two units smaller than the control.
		square.BeginDrag((Width - 2.0) * 0.25, (Height - 2.0) * 0.4);

		Assert.AreEqual(200.0, square.Color.Hue);
		Assert.AreEqual(0.25, square.Color.Saturation, 1e-9);
		Assert.AreEqual(0.6, square.Color.Value, 1e-9);
	}

	[TestMethod]
	public void ADragOutsideTheSurface_ClampsToTheEdges()
	{
		var square = new ColorSquare();

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(square, Width, Height);

		square.BeginDrag(Width * 0.5, Height * 0.5);
		square.DragTo(-50.0, Height + 50.0);

		Assert.AreEqual(0.0, square.Color.Saturation);
		Assert.AreEqual(0.0, square.Color.Value);

		square.DragTo(Width + 50.0, -50.0);

		Assert.AreEqual(1.0, square.Color.Saturation);
		Assert.AreEqual(1.0, square.Color.Value);
	}

	[TestMethod]
	public void ADrag_IsTheStateThatTheTemplateReads_FromThePressToTheEnd()
	{
		var square = new ColorSquare();

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(square, Width, Height);

		Assert.IsFalse(square.IsDragging);

		square.BeginDrag(10.0, 10.0);

		Assert.IsTrue(square.IsDragging);

		square.EndDrag();

		Assert.IsFalse(square.IsDragging);
	}

	[TestMethod]
	public void TheThumb_SitsOnTheSaturationAndTheValueOfTheColor()
	{
		var square = new ColorSquare { Color = new HsvColor(Hue: 0.0, Saturation: 0.5, Value: 0.75) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(square, Width, Height);

		(double thumbWidth, double thumbHeight) = (square.ThumbPart!.Width, square.ThumbPart.Height);
		(double left, double top) = ColorPickerTestHelpers.OffsetOf(square.ThumbPart);

		Assert.AreEqual((0.5 * (Width - 2.0)) - (thumbWidth / 2.0), left, 1e-6);
		Assert.AreEqual((0.25 * (Height - 2.0)) - (thumbHeight / 2.0), top, 1e-6);
	}

	[TestMethod]
	public void TheThumb_FollowsAColorThatTheHostSets()
	{
		var square = new ColorSquare();

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(square, Width, Height);

		(double leftBefore, _) = ColorPickerTestHelpers.OffsetOf(square.ThumbPart!);

		square.Color = square.Color with { Saturation = 0.1 };

		(double leftAfter, _) = ColorPickerTestHelpers.OffsetOf(square.ThumbPart!);

		Assert.IsLessThan(leftBefore, leftAfter);
	}

	[TestMethod]
	public void TheArrowKeys_MoveTheSaturationAndTheValueByOnePercent_AndByTenWithShift()
	{
		var square = new ColorSquare { Color = new HsvColor(Hue: 10.0, Saturation: 0.5, Value: 0.5) };

		Assert.IsTrue(square.HandleKey(Key.Right, isCoarse: false));
		Assert.AreEqual(0.51, square.Color.Saturation, 1e-9);

		Assert.IsTrue(square.HandleKey(Key.Left, isCoarse: true));
		Assert.AreEqual(0.41, square.Color.Saturation, 1e-9);

		Assert.IsTrue(square.HandleKey(Key.Up, isCoarse: false));
		Assert.AreEqual(0.51, square.Color.Value, 1e-9);

		Assert.IsTrue(square.HandleKey(Key.Down, isCoarse: true));
		Assert.AreEqual(0.41, square.Color.Value, 1e-9);

		Assert.AreEqual(10.0, square.Color.Hue);
	}

	[TestMethod]
	public void TheHomeEndAndPageKeys_SetTheSaturationAndMoveTheValueByAPage()
	{
		var square = new ColorSquare { Color = new HsvColor(Hue: 10.0, Saturation: 0.5, Value: 0.5) };

		Assert.IsTrue(square.HandleKey(Key.Home, isCoarse: false));
		Assert.AreEqual(0.0, square.Color.Saturation);

		Assert.IsTrue(square.HandleKey(Key.End, isCoarse: false));
		Assert.AreEqual(1.0, square.Color.Saturation);

		Assert.IsTrue(square.HandleKey(Key.PageUp, isCoarse: false));
		Assert.AreEqual(0.6, square.Color.Value, 1e-9);

		Assert.IsTrue(square.HandleKey(Key.PageDown, isCoarse: false));
		Assert.AreEqual(0.5, square.Color.Value, 1e-9);
	}

	[TestMethod]
	public void AKeyThatMovesNothing_IsLeftToTheCaller()
	{
		var square = new ColorSquare();
		Assert.IsFalse(square.HandleKey(Key.A, isCoarse: false));
	}

	[TestMethod]
	public void TheKeys_StopAtTheEdgesOfTheSquare()
	{
		var square = new ColorSquare { Color = new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0) };

		Assert.IsTrue(square.HandleKey(Key.Right, isCoarse: true));
		Assert.IsTrue(square.HandleKey(Key.Up, isCoarse: true));

		Assert.AreEqual(1.0, square.Color.Saturation);
		Assert.AreEqual(1.0, square.Color.Value);
	}

	[TestMethod]
	public void AChangeOfTheColor_RaisesTheEventOnce_AndAnEqualColorRaisesNone()
	{
		var square = new ColorSquare();
		int changes = 0;
		square.ColorChanged += (_, _) => changes++;

		square.Color = square.Color with { Saturation = 0.2 };
		square.Color = square.Color with { Saturation = 0.2 };

		Assert.AreEqual(1, changes);
	}

	[TestMethod]
	public void AControlWithoutATemplate_StillTakesTheKeysAndLeavesAPressAlone()
	{
		var square = new ColorSquare();

		square.BeginDrag(10.0, 10.0);

		Assert.AreEqual(1.0, square.Color.Saturation);

		Assert.IsTrue(square.HandleKey(Key.Left, isCoarse: false));
		Assert.AreEqual(0.99, square.Color.Saturation, 1e-9);
	}
}
