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
/// The fonts of a Markdown theme and the way to style an element of the host with the colors of the rendered Markdown,
/// so the element matches the Markdown beside it.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="Resolve"/> returns one instance per <see cref="MarkdownRenderTheme"/> instance. The lookup compares the
/// instance by reference, not by value, so a caller keeps its theme instance and resolves it again for every render.
/// A copy of the theme made with <c>with</c> is another instance and has resources of its own.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="Apply"/> sets a brush property of an element to the color of a <see cref="MarkdownColorKind"/>. While the
/// theme leaves unset any color that the kind derives from, the element refers to the key of the kind in
/// <see cref="MarkdownResourceKeys"/>, so it follows the theme variant of whatever shows it without a new render. Once the
/// theme sets every one of those colors, the element gets a brush with the color that the theme resolves to, and it does
/// not follow the variant. The muted foreground derives from the foreground and the surface background, so a theme that
/// sets only the foreground keeps the key of the muted foreground.
/// </description>
/// </item>
/// <item>
/// <description>
/// The colors that each kind derives from: the foreground and the link foreground each follow their own color of the
/// theme, the border and the code background follow the surface background, and the muted foreground follows the
/// foreground and the surface background together.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="BodyFontFamily"/> falls back to the default UI font of the engine and <see cref="CodeFontFamily"/> to
/// <see cref="MarkdownRenderTheme.DefaultCodeFontFamily"/>, when the theme names none.
/// </description>
/// </item>
/// <item>
/// <description>
/// Resolve a theme on the thread that renders with it. The resources of a theme are created on the first thread that
/// resolves it, and <see cref="Apply"/> writes to an element, so it runs on the thread of that element.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class MarkdownThemeResources
{
	// A render resolves its theme once, at its entry point, and hands the instance down to every emitter, so the brushes and the families are
	// not built again for each element. The weak table keys the instance by reference and ends the resources with the theme. The derived
	// brushes (code background and border) are computed once per theme with the neutral blend helpers.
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
		BorderBrush = ArgbColor.Blend(surface, target, theme.BorderBlendRatio).ToBrush();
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
	internal MarkdownBrush BorderBrush { get; }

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
	/// <returns>The resources shared by every render that uses this theme instance, the same object for every call.</returns>
	/// <remarks>
	/// The lookup compares <paramref name="theme"/> by reference. The call is thread-safe, and two threads that resolve the same
	/// new theme get the same resources.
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
	/// Whether the color of a kind follows a key of the Markdown theme, because the theme leaves unset any of the colors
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
			MarkdownColorKind.BorderBrush or MarkdownColorKind.CodeBackground => Theme.SurfaceBackground is null,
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
			MarkdownColorKind.BorderBrush => BorderBrush,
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
	/// <remarks>
	/// An element that refers to a key takes the value of the theme variant in force, which the host includes as the theming guide
	/// says, and an Avalonia host that never included the Markdown theme leaves the property unset. On WPF, an element that is neither
	/// a framework element nor a framework content element always gets the brush, because it cannot hold a resource reference.
	/// </remarks>
	/// <returns><paramref name="element"/>, so a call wraps the expression that creates it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> or <paramref name="property"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined <see cref="MarkdownColorKind"/>.</exception>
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
