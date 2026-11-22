using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[TestClass]
public sealed class TextRunStyleCacheTests
{
	private static readonly ArgbColor s_red = ArgbColor.FromRgb(255, 0, 0);
	private static readonly ArgbColor s_green = ArgbColor.FromRgb(0, 255, 0);

	[TestMethod]
	public void GetOrAdd_NoFormatting_ReturnsTheEmptyStyle()
	{
		var cache = new TextRunStyleCache();

		TextRunStyle style = cache.GetOrAdd(foreground: null, isBold: false, isItalic: false, isUnderline: false, isStrikethrough: false);

		Assert.AreEqual(TextRunStyle.Empty, style);
		Assert.IsFalse(style.HasFormatting);
	}

	[TestMethod]
	public void GetOrAdd_ForegroundAndTraits_AreCarriedToTheStyle()
	{
		var cache = new TextRunStyleCache();

		TextRunStyle style = cache.GetOrAdd(s_red, isBold: true, isItalic: true, isUnderline: false, isStrikethrough: false);

		Assert.AreEqual(s_red.ToColor(), ColorOf(style));
		Assert.IsTrue(style.IsBold);
		Assert.IsTrue(style.IsItalic);
		Assert.IsNull(style.TextDecorations);
	}

	[TestMethod]
	public void GetOrAdd_TheSameFormatting_ReturnsTheSameBrush()
	{
		var cache = new TextRunStyleCache();

		TextRunStyle first = cache.GetOrAdd(s_red, isBold: false, isItalic: false, isUnderline: true, isStrikethrough: false);
		TextRunStyle second = cache.GetOrAdd(s_red, isBold: false, isItalic: false, isUnderline: true, isStrikethrough: false);

		Assert.AreSame(first.Foreground, second.Foreground);
		Assert.AreSame(first.TextDecorations, second.TextDecorations);
	}

	[TestMethod]
	public void GetOrAdd_AnotherColor_ReturnsAnotherBrushWithTheSameDecorations()
	{
		var cache = new TextRunStyleCache();

		TextRunStyle red = cache.GetOrAdd(s_red, isBold: false, isItalic: false, isUnderline: true, isStrikethrough: false);
		TextRunStyle green = cache.GetOrAdd(s_green, isBold: false, isItalic: false, isUnderline: true, isStrikethrough: false);

		Assert.AreNotSame(red.Foreground, green.Foreground);
		Assert.AreSame(red.TextDecorations, green.TextDecorations);
	}

	[TestMethod]
	public void GetOrAdd_TwoCaches_ShareTheDecorationsOfTheSameTraits()
	{
		TextRunStyle first = new TextRunStyleCache().GetOrAdd(null, isBold: false, isItalic: false, isUnderline: false, isStrikethrough: true);
		TextRunStyle second = new TextRunStyleCache().GetOrAdd(null, isBold: true, isItalic: false, isUnderline: false, isStrikethrough: true);

		Assert.AreSame(first.TextDecorations, second.TextDecorations);
	}

	[TestMethod]
	[DataRow(true, false, new[] { TextDecorationLocation.Underline })]
	[DataRow(false, true, new[] { TextDecorationLocation.Strikethrough })]
	[DataRow(true, true, new[] { TextDecorationLocation.Underline, TextDecorationLocation.Strikethrough })]
	public void GetOrAdd_UnderlineAndStrikethrough_SelectTheDecorations(
		bool isUnderline,
		bool isStrikethrough,
		TextDecorationLocation[] expectedLocations
	)
	{
		var cache = new TextRunStyleCache();

		TextRunStyle style = cache.GetOrAdd(null, isBold: false, isItalic: false, isUnderline, isStrikethrough);

		Assert.IsNotNull(style.TextDecorations);
		CollectionAssert.AreEquivalent(expectedLocations, style.TextDecorations.Select(decoration => decoration.Location).ToArray());
	}

	[TestMethod]
	public void GetOrAdd_NoDecoration_LeavesTheDecorationsNull()
	{
		var cache = new TextRunStyleCache();

		TextRunStyle style = cache.GetOrAdd(s_red, isBold: false, isItalic: false, isUnderline: false, isStrikethrough: false);

		Assert.IsNull(style.TextDecorations);
	}

	[TestMethod]
	public void GetOrAdd_ManyThreads_AgreeOnOneStyle()
	{
		var cache = new TextRunStyleCache();
		var styles = new TextRunStyle[16];

		Parallel.For(
			0,
			styles.Length,
			index => styles[index] = cache.GetOrAdd(s_red, isBold: true, isItalic: false, isUnderline: true, isStrikethrough: true)
		);

		Assert.IsTrue(styles.All(style => ReferenceEquals(style.Foreground, styles[0].Foreground)));
		Assert.IsTrue(styles.All(style => ReferenceEquals(style.TextDecorations, styles[0].TextDecorations)));
	}

#if !AVALONIA
	[TestMethod]
	public void GetOrAdd_TheBrushAndTheDecorations_AreFrozen()
	{
		var cache = new TextRunStyleCache();

		TextRunStyle style = cache.GetOrAdd(s_red, isBold: false, isItalic: false, isUnderline: true, isStrikethrough: true);

		Assert.IsTrue(style.Foreground!.IsFrozen);
		Assert.IsTrue(style.TextDecorations!.IsFrozen);
	}
#endif // !AVALONIA

#if AVALONIA
	private static Color ColorOf(TextRunStyle style) => Assert.IsInstanceOfType<ISolidColorBrush>(style.Foreground).Color;
#else
	private static Color ColorOf(TextRunStyle style) => Assert.IsInstanceOfType<SolidColorBrush>(style.Foreground).Color;
#endif // AVALONIA
}
