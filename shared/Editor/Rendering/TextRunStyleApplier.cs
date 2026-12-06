#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Avalonia.Rendering;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Wpf.Rendering;

#endif // AVALONIA

/// <summary>Applies <see cref="TextRunStyle"/> values to visual line elements.</summary>
/// <remarks>
/// <para>
/// The foreground brush is set when the style carries one, the typeface changes only when the style requests bold
/// or italic text, and the text decorations are set when the style carries a non-empty collection.
/// </para>
/// <para>
/// The typeface overload accepts a caller-derived typeface so a transformer can cache the derived value per style
/// and base typeface; the helper performs no caching. The supplied typeface is applied under the same condition
/// as the derived one: only when the style requests bold or italic text.
/// </para>
/// <para>
/// Brushes and decoration collections should be immutable before they are applied, so a shared value can be used
/// between elements without observing a later mutation.
/// </para>
/// </remarks>
public static class TextRunStyleApplier
{
	/// <summary>
	/// Applies the style to the visual line element, deriving the typeface from the element's current typeface
	/// when the style requests bold or italic text.
	/// </summary>
	/// <param name="element">The visual line element to apply the style to.</param>
	/// <param name="style">The style to apply.</param>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	public static void Apply(VisualLineElement element, TextRunStyle style)
	{
		ArgumentNullException.ThrowIfNull(element);

		Typeface currentTypeface = element.TextRunProperties.Typeface;

		Apply(element, style, style.IsBold || style.IsItalic ? style.CreateTypeface(currentTypeface) : currentTypeface);
	}

	/// <summary>
	/// Applies the style to the visual line element, using the supplied typeface for the element when the style
	/// requests bold or italic text.
	/// </summary>
	/// <param name="element">The visual line element to apply the style to.</param>
	/// <param name="style">The style to apply.</param>
	/// <param name="typeface">
	/// The typeface to apply when the style requests bold or italic text, typically a value
	/// derived with <see cref="TextRunStyle.CreateTypeface(Typeface)"/> from the element's current typeface and cached
	/// by the caller.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="element"/> is <see langword="null"/>, <paramref name="typeface"/> is <see langword="null"/>
	/// where the binding's typeface type is a reference type.
	/// </exception>
	public static void Apply(VisualLineElement element, TextRunStyle style, Typeface typeface)
	{
		ArgumentNullException.ThrowIfNull(element);
#if !AVALONIA
		ArgumentNullException.ThrowIfNull(typeface);
#endif
		VisualLineElementTextRunProperties properties = element.TextRunProperties;

		if (style.Foreground is not null)
			properties.SetForegroundBrush(style.Foreground);

		if (style.IsBold || style.IsItalic)
			properties.SetTypeface(typeface);

		if (style.TextDecorations is { Count: > 0 })
			properties.SetTextDecorations(style.TextDecorations);
	}
}
