#if AVALONIADRAGDROP
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.DragDrop.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.DragDrop.Wpf.Tests;

#endif // AVALONIADRAGDROP

/// <summary>
/// Verifies the lookless hint beside the pointer: the default template draws the text and is applied once, the theme gives the Light,
/// Dark and high-contrast values, a key set by the host wins without touching the template, and the effect is a state that rejects a flag
/// no effect has.
/// </summary>
[STATestClass]
public sealed class DropHintTests
{
	[TestMethod]
	public void Realize_DrawsTheText_AndANewTextAppliesNoTemplate()
	{
		DropHint hint = new() { Text = "Move to src" };

		using IDisposable scope = TestHost.Realize(hint);

		Assert.AreEqual(1, hint.TemplateApplyCount);
		Assert.AreEqual("Move to src", FindText(hint).Text);

		for (int frame = 0; frame < 20; frame++)
		{
			hint.Text = $"Move to folder {frame}";
			hint.DropEffect = frame % 2 == 0 ? TransferEffects.Copy : TransferEffects.Move;

			Canvas.SetLeft(hint, frame);
			hint.Measure(new Size(400.0, 400.0));
		}

		Assert.AreEqual(1, hint.TemplateApplyCount, "The host changes the text for every pointer move, and the template stays.");
		Assert.AreEqual("Move to folder 19", FindText(hint).Text);
	}

	[TestMethod]
	public void TheLightTheme_GivesTheLightValuesOfTheKeys()
	{
		DropHint hint = new() { Text = "Move" };

		using IDisposable scope = TestHost.Realize(hint);

		Assert.AreEqual(Color.FromArgb(a: 0xF0, r: 0x2D, g: 0x2D, b: 0x30), DragDropLookTestHelpers.ColorOf(hint.Background));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), DragDropLookTestHelpers.ColorOf(hint.Foreground));
		Assert.AreEqual(new Thickness(left: 6.0, top: 2.0, right: 6.0, bottom: 2.0), hint.Padding);
		Assert.AreEqual(new CornerRadius(0.0), hint.CornerRadius);
	}

	[TestMethod]
	public void TheDarkTheme_GivesTheDarkValuesOfTheKeys()
	{
		DropHint hint = new();

		using IDisposable scope = TestHost.Realize(hint);

		Assert.AreEqual(
			Color.FromArgb(a: 0xF0, r: 0x3C, g: 0x3C, b: 0x3C),
			DragDropLookTestHelpers.ColorOf(DragDropLookTestHelpers.DarkValue(hint, DragDropResourceKeys.DropHintBackground))
		);

		Assert.AreEqual(
			Color.FromRgb(0xFF, 0xFF, 0xFF),
			DragDropLookTestHelpers.ColorOf(DragDropLookTestHelpers.DarkValue(hint, DragDropResourceKeys.DropHintForeground))
		);
	}

	[TestMethod]
	public void TheHighContrastTheme_GivesTheSelectionColorsOfTheSystemInWpfAndAFixedPaletteInAvalonia()
	{
		DropHint hint = new();

		using IDisposable scope = TestHost.Realize(hint);

		object? background = DragDropLookTestHelpers.HighContrastValue(hint, DragDropResourceKeys.DropHintBackground);
		object? foreground = DragDropLookTestHelpers.HighContrastValue(hint, DragDropResourceKeys.DropHintForeground);

#if AVALONIADRAGDROP
		Assert.AreEqual(Color.FromRgb(0x1A, 0xEB, 0xFF), DragDropLookTestHelpers.ColorOf(background));
		Assert.AreEqual(Colors.Black, DragDropLookTestHelpers.ColorOf(foreground));
#else
		Assert.AreEqual(SystemColors.HighlightColor, DragDropLookTestHelpers.ColorOf(background));
		Assert.AreEqual(SystemColors.HighlightTextColor, DragDropLookTestHelpers.ColorOf(foreground));
#endif // AVALONIADRAGDROP
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		DropHint hint = new();

		hint.Resources[DragDropResourceKeys.DropHintBackground] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.Realize(hint);

		Assert.AreEqual(Colors.Magenta, DragDropLookTestHelpers.ColorOf(hint.Background));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), DragDropLookTestHelpers.ColorOf(hint.Foreground), "Only the overridden key changes.");
		Assert.AreEqual(1, hint.TemplateApplyCount);
	}

	[TestMethod]
	public void TheEffect_IsAStateOfTheControl()
	{
		DropHint hint = new();

		Assert.AreEqual(TransferEffects.None, hint.DropEffect);

		hint.DropEffect = TransferEffects.Copy;

		Assert.AreEqual(TransferEffects.Copy, hint.DropEffect);

#if AVALONIADRAGDROP
		Assert.IsTrue(hint.Classes.Contains(":copy"));
		Assert.IsFalse(hint.Classes.Contains(":move"));

		hint.DropEffect = TransferEffects.Move;

		Assert.IsTrue(hint.Classes.Contains(":move"));
		Assert.IsFalse(hint.Classes.Contains(":copy"));

		hint.DropEffect = TransferEffects.None;

		Assert.IsFalse(hint.Classes.Contains(":move"));
		Assert.IsFalse(hint.Classes.Contains(":link"));
#endif // AVALONIADRAGDROP

		Assert.ThrowsExactly<ArgumentException>(() => hint.DropEffect = (TransferEffects)0x40);
	}

	[TestMethod]
	public void Text_OfNull_IsEmpty()
	{
		DropHint hint = new() { Text = "Move" };

		hint.Text = null!;

		Assert.AreEqual(string.Empty, hint.Text);
	}

	[TestMethod]
	public void TheHint_TakesNoPointerEvent()
	{
		DropHint hint = new();
		Assert.IsFalse(hint.IsHitTestVisible);
	}

	private static TextBlock FindText(DropHint hint) => TestHost.FindVisualDescendants<TextBlock>(hint).Single();
}
