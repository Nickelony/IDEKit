namespace Nickelony.Toolkit.ColorSpaces.Tests;

[TestClass]
public sealed class ColorConversionTests
{
	private const double Tolerance = 1e-9;

	[TestMethod]
	[DataRow(255, 0, 0, 0.0, 1.0, 1.0)]
	[DataRow(255, 255, 0, 60.0, 1.0, 1.0)]
	[DataRow(0, 255, 0, 120.0, 1.0, 1.0)]
	[DataRow(0, 255, 255, 180.0, 1.0, 1.0)]
	[DataRow(0, 0, 255, 240.0, 1.0, 1.0)]
	[DataRow(255, 0, 255, 300.0, 1.0, 1.0)]
	[DataRow(128, 128, 128, 0.0, 0.0, 128 / 255.0)]
	[DataRow(255, 128, 0, 30.1176470588, 1.0, 1.0)]
	public void ToHsv_ReadsTheKnownColors(int red, int green, int blue, double hue, double saturation, double value)
	{
		HsvColor hsv = RgbColor.FromArgb(ArgbColor.FromRgb((byte)red, (byte)green, (byte)blue)).ToHsv();

		Assert.AreEqual(hue, hsv.Hue, 1e-6);
		Assert.AreEqual(saturation, hsv.Saturation, Tolerance);
		Assert.AreEqual(value, hsv.Value, Tolerance);
		Assert.AreEqual(1.0, hsv.Alpha, Tolerance);
	}

	[TestMethod]
	[DataRow(255, 0, 0, 0.0, 1.0, 0.5)]
	[DataRow(0, 255, 0, 120.0, 1.0, 0.5)]
	[DataRow(255, 255, 255, 0.0, 0.0, 1.0)]
	[DataRow(0, 0, 0, 0.0, 0.0, 0.0)]
	[DataRow(64, 128, 191, 209.7637795, 0.4980392157, 0.5)]
	public void ToHsl_ReadsTheKnownColors(int red, int green, int blue, double hue, double saturation, double lightness)
	{
		HslColor hsl = RgbColor.FromArgb(ArgbColor.FromRgb((byte)red, (byte)green, (byte)blue)).ToHsl();

		Assert.AreEqual(hue, hsl.Hue, 1e-3);
		Assert.AreEqual(saturation, hsl.Saturation, 1e-3);
		Assert.AreEqual(lightness, hsl.Lightness, 1e-3);
	}

	[TestMethod]
	public void EveryEightBitColor_SurvivesARoundTripThroughEachSpace()
	{
		for (int red = 0; red < 256; red += 5)
		{
			for (int green = 0; green < 256; green += 5)
			{
				for (int blue = 0; blue < 256; blue += 5)
				{
					var argb = new ArgbColor(A: 200, R: (byte)red, G: (byte)green, B: (byte)blue);
					var rgb = RgbColor.FromArgb(argb);

					Assert.AreEqual(argb, rgb.ToArgb());
					Assert.AreEqual(argb, rgb.ToHsv().ToRgb().ToArgb(), $"HSV of {argb}");
					Assert.AreEqual(argb, rgb.ToHsl().ToRgb().ToArgb(), $"HSL of {argb}");
					Assert.AreEqual(argb, rgb.ToHsv().ToHsl().ToHsv().ToRgb().ToArgb(), $"HSV through HSL of {argb}");
				}
			}
		}
	}

	[TestMethod]
	public void TheAlphaChannel_TravelsThroughEverySpace()
	{
		var hsv = new HsvColor(Hue: 200.0, Saturation: 0.5, Value: 0.5, Alpha: 0.25);

		Assert.AreEqual(0.25, hsv.ToRgb().Alpha, Tolerance);
		Assert.AreEqual(0.25, hsv.ToHsl().Alpha, Tolerance);
		Assert.AreEqual(0.25, hsv.ToHsl().ToHsv().Alpha, Tolerance);
		Assert.AreEqual(0.25, hsv.ToHsl().ToRgb().ToHsv().Alpha, Tolerance);
		Assert.AreEqual(64, hsv.ToRgb().ToArgb().A);
	}

	[TestMethod]
	public void TheAlphaChannel_IsOpaqueUnlessSet()
	{
		Assert.AreEqual(1.0, new RgbColor(Red: 0.1, Green: 0.2, Blue: 0.3).Alpha);
		Assert.AreEqual(1.0, new HsvColor(Hue: 10, Saturation: 0.1, Value: 0.2).Alpha);
		Assert.AreEqual(1.0, new HslColor(Hue: 10, Saturation: 0.1, Lightness: 0.2).Alpha);
		Assert.AreEqual(0.0, default(RgbColor).Alpha);
	}

	[TestMethod]
	public void ToHsv_KeepsTheHueThatTheCallerGivesToAGrayAndToBlack()
	{
		Assert.AreEqual(210.0, new RgbColor(0.5, 0.5, 0.5).ToHsv(achromaticHue: 210.0).Hue);
		Assert.AreEqual(210.0, new RgbColor(0.0, 0.0, 0.0).ToHsv(achromaticHue: 210.0).Hue);
		Assert.AreEqual(210.0, new RgbColor(1.0, 1.0, 1.0).ToHsl(achromaticHue: 210.0).Hue);
		Assert.AreEqual(0.0, new RgbColor(0.5, 0.5, 0.5).ToHsv().Hue);
	}

	[TestMethod]
	public void ToHsv_IgnoresTheHueThatTheCallerGivesToAColorThatHasOne() =>
		Assert.AreEqual(120.0, new RgbColor(0.0, 1.0, 0.0).ToHsv(achromaticHue: 210.0).Hue, Tolerance);

	[TestMethod]
	public void ToHsv_ReducesTheHueToTheRangeOfTheCircle()
	{
		Assert.AreEqual(350.0, new RgbColor(1.0, 0.0, 1.0 / 6.0).ToHsv().Hue, 1e-6);
		Assert.AreEqual(0.0, new RgbColor(0.5, 0.5, 0.5).ToHsv(achromaticHue: 360.0).Hue);
		Assert.AreEqual(350.0, new RgbColor(0.5, 0.5, 0.5).ToHsv(achromaticHue: -10.0).Hue);
		Assert.AreEqual(0.0, new RgbColor(0.5, 0.5, 0.5).ToHsv(achromaticHue: double.NaN).Hue);
	}

	[TestMethod]
	[DataRow(0.0, 0.0)]
	[DataRow(90.0, 90.0)]
	[DataRow(359.5, 359.5)]
	[DataRow(360.0, 0.0)]
	[DataRow(370.0, 10.0)]
	[DataRow(720.0, 0.0)]
	[DataRow(-10.0, 350.0)]
	[DataRow(-360.0, 0.0)]
	[DataRow(-1e-14, 0.0)]
	[DataRow(-double.Epsilon, 0.0)]
	[DataRow(double.NaN, 0.0)]
	[DataRow(double.PositiveInfinity, 0.0)]
	[DataRow(double.NegativeInfinity, 0.0)]
	public void NormalizeHue_ReducesAHueToZeroInclusiveAndThreeHundredSixtyExclusive(double hue, double expected) =>
		Assert.AreEqual(expected, HsvColor.NormalizeHue(hue), Tolerance);

	[TestMethod]
	public void TheConversionBetweenHsvAndHsl_CopiesTheHueOfAGrayAndOfBlack()
	{
		HslColor gray = new HsvColor(Hue: 210.0, Saturation: 0.0, Value: 0.5).ToHsl();
		HslColor black = new HsvColor(Hue: 210.0, Saturation: 0.7, Value: 0.0).ToHsl();
		HslColor white = new HsvColor(Hue: 210.0, Saturation: 0.0, Value: 1.0).ToHsl();

		Assert.AreEqual(210.0, gray.Hue);
		Assert.AreEqual(210.0, black.Hue);
		Assert.AreEqual(210.0, white.Hue);
		Assert.AreEqual(210.0, gray.ToHsv().Hue);
		Assert.AreEqual(210.0, new HslColor(Hue: 210.0, Saturation: 0.0, Lightness: 0.0).ToHsv().Hue);
	}

	[TestMethod]
	public void ToRgb_ReadsTheHueModuloTheCircle()
	{
		RgbColor red = new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0).ToRgb();

		Assert.AreEqual(red, new HsvColor(Hue: 360.0, Saturation: 1.0, Value: 1.0).ToRgb());
		Assert.AreEqual(red, new HsvColor(Hue: -360.0, Saturation: 1.0, Value: 1.0).ToRgb());
		Assert.AreEqual(red, new HsvColor(Hue: 720.0, Saturation: 1.0, Value: 1.0).ToRgb());
	}

	[TestMethod]
	public void ToArgb_RoundsToTheNearestByteAndClampsOutOfRangeChannels()
	{
		Assert.AreEqual(new ArgbColor(A: 255, R: 128, G: 0, B: 255), new RgbColor(0.5, -0.5, 7.0).ToArgb());
		Assert.AreEqual(new ArgbColor(A: 0, R: 0, G: 0, B: 0), new RgbColor(Red: double.NaN, Green: 0.0, Blue: 0.0, Alpha: 0.0).ToArgb());

		Assert.AreEqual(
			new ArgbColor(A: 128, R: 1, G: 2, B: 3),
			new RgbColor(Red: 1.0 / 255.0, Green: 2.0 / 255.0, Blue: 3.0 / 255.0, Alpha: 128.0 / 255.0).ToArgb()
		);
	}

	[TestMethod]
	public void SplitIntensity_LeavesAColorThatIsWithinRangeAndReportsOne()
	{
		var color = new RgbColor(Red: 0.2, Green: 0.9, Blue: 1.0, Alpha: 0.5);

		RgbColor split = color.SplitIntensity(out double intensity);

		Assert.AreEqual(color, split);
		Assert.AreEqual(1.0, intensity);
	}

	[TestMethod]
	public void SplitIntensity_TakesTheLargestChannelAboveOneAsTheIntensity()
	{
		var color = new RgbColor(Red: 2.0, Green: 1.0, Blue: 0.5, Alpha: 0.25);

		RgbColor split = color.SplitIntensity(out double intensity);

		Assert.AreEqual(2.0, intensity);
		Assert.AreEqual(new RgbColor(Red: 1.0, Green: 0.5, Blue: 0.25, Alpha: 0.25), split);
		Assert.AreEqual(color, split.ApplyIntensity(intensity));
	}

	[TestMethod]
	public void SplitIntensity_RoundTripsAHighDynamicRangeColorThroughTheEditorSpace()
	{
		var color = new RgbColor(1.6, 0.8, 1.2);

		RgbColor edited = color.SplitIntensity(out double intensity);
		HsvColor hsv = edited.ToHsv();

		Assert.AreEqual(1.0, hsv.Value, Tolerance);
		Assert.AreEqual(1.6, intensity, Tolerance);

		RgbColor restored = hsv.ToRgb().ApplyIntensity(intensity);

		Assert.AreEqual(color.Red, restored.Red, Tolerance);
		Assert.AreEqual(color.Green, restored.Green, Tolerance);
		Assert.AreEqual(color.Blue, restored.Blue, Tolerance);
	}

	[TestMethod]
	public void SplitIntensity_TreatsNotANumberAsNoIntensity()
	{
		new RgbColor(double.NaN, 0.5, 0.5).SplitIntensity(out double intensity);
		Assert.AreEqual(1.0, intensity);
	}

	[TestMethod]
	public void GetChannel_ReadsEachChannelAsAPosition()
	{
		var hsv = new HsvColor(Hue: 180.0, Saturation: 0.5, Value: 0.8, Alpha: 0.3);
		RgbColor rgb = hsv.ToRgb();

		Assert.AreEqual(0.5, hsv.GetChannel(ColorChannel.Hue), Tolerance);
		Assert.AreEqual(0.5, hsv.GetChannel(ColorChannel.Saturation), Tolerance);
		Assert.AreEqual(0.8, hsv.GetChannel(ColorChannel.Value), Tolerance);
		Assert.AreEqual(0.3, hsv.GetChannel(ColorChannel.Alpha), Tolerance);
		Assert.AreEqual(rgb.Red, hsv.GetChannel(ColorChannel.Red), Tolerance);
		Assert.AreEqual(rgb.Green, hsv.GetChannel(ColorChannel.Green), Tolerance);
		Assert.AreEqual(rgb.Blue, hsv.GetChannel(ColorChannel.Blue), Tolerance);
	}

	[TestMethod]
	public void GetChannel_ReadsAHueOfExactlyTheFullCircleAsTheEndOfTheRange()
	{
		Assert.AreEqual(1.0, new HsvColor(Hue: 360.0, Saturation: 1.0, Value: 1.0).GetChannel(ColorChannel.Hue));
		Assert.AreEqual(0.0, new HsvColor(Hue: 720.0, Saturation: 1.0, Value: 1.0).GetChannel(ColorChannel.Hue));
		Assert.AreEqual(1.0, new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0).WithChannel(ColorChannel.Hue, 1.0).GetChannel(ColorChannel.Hue));
	}

	[TestMethod]
	public void WithChannel_ReplacesOneChannelAndLeavesTheOthers()
	{
		var hsv = new HsvColor(Hue: 180.0, Saturation: 0.5, Value: 0.8, Alpha: 0.3);

		Assert.AreEqual(hsv with { Hue = 90.0 }, hsv.WithChannel(ColorChannel.Hue, 0.25));
		Assert.AreEqual(hsv with { Saturation = 0.1 }, hsv.WithChannel(ColorChannel.Saturation, 0.1));
		Assert.AreEqual(hsv with { Value = 0.2 }, hsv.WithChannel(ColorChannel.Value, 0.2));
		Assert.AreEqual(hsv with { Alpha = 1.0 }, hsv.WithChannel(ColorChannel.Alpha, 1.0));
	}

	[TestMethod]
	public void WithChannel_ClampsThePositionAndTreatsNotANumberAsZero()
	{
		var hsv = new HsvColor(Hue: 180.0, Saturation: 0.5, Value: 0.8);

		Assert.AreEqual(360.0, hsv.WithChannel(ColorChannel.Hue, 4.0).Hue);
		Assert.AreEqual(0.0, hsv.WithChannel(ColorChannel.Saturation, -1.0).Saturation);
		Assert.AreEqual(0.0, hsv.WithChannel(ColorChannel.Value, double.NaN).Value);
	}

	[TestMethod]
	public void WithChannel_ChangesARgbChannelThroughRgb()
	{
		var hsv = new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0);

		HsvColor changed = hsv.WithChannel(ColorChannel.Green, 1.0);

		Assert.AreEqual(60.0, changed.Hue, Tolerance);
		Assert.AreEqual(1.0, changed.Saturation, Tolerance);
		Assert.AreEqual(1.0, changed.Value, Tolerance);
	}

	[TestMethod]
	public void WithChannel_KeepsTheHueWhenARgbChannelMakesAGray()
	{
		var hsv = new HsvColor(Hue: 210.0, Saturation: 0.5, Value: 0.5);

		HsvColor gray = new HsvColor(Hue: 210.0, Saturation: 0.0, Value: 0.5).WithChannel(ColorChannel.Red, 0.5);

		Assert.AreEqual(210.0, gray.Hue);
		Assert.AreEqual(0.0, gray.Saturation, Tolerance);
		Assert.AreEqual(210.0, hsv.WithChannel(ColorChannel.Saturation, 0.0).Hue);
	}

	[TestMethod]
	public void TheChannelMethods_RejectAChannelThatIsNotAMember()
	{
		var hsv = new HsvColor(Hue: 0.0, Saturation: 0.0, Value: 0.0);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => hsv.GetChannel((ColorChannel)99));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => hsv.WithChannel((ColorChannel)99, 0.5));
	}

	[TestMethod]
	public void EveryChannel_RoundTripsThroughItsPosition()
	{
		var hsv = new HsvColor(Hue: 200.0, Saturation: 0.6, Value: 0.7, Alpha: 0.9);

		foreach (ColorChannel channel in Enum.GetValues<ColorChannel>())
		{
			HsvColor changed = hsv.WithChannel(channel, hsv.GetChannel(channel));

			Assert.AreEqual(expected: hsv.Hue, actual: changed.Hue, delta: 1e-6, message: channel.ToString());
			Assert.AreEqual(expected: hsv.Saturation, actual: changed.Saturation, delta: 1e-9, message: channel.ToString());
			Assert.AreEqual(expected: hsv.Value, actual: changed.Value, delta: 1e-9, message: channel.ToString());
			Assert.AreEqual(expected: hsv.Alpha, actual: changed.Alpha, delta: 1e-9, message: channel.ToString());
		}
	}
}
