using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Markdown;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using MarkdownBrush = Avalonia.Media.ISolidColorBrush;

namespace Nickelony.CodeKit.Markdown.Avalonia;

#else
using Nickelony.CodeKit.Editor.Wpf.Media;
using System.Windows;
using System.Windows.Media;
using MarkdownBrush = System.Windows.Media.SolidColorBrush;

namespace Nickelony.CodeKit.Markdown.Wpf;

#endif // AVALONIA

/// <summary>
/// The engine resources (brushes and fonts) a Markdown theme resolves to, created once per theme instance.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A <see cref="MarkdownRenderTheme"/> carries neutral descriptors (colors and font family sources). This type turns
/// them into the toolkit's own brush and font types once per theme, so the emitters do not rebuild the same brushes
/// and families for every element.
/// </description>
/// </item>
/// <item>
/// <description>
/// The derived brushes (code background and border) depend only on the theme's surface
/// color and blend ratios. They are computed once per theme with the neutral blend helpers, instead of being blended
/// again for each quote, table cell, thematic break, and inline-code container.
/// </description>
/// </item>
/// <item>
/// <description>
/// A color the theme leaves unset is not a brush: <see cref="Apply"/> refers to the key
/// of its kind in <see cref="MarkdownResourceKeys"/>, so the element follows the theme variant of whatever shows
/// it without a new render.
/// </description>
/// </item>
/// <item>
/// <description>
/// The brush properties of an unset kind hold the default color of the kind, which the code that sets no resource
/// reference keeps using.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="Resolve"/> looks the instance of a theme up in a weak table, so a render resolves
/// its theme once, at its entry point, and hands the instance down to every emitter.
/// </description>
/// </item>
/// <item>
/// <description>
/// The resolved fonts are created on the first thread that resolves a theme and are cached with it, so resolve themes
/// from the thread that renders with the resources.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class MarkdownThemeResources
{
	private static readonly ConditionalWeakTable<MarkdownRenderTheme, MarkdownThemeResources> s_resources = [];

#if AVALONIA
	private static readonly FontFamily s_defaultBodyFontFamily = FontFamily.Default;
#else
	private static readonly FontFamily s_defaultBodyFontFamily = SystemFonts.MessageFontFamily;
#endif

	// How far the muted foreground is blended from the body foreground toward the surface; a low value keeps
	// it close to the body text, a high value makes it faint. A ratio near one half stays legible on light and
	// dark surfaces while reading as secondary text.
	private const double MutedForegroundBlendRatio = 0.45;

	private int _resolveCount;

	private MarkdownThemeResources(MarkdownRenderTheme theme)
	{
		ArgbColor surface = theme.SurfaceBackground ?? ArgbColor.White;
		ArgbColor foreground = theme.Foreground ?? ArgbColor.Black;

		// Blend toward the contrasting pole so derived colors stay visible on light and dark surfaces
		// alike; blending toward black alone would make the code background invisible on black.
		ArgbColor target = surface.GetLuma() >= 0.5 ? ArgbColor.Black : ArgbColor.White;

		Theme = theme;
		Foreground = foreground.ToBrush();
		LinkForeground = (theme.LinkForeground ?? new ArgbColor(A: 0xFF, R: 0x00, G: 0x66, B: 0xCC)).ToBrush();
		Border = ArgbColor.Blend(surface, target, theme.BorderBlendRatio).ToBrush();
		CodeBackground = ArgbColor.Blend(surface, target, theme.CodeBackgroundBlendRatio).ToBrush();

		// The muted foreground is the body foreground blended partway toward the surface, so it stays
		// legible but quieter than body text.
		MutedForeground = ArgbColor.Blend(foreground, surface, MutedForegroundBlendRatio).ToBrush();

		BodyFontFamily = string.IsNullOrWhiteSpace(theme.BodyFontFamily) ? s_defaultBodyFontFamily : new FontFamily(theme.BodyFontFamily);

		CodeFontFamily = string.IsNullOrWhiteSpace(theme.CodeFontFamily)
			? new FontFamily(MarkdownRenderTheme.DefaultCodeFontFamily)
			: new FontFamily(theme.CodeFontFamily);
	}

	internal MarkdownRenderTheme Theme { get; }

	internal MarkdownBrush Foreground { get; }

	internal MarkdownBrush LinkForeground { get; }

	/// <summary>
	/// The theme-derived border brush for quote bars, tables, thematic breaks, code blocks, and inline code,
	/// blended toward the contrasting pole of the surface.
	/// </summary>
	internal MarkdownBrush Border { get; }

	/// <summary>
	/// The theme-derived background brush for code blocks and inline code, blended toward the contrasting pole
	/// of the surface.
	/// </summary>
	internal MarkdownBrush CodeBackground { get; }

	/// <summary>
	/// The theme-derived brush for secondary text, such as an image placeholder: quieter than the body foreground
	/// but still legible.
	/// </summary>
	internal MarkdownBrush MutedForeground { get; }

	/// <summary>The body font family, or the binding's default UI font when the theme names none.</summary>
	public FontFamily BodyFontFamily { get; }

	/// <summary>The font family of code, or the default code font when the theme names none.</summary>
	public FontFamily CodeFontFamily { get; }

	/// <summary>The number of times <see cref="Resolve"/> returned this instance.</summary>
	internal int ResolveCount => Volatile.Read(ref _resolveCount);

	/// <summary>Returns the resources of a theme instance, creating them on the first call for that instance.</summary>
	/// <param name="theme">The theme to resolve.</param>
	/// <returns>The resources shared by every render that uses this theme instance.</returns>
	/// <remarks>
	/// The table is thread-safe, so two threads resolving the same new theme cannot race a lookup and an add
	/// into a duplicate-key failure.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="theme"/> is <see langword="null"/>.</exception>
	public static MarkdownThemeResources Resolve(MarkdownRenderTheme theme)
	{
		ArgumentNullException.ThrowIfNull(theme);

		MarkdownThemeResources resources = s_resources.GetValue(theme, static key => new MarkdownThemeResources(key));

		Interlocked.Increment(ref resources._resolveCount);

		return resources;
	}

	/// <summary>
	/// Whether the color of a kind follows a key of the Markdown theme, because the theme sets none of the colors
	/// the kind depends on.
	/// </summary>
	/// <param name="kind">The kind of the color.</param>
	/// <returns>
	/// <see langword="true"/> when <see cref="Apply"/> writes a resource reference for the kind;
	/// <see langword="false"/> when it writes the brush the theme resolves to.
	/// </returns>
	internal bool IsThemed(MarkdownColorKind kind)
	{
		return kind switch
		{
			MarkdownColorKind.Foreground => Theme.Foreground is null,
			MarkdownColorKind.LinkForeground => Theme.LinkForeground is null,
			MarkdownColorKind.Border or MarkdownColorKind.CodeBackground => Theme.SurfaceBackground is null,
			MarkdownColorKind.MutedForeground => Theme.Foreground is null || Theme.SurfaceBackground is null,
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind is not a color of the Markdown theme."),
		};
	}

	/// <summary>
	/// Returns the brush the theme resolves to for a kind, which an unset color derives from the default color
	/// of the kind.
	/// </summary>
	/// <param name="kind">The kind of the color.</param>
	internal MarkdownBrush BrushOf(MarkdownColorKind kind)
	{
		return kind switch
		{
			MarkdownColorKind.Foreground => Foreground,
			MarkdownColorKind.LinkForeground => LinkForeground,
			MarkdownColorKind.Border => Border,
			MarkdownColorKind.CodeBackground => CodeBackground,
			MarkdownColorKind.MutedForeground => MutedForeground,
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind is not a color of the Markdown theme."),
		};
	}

	/// <summary>
	/// Sets a brush property of an element to the color of a kind: a resource reference while the kind is themed,
	/// and a brush otherwise.
	/// </summary>
	/// <typeparam name="TElement">The type of the element.</typeparam>
	/// <param name="element">The element or run to style, which a render adds to a tree.</param>
	/// <param name="property">The brush property to set.</param>
	/// <param name="kind">The kind of the color.</param>
	/// <returns><paramref name="element"/>, so a call wraps the expression that creates it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> or <paramref name="property"/> is <see langword="null"/>.</exception>
#if AVALONIA
	public TElement Apply<TElement>(TElement element, AvaloniaProperty property, MarkdownColorKind kind)
		where TElement : StyledElement
	{
		if (element is null)
			throw new ArgumentNullException(nameof(element));

		ArgumentNullException.ThrowIfNull(property);

		if (IsThemed(kind))
			element.Bind(property, element.GetResourceObservable(MarkdownResourceKeys.KeyOf(kind)));
		else
			element.SetValue(property, BrushOf(kind));

		return element;
	}
#else
	public TElement Apply<TElement>(TElement element, DependencyProperty property, MarkdownColorKind kind)
		where TElement : DependencyObject
	{
		if (element is null)
			throw new ArgumentNullException(nameof(element));

		ArgumentNullException.ThrowIfNull(property);

		if (!IsThemed(kind))
			element.SetValue(property, BrushOf(kind));
		else if (element is FrameworkElement frameworkElement)
			frameworkElement.SetResourceReference(property, MarkdownResourceKeys.KeyOf(kind));
		else if (element is FrameworkContentElement contentElement)
			contentElement.SetResourceReference(property, MarkdownResourceKeys.KeyOf(kind));
		else
			element.SetValue(property, BrushOf(kind));

		return element;
	}
#endif // AVALONIA
}
