using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using MarkdownBrush = Avalonia.Media.ISolidColorBrush;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Media;
using MarkdownBrush = System.Windows.Media.SolidColorBrush;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Pins the derived-brush math of <see cref="MarkdownThemeResources"/>: the code background and border
/// are blended from the theme's surface, and the muted foreground from its body foreground, so each must stay distinct
/// from the input it is derived from and keep its alpha.
/// </summary>
[STATestClass]
public sealed class MarkdownThemeResourcesTests
{
	private static readonly MarkdownRenderTheme s_light = MarkdownRenderTheme.Default;

	private static readonly MarkdownRenderTheme s_dark = MarkdownRenderTheme.Default with
	{
		SurfaceBackground = ArgbColor.Black,
		Foreground = ArgbColor.White,
	};

	[TestMethod]
	public void DerivedBrushes_LightTheme_DifferFromSurfaceAndForegroundAndStayOpaque()
	{
		Color surface = SurfaceOf(s_light);
		Color foreground = GetColor(MarkdownThemeResources.Resolve(s_light).Foreground);

		AssertDerived(MarkdownThemeResources.Resolve(s_light).CodeBackground, surface, "code background");
		AssertDerived(MarkdownThemeResources.Resolve(s_light).BorderBrush, surface, "border");
		AssertDerived(MarkdownThemeResources.Resolve(s_light).MutedForeground, foreground, "muted foreground");
	}

	[TestMethod]
	public void DerivedBrushes_DarkTheme_DifferFromSurfaceAndForegroundAndStayOpaque()
	{
		Color surface = SurfaceOf(s_dark);
		Color foreground = GetColor(MarkdownThemeResources.Resolve(s_dark).Foreground);

		AssertDerived(MarkdownThemeResources.Resolve(s_dark).CodeBackground, surface, "code background");
		AssertDerived(MarkdownThemeResources.Resolve(s_dark).BorderBrush, surface, "border");
		AssertDerived(MarkdownThemeResources.Resolve(s_dark).MutedForeground, foreground, "muted foreground");
	}

	[TestMethod]
	public void CodeBackground_BlendsTowardTheContrastingPole()
	{
		// The surface blend target is the pole contrasting with the surface's luma, so a light surface
		// darkens its code background while a dark surface lightens it.
		Color lightSurface = SurfaceOf(s_light);
		Color lightCode = GetColor(MarkdownThemeResources.Resolve(s_light).CodeBackground);
		Color darkSurface = SurfaceOf(s_dark);
		Color darkCode = GetColor(MarkdownThemeResources.Resolve(s_dark).CodeBackground);

		Assert.IsLessThan(lightSurface.R, lightCode.R);
		Assert.IsGreaterThan(darkSurface.R, darkCode.R);
	}

	[TestMethod]
	public void Resolve_SameThemeInstance_ReturnsTheSameResourcesAndCountsEachCall()
	{
		MarkdownRenderTheme theme = s_light with { BodyFontSize = 13.0 };

		var first = MarkdownThemeResources.Resolve(theme);
		var second = MarkdownThemeResources.Resolve(theme);

		Assert.AreSame(first, second);
		Assert.AreSame(theme, first.Theme);
		Assert.AreEqual(2, first.ResolveCount);
	}

	[TestMethod]
	public void Resolve_EqualThemeInstanceThatIsAnotherObject_ReturnsOtherResources()
	{
		MarkdownRenderTheme theme = s_light with { BodyFontSize = 13.0 };
		MarkdownRenderTheme copy = theme with { };

		Assert.AreEqual(theme, copy);
		Assert.AreNotSame(MarkdownThemeResources.Resolve(theme), MarkdownThemeResources.Resolve(copy));
	}

	[TestMethod]
	public void IsThemed_ForADefaultTheme_IsTrueForEveryKind()
	{
		var resources = MarkdownThemeResources.Resolve(MarkdownRenderTheme.Default with { BodyFontSize = 15.0 });

		foreach (MarkdownColorKind kind in Enum.GetValues<MarkdownColorKind>())
			Assert.IsTrue(resources.IsThemed(kind), $"{kind} must follow a key while the theme sets no color.");
	}

	[TestMethod]
	public void IsThemed_ForAThemeWithEveryColor_IsFalseForEveryKind()
	{
		var resources = MarkdownThemeResources.Resolve(
			MarkdownRenderTheme.Default with
			{
				Foreground = ArgbColor.White,
				SurfaceBackground = ArgbColor.Black,
				LinkForeground = ArgbColor.FromRgb(0x4D, 0xA3, 0xFF),
			}
		);

		foreach (MarkdownColorKind kind in Enum.GetValues<MarkdownColorKind>())
			Assert.IsFalse(resources.IsThemed(kind), $"{kind} must keep the explicit colors of the theme.");
	}

	[TestMethod]
	public void IsThemed_WhenOnlyTheForegroundIsSet_KeepsTheKeysOfWhatDerivesFromTheSurface()
	{
		var resources = MarkdownThemeResources.Resolve(MarkdownRenderTheme.Default with { Foreground = ArgbColor.White });

		Assert.IsFalse(resources.IsThemed(MarkdownColorKind.Foreground));
		Assert.IsTrue(resources.IsThemed(MarkdownColorKind.CodeBackground));
		Assert.IsTrue(resources.IsThemed(MarkdownColorKind.BorderBrush));
		Assert.IsTrue(resources.IsThemed(MarkdownColorKind.MutedForeground));
		Assert.IsTrue(resources.IsThemed(MarkdownColorKind.LinkForeground));
	}

	[TestMethod]
	public void Resolve_ANullTheme_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownThemeResources.Resolve(null!));

	[TestMethod]
	public void Apply_ANullElement_Throws()
	{
		var resources = MarkdownThemeResources.Resolve(s_light);

		Assert.ThrowsExactly<ArgumentNullException>(() => resources.Apply<TextBlock>(null!, TextBlock.ForegroundProperty, MarkdownColorKind.Foreground));
	}

	[TestMethod]
	public void Apply_ANullProperty_Throws()
	{
		var resources = MarkdownThemeResources.Resolve(s_light);

		Assert.ThrowsExactly<ArgumentNullException>(() => resources.Apply(new TextBlock(), null!, MarkdownColorKind.Foreground));
	}

	[TestMethod]
	public void Apply_AnUndefinedKind_Throws()
	{
		var resources = MarkdownThemeResources.Resolve(s_light);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => resources.Apply(new TextBlock(), TextBlock.ForegroundProperty, (MarkdownColorKind)99));
	}

	private static void AssertDerived(MarkdownBrush brush, Color input, string name)
	{
		Color color = GetColor(brush);

		Assert.AreNotEqual(input, color, $"The {name} must not equal the theme input it is derived from.");
		Assert.AreEqual((byte)0xFF, color.A, $"The {name} must stay fully opaque.");
	}

	private static Color GetColor(MarkdownBrush brush) => brush.Color;

	private static Color SurfaceOf(MarkdownRenderTheme theme)
	{
		ArgbColor surface = theme.SurfaceBackground ?? ArgbColor.White;
		return Color.FromArgb(a: surface.A, r: surface.R, g: surface.G, b: surface.B);
	}
}
