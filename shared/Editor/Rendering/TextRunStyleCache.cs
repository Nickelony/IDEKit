using System.Collections.Concurrent;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Rendering;

#else
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.Rendering;

#endif // AVALONIA

/// <summary>Converts token formatting to a <see cref="TextRunStyle"/> and shares equal styles.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Styles with the same color and traits share one brush and one decoration collection, so a colorizer that styles
/// many tokens creates no brush of its own for each of them.
/// </description>
/// </item>
/// <item>
/// <description>
/// The distinct formattings of one theme are few, so the cache has no bound; a host that switches themes
/// keeps one cache, or drops it with the resolver that owns it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The cache is safe to use from any thread, and the styles it returns are immutable, so several editors can share it.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class TextRunStyleCache
{
	private static readonly TextDecorationCollection s_underlineDecorations = CloneDecorations(TextDecorations.Underline);
	private static readonly TextDecorationCollection s_strikethroughDecorations = CloneDecorations(TextDecorations.Strikethrough);
	private static readonly TextDecorationCollection s_underlineAndStrikethroughDecorations = CreateCombinedDecorations();

	private readonly ConcurrentDictionary<Formatting, TextRunStyle> _styles = new();

	/// <summary>Returns the style for a formatting, converting it on first use.</summary>
	/// <param name="foreground">The foreground color, or <see langword="null"/> to keep the text color.</param>
	/// <param name="isBold">Whether the run is bold.</param>
	/// <param name="isItalic">Whether the run is italic.</param>
	/// <param name="isUnderline">Whether the run is underlined.</param>
	/// <param name="isStrikethrough">Whether the run is struck through.</param>
	/// <returns>
	/// The shared <see cref="TextRunStyle.Empty"/> value
	/// when no argument asks for formatting; otherwise, the style that every call with the same arguments returns,
	/// whose brush and decoration collection are shared.
	/// </returns>
	/// <remarks>
	/// The brush is frozen in WPF and immutable in Avalonia, and so are the decorations in WPF, so the style
	/// can be painted from any thread.
	/// </remarks>
	public TextRunStyle GetOrAdd(ArgbColor? foreground, bool isBold, bool isItalic, bool isUnderline, bool isStrikethrough)
	{
		if (foreground is null && !isBold && !isItalic && !isUnderline && !isStrikethrough)
			return TextRunStyle.Empty;

		return _styles.GetOrAdd(new Formatting(foreground, isBold, isItalic, isUnderline, isStrikethrough), CreateStyle);
	}

	private static TextRunStyle CreateStyle(Formatting formatting)
	{
		Brush? foreground = formatting.Foreground is { } color ? color.ToBrush() : null;

		return new TextRunStyle(
			foreground,
			IsBold: formatting.IsBold,
			IsItalic: formatting.IsItalic,
			TextDecorations: SelectDecorations(formatting.IsUnderline, formatting.IsStrikethrough)
		);
	}

	private static TextDecorationCollection? SelectDecorations(bool isUnderline, bool isStrikethrough)
	{
		return (isUnderline, isStrikethrough) switch
		{
			(true, true) => s_underlineAndStrikethroughDecorations,
			(true, false) => s_underlineDecorations,
			(false, true) => s_strikethroughDecorations,
			_ => null,
		};
	}

	private static TextDecorationCollection CreateCombinedDecorations()
	{
		var decorations = new TextDecorationCollection();

		foreach (TextDecoration decoration in s_underlineDecorations)
			decorations.Add(decoration);

		foreach (TextDecoration decoration in s_strikethroughDecorations)
			decorations.Add(decoration);

#if !AVALONIA
		decorations.Freeze();
#endif
		return decorations;
	}

	private static TextDecorationCollection CloneDecorations(TextDecorationCollection source)
	{
#if AVALONIA
		// The decoration collection is a plain list with no freeze or clone; copy it so the shared
		// value is owned by this type instead of aliasing the toolkit's static instance.
		var clone = new TextDecorationCollection(source);
#else
		TextDecorationCollection clone = source.Clone();
		clone.Freeze();
#endif
		return clone;
	}

	private readonly record struct Formatting(ArgbColor? Foreground, bool IsBold, bool IsItalic, bool IsUnderline, bool IsStrikethrough);
}
