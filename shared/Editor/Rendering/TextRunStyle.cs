#if AVALONIA
using Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
using FontStyles = Avalonia.Media.FontStyle;
using FontWeights = Avalonia.Media.FontWeight;

namespace Nickelony.CodeKit.Editor.Avalonia.Rendering;

#else
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using FontStyles = System.Windows.FontStyles;
using FontWeights = System.Windows.FontWeights;

namespace Nickelony.CodeKit.Editor.Wpf.Rendering;

#endif // AVALONIA

/// <summary>
/// Describes the resolved visual formatting of a text run: a foreground brush, bold and italic settings,
/// and text decorations.
/// </summary>
/// <param name="Foreground">The foreground brush to apply, when one is resolved.</param>
/// <param name="IsBold">
/// Whether the run is rendered bold. A disabled setting preserves the base typeface's weight.
/// </param>
/// <param name="IsItalic">
/// Whether the run is rendered italic. A disabled setting preserves the base typeface's style.
/// </param>
/// <param name="TextDecorations">The text decorations to apply, when any are resolved.</param>
/// <remarks>
/// Brushes and decoration collections are applied on every paint pass of a text view,
/// so styles that a resolver shares between calls should hold instances that are not mutated after they are created.
/// Use <see cref="TextRunStyleApplier"/> to apply the style to a visual line element. Equality uses the toolkit types'
/// own equality for <paramref name="Foreground"/> and <paramref name="TextDecorations"/>, so only styles that hold
/// the same brush and decoration instances are guaranteed to be equal. A later member arrives as an optional init-only
/// property beside the positional ones, so positional construction and deconstruction keep compiling.
/// </remarks>
public readonly record struct TextRunStyle(Brush? Foreground, bool IsBold, bool IsItalic, TextDecorationCollection? TextDecorations)
{
	/// <summary>A style that requests no formatting.</summary>
	public static TextRunStyle Empty { get; } = new(Foreground: null, IsBold: false, IsItalic: false, TextDecorations: null);

	/// <summary>
	/// Whether the style requests any formatting: it has a foreground brush, is bold, is italic, or carries a non-empty
	/// text decoration collection.
	/// </summary>
	/// <remarks>
	/// A <see langword="null"/> or empty decoration collection does not count as formatting, so a caller can skip
	/// applying an empty style.
	/// </remarks>
	public bool HasFormatting => Foreground is not null || IsBold || IsItalic || TextDecorations is { Count: > 0 };

	/// <summary>Creates a typeface by applying this style's bold and italic settings to a base typeface.</summary>
	/// <param name="baseTypeface">The base typeface to derive from.</param>
	/// <returns>The derived typeface.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="baseTypeface"/> is <see langword="null"/>, where the binding's typeface type
	/// is a reference type.
	/// </exception>
	/// <remarks>
	/// A disabled setting keeps the corresponding weight or style of the base typeface, and a style whose traits the
	/// base typeface already carries returns the base typeface itself, so a paint pass allocates nothing for it.
	/// </remarks>
	public Typeface CreateTypeface(Typeface baseTypeface)
	{
#if !AVALONIA
		ArgumentNullException.ThrowIfNull(baseTypeface);
#endif
		FontStyle fontStyle = IsItalic ? FontStyles.Italic : baseTypeface.Style;
		FontWeight fontWeight = IsBold ? FontWeights.Bold : baseTypeface.Weight;

		// Reapplying traits the base typeface already carries must not allocate a new typeface. The paint
		// path applies cached styles to many elements per pass, and a style whose traits already match the
		// base (for example bold text inside a bold base) would otherwise allocate per element.
		if (fontStyle == baseTypeface.Style && fontWeight == baseTypeface.Weight)
			return baseTypeface;

		return new Typeface(fontFamily: baseTypeface.FontFamily, style: fontStyle, weight: fontWeight, stretch: baseTypeface.Stretch);
	}
}
