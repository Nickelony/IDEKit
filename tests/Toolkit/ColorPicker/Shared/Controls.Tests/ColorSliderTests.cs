using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Input;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows.Input;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the lookless channel slider: the default template finds its parts, the theme gives the Light
/// and Dark values, the track paints the gradient of the channel, a drag and the keys set the channel, and the thumb
/// follows it.
/// </summary>
[STATestClass]
public sealed class ColorSliderTests
{
	private const double Width = 200.0;
	private const double Height = 20.0;

	[TestMethod]
	public void Realize_FindsEveryPartOfTheDefaultTemplate()
	{
		var slider = new ColorSlider();

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(slider, Width, Height);

		Assert.IsNotNull(slider.TrackPart);
		Assert.IsNotNull(slider.ThumbPart);
	}

	[TestMethod]
	public void TheLightAndDarkThemes_GiveTheValuesOfTheKeys()
	{
		var slider = new ColorSlider();

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(slider, Width, Height);

		Assert.AreEqual(ArgbColor.FromRgb(0xA0, 0xA0, 0xA0), ColorPickerTestHelpers.ColorOf(slider.BorderBrush));
		Assert.AreEqual(ArgbColor.FromRgb(0x55, 0x55, 0x55), ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorSliderBorderBrush));
		Assert.AreEqual(ArgbColor.FromRgb(0xD4, 0xD4, 0xD4), ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorSliderThumbBackground));
	}

	[TestMethod]
	public void TheHueChannel_PaintsTheRainbowOfTheFullCircle()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Hue, Color = new HsvColor(Hue: 10.0, Saturation: 0.2, Value: 0.3) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(slider, Width, Height);

		IReadOnlyList<(double Offset, ArgbColor Color)> stops = ColorPickerTestHelpers.StopsOf(slider.TrackPart!.Background);

		Assert.HasCount(7, stops);
		Assert.AreEqual(ArgbColor.FromRgb(255, 0, 0), stops[0].Color);
		Assert.AreEqual(ArgbColor.FromRgb(0, 255, 0), stops[2].Color);
		Assert.AreEqual(ArgbColor.FromRgb(0, 0, 255), stops[4].Color);
		Assert.AreEqual(ArgbColor.FromRgb(255, 0, 0), stops[6].Color);
		Assert.AreEqual(1.0, stops[6].Offset);
	}

	[TestMethod]
	public void TheSaturationChannel_PaintsFromGrayToTheColorAndKeepsTheOtherChannels()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Saturation, Color = new HsvColor(Hue: 0.0, Saturation: 0.5, Value: 1.0) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(slider, Width, Height);

		IReadOnlyList<(double Offset, ArgbColor Color)> stops = ColorPickerTestHelpers.StopsOf(slider.TrackPart!.Background);

		Assert.HasCount(2, stops);
		Assert.AreEqual(ArgbColor.FromRgb(255, 255, 255), stops[0].Color);
		Assert.AreEqual(ArgbColor.FromRgb(255, 0, 0), stops[1].Color);
	}

	[TestMethod]
	public void AnRgbChannel_PaintsFromNoneOfItToAllOfIt()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Green, Color = RgbColor.FromArgb(ArgbColor.FromRgb(10, 20, 30)).ToHsv() };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(slider, Width, Height);

		IReadOnlyList<(double Offset, ArgbColor Color)> stops = ColorPickerTestHelpers.StopsOf(slider.TrackPart!.Background);

		Assert.AreEqual(ArgbColor.FromRgb(10, 0, 30), stops[0].Color);
		Assert.AreEqual(ArgbColor.FromRgb(10, 255, 30), stops[1].Color);
	}

	[TestMethod]
	public void TheAlphaChannel_PaintsFromTransparentToOpaqueOfTheColor()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Alpha, Color = new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0, Alpha: 0.5) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(slider, Width, Height);

		IReadOnlyList<(double Offset, ArgbColor Color)> stops = ColorPickerTestHelpers.StopsOf(slider.TrackPart!.Background);

		Assert.AreEqual(new ArgbColor(A: 0, R: 255, G: 0, B: 0), stops[0].Color);
		Assert.AreEqual(new ArgbColor(A: 255, R: 255, G: 0, B: 0), stops[1].Color);
	}

	[TestMethod]
	public void AChangeOfTheChannelOrTheColor_PaintsTheTrackAgain()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Hue };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(slider, Width, Height);

		Assert.HasCount(7, ColorPickerTestHelpers.StopsOf(slider.TrackPart!.Background));

		slider.Channel = ColorChannel.Value;

		Assert.HasCount(2, ColorPickerTestHelpers.StopsOf(slider.TrackPart.Background));
		Assert.AreEqual(ArgbColor.FromRgb(0, 0, 0), ColorPickerTestHelpers.StopsOf(slider.TrackPart.Background)[0].Color);

		slider.Color = new HsvColor(Hue: 120.0, Saturation: 1.0, Value: 1.0);

		Assert.AreEqual(ArgbColor.FromRgb(0, 255, 0), ColorPickerTestHelpers.StopsOf(slider.TrackPart.Background)[1].Color);
	}

	[TestMethod]
	public void APress_SetsTheChannelFromTheXAndLeavesTheOtherChannels()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Saturation, Color = new HsvColor(Hue: 90.0, Saturation: 1.0, Value: 0.4) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(slider, Width, Height);

		// The frame of the slider takes one unit on each side, so the track is two units narrower than the control.
		slider.BeginDrag((Width - 2.0) * 0.25, 5.0);

		Assert.AreEqual(0.25, slider.Color.Saturation, 1e-9);
		Assert.AreEqual(90.0, slider.Color.Hue);
		Assert.AreEqual(0.4, slider.Color.Value);
		Assert.IsTrue(slider.IsDragging);

		slider.DragTo(1000.0, 5.0);

		Assert.AreEqual(1.0, slider.Color.Saturation);

		slider.EndDrag();

		Assert.IsFalse(slider.IsDragging);
	}

	[TestMethod]
	public void TheHueAtTheEndOfTheTrack_KeepsTheThumbAtTheEnd()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Hue };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(slider, Width, Height);

		slider.BeginDrag(Width, 5.0);

		Assert.AreEqual(360.0, slider.Color.Hue);

		(double left, _) = ColorPickerTestHelpers.OffsetOf(slider.ThumbPart!);

		Assert.AreEqual(Width - 2.0 - (slider.ThumbPart!.Width / 2.0), left, 1e-6);
	}

	[TestMethod]
	public void TheKeys_MoveTheChannelByOnePercentATenthAPageOrToAnEnd()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Value, Color = new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 0.5) };

		Assert.IsTrue(slider.HandleKey(Key.Right, isCoarse: false));
		Assert.AreEqual(0.51, slider.Color.Value, 1e-9);

		Assert.IsTrue(slider.HandleKey(Key.Down, isCoarse: false));
		Assert.AreEqual(0.5, slider.Color.Value, 1e-9);

		Assert.IsTrue(slider.HandleKey(Key.Left, isCoarse: true));
		Assert.AreEqual(0.4, slider.Color.Value, 1e-9);

		Assert.IsTrue(slider.HandleKey(Key.PageUp, isCoarse: false));
		Assert.AreEqual(0.5, slider.Color.Value, 1e-9);

		Assert.IsTrue(slider.HandleKey(Key.End, isCoarse: false));
		Assert.AreEqual(1.0, slider.Color.Value);

		Assert.IsTrue(slider.HandleKey(Key.Home, isCoarse: false));
		Assert.AreEqual(0.0, slider.Color.Value);

		Assert.IsFalse(slider.HandleKey(Key.Tab, isCoarse: false));
	}

	[TestMethod]
	public void TheChannelOfTheHostOrTheTheme_MustBeAMemberOfTheEnum() =>
		Assert.ThrowsExactly<ArgumentException>(() => new ColorSlider { Channel = (ColorChannel)99 });

	[TestMethod]
	public void AChangeOfTheColor_RaisesTheEventOnce()
	{
		var slider = new ColorSlider();
		int changes = 0;
		slider.ColorChanged += (_, _) => changes++;

		slider.Color = slider.Color with { Hue = 100.0 };

		Assert.AreEqual(1, changes);
	}
}
