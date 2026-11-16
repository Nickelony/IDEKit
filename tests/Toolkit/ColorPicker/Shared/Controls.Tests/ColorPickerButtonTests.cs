using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows.Media;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the lookless swatch button: the default template finds its part, the swatch shows the color,
/// the theme gives the values and a key of the host wins.
/// </summary>
[STATestClass]
public sealed class ColorPickerButtonTests
{
	private static readonly ArgbColor s_orange = ArgbColor.FromRgb(255, 136, 0);

	[TestMethod]
	public void Realize_FindsThePartOfTheDefaultTemplate_AndThePartShowsTheColor()
	{
		var button = new ColorPickerButton { Color = s_orange };

		using IDisposable scope = TestHost.Realize(button);

		Assert.IsNotNull(button.SwatchPart);
		Assert.AreEqual(s_orange, ColorPickerTestHelpers.ColorOf(button.SwatchPart.Background));
	}

	[TestMethod]
	public void AChangeOfTheColor_PaintsTheSwatch_AndOpensThePickerOnThatColor()
	{
		var button = new ColorPickerButton();

		using IDisposable scope = TestHost.Realize(button);

		button.Color = s_orange;

		Assert.AreEqual(s_orange, ColorPickerTestHelpers.ColorOf(button.SwatchPart!.Background));
		Assert.AreEqual(s_orange, button.Picker.Color);
	}

	[TestMethod]
	public void ACommitOfThePicker_SetsTheColorOfTheButton_AndACancelDoesNot()
	{
		var button = new ColorPickerButton();

		button.Picker.SetLiveFromArgb(s_orange);
		button.Picker.Cancel();

		Assert.AreEqual(ArgbColor.Black, button.Color);

		button.Picker.SetLiveFromArgb(s_orange);
		button.Picker.Commit();

		Assert.AreEqual(s_orange, button.Color);
	}

	[TestMethod]
	public void TheLightAndDarkThemes_GiveTheValuesOfTheKeys()
	{
		var button = new ColorPickerButton();

		using IDisposable scope = TestHost.Realize(button);

		Assert.AreEqual(ArgbColor.FromRgb(0xFF, 0xFF, 0xFF), ColorPickerTestHelpers.ColorOf(button.Background));
		Assert.AreEqual(ArgbColor.FromRgb(0xA0, 0xA0, 0xA0), ColorPickerTestHelpers.ColorOf(button.BorderBrush));

		Assert.AreEqual(ArgbColor.FromRgb(0x1E, 0x1E, 0x1E), ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorPickerButtonBackground));

		Assert.AreEqual(
			ArgbColor.FromRgb(0x9D, 0x9D, 0x9D),
			ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorPickerButtonBorderBrushHover)
		);
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		var button = new ColorPickerButton();

		button.Resources[ColorPickerResourceKeys.ColorPickerButtonBorderBrush] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.Realize(button);

		Assert.AreEqual(ArgbColor.FromRgb(255, 0, 255), ColorPickerTestHelpers.ColorOf(button.BorderBrush));
		Assert.AreEqual(ArgbColor.FromRgb(0xFF, 0xFF, 0xFF), ColorPickerTestHelpers.ColorOf(button.Background));
	}
}
