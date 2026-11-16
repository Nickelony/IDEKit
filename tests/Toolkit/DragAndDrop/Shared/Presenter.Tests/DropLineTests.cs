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
/// Verifies the lookless insertion line: the default template is applied once, the theme gives the Light,
/// Dark and high-contrast values, a key set by the host wins without touching the template, and the thickness
/// is a property that rejects values no layout can use.
/// </summary>
[STATestClass]
public sealed class DropLineTests
{
	[TestMethod]
	public void Realize_AppliesTheDefaultTemplateOnce_AndMovingTheLineAppliesNone()
	{
		DropLine line = new();

		using IDisposable scope = TestHost.Realize(line);

		Assert.AreEqual(1, line.TemplateApplyCount);

		for (int frame = 0; frame < 20; frame++)
		{
			line.Width = 100.0 + frame;
			Canvas.SetLeft(line, frame);
			Canvas.SetTop(line, frame * 22.0);
			line.Measure(new Size(400.0, 400.0));
		}

		Assert.AreEqual(1, line.TemplateApplyCount, "The host places the line again for every pointer move, and the template stays.");
	}

	[TestMethod]
	public void TheLightTheme_GivesTheLightValuesOfTheKeys()
	{
		DropLine line = new();

		using IDisposable scope = TestHost.Realize(line);

		Assert.AreEqual(Color.FromRgb(0x00, 0x78, 0xD4), DragAndDropLookTestHelpers.ColorOf(line.Background));
		Assert.AreEqual(2.0, line.Thickness);
	}

	[TestMethod]
	public void TheThickness_IsTheHeightOfTheLine()
	{
		DropLine line = new();

		using IDisposable scope = TestHost.Realize(line);

		line.Measure(new Size(400.0, 400.0));

		Assert.AreEqual(2.0, line.DesiredSize.Height);

		line.Thickness = 5.0;
		line.Measure(new Size(400.0, 400.0));

		Assert.AreEqual(5.0, line.DesiredSize.Height);
	}

	[TestMethod]
	public void TheDarkTheme_GivesTheDarkValueOfTheKey()
	{
		DropLine line = new();

		using IDisposable scope = TestHost.Realize(line);

		Assert.AreEqual(
			Color.FromRgb(0x00, 0x7F, 0xD4),
			DragAndDropLookTestHelpers.ColorOf(DragAndDropLookTestHelpers.DarkValue(line, DragAndDropResourceKeys.DropLineBackground))
		);
	}

	[TestMethod]
	public void TheHighContrastTheme_GivesTheHotTrackColorInWpfAndAFixedYellowInAvalonia()
	{
		DropLine line = new();

		using IDisposable scope = TestHost.Realize(line);

		Color expected =
#if AVALONIA
		Color.FromRgb(0xFF, 0xFF, 0x00);
#else
		SystemColors.HotTrackColor;
#endif // AVALONIA

		Assert.AreEqual(
			expected,
			DragAndDropLookTestHelpers.ColorOf(DragAndDropLookTestHelpers.HighContrastValue(line, DragAndDropResourceKeys.DropLineBackground))
		);
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		DropLine line = new();

		line.Resources[DragAndDropResourceKeys.DropLineBackground] = new SolidColorBrush(Colors.Magenta);
		line.Resources[DragAndDropResourceKeys.DropLineThickness] = 6.0;

		using IDisposable scope = TestHost.Realize(line);

		Assert.AreEqual(Colors.Magenta, DragAndDropLookTestHelpers.ColorOf(line.Background));
		Assert.AreEqual(6.0, line.Thickness);
		Assert.AreEqual(1, line.TemplateApplyCount);
	}

	[TestMethod]
	public void APropertyOfTheHost_WinsOverTheTheme()
	{
		DropLine line = new() { Background = new SolidColorBrush(Colors.Orange), Thickness = 4.0 };

		using IDisposable scope = TestHost.Realize(line);

		Assert.AreEqual(Colors.Orange, DragAndDropLookTestHelpers.ColorOf(line.Background));
		Assert.AreEqual(4.0, line.Thickness);
	}

	[TestMethod]
	public void Thickness_RejectsValuesThatNoLayoutCanUse()
	{
		DropLine line = new();

		Assert.ThrowsExactly<ArgumentException>(() => line.Thickness = -1.0);
		Assert.ThrowsExactly<ArgumentException>(() => line.Thickness = double.NaN);
		Assert.ThrowsExactly<ArgumentException>(() => line.Thickness = double.PositiveInfinity);

		line.Thickness = 0.0;

		Assert.AreEqual(0.0, line.Thickness);
	}

	[TestMethod]
	public void TheLine_TakesNoPointerEvent()
	{
		DropLine line = new();
		Assert.IsFalse(line.IsHitTestVisible);
	}
}
