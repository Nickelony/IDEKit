#if AVALONIA
using ResourceKey = string;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the color picker theme, and the addresses of the theme files.</summary>
/// <remarks>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property
/// is named exactly as its key string. A theme file and the code both refer to a key through this class,
/// so a host overrides one without spelling it. Every key is a brush except <see cref="ColorPickerCheckerboardSize"/>,
/// which is a <see cref="double"/>.
/// </remarks>
public static class ColorPickerResourceKeys
{
	/// <summary>The border of the saturation and value square.</summary>
	public static ResourceKey ColorSquareBorderBrush { get; } = Create(typeof(ColorSquare), nameof(ColorSquareBorderBrush));

	/// <summary>The border of the square while it holds the keyboard focus.</summary>
	public static ResourceKey ColorSquareBorderBrushFocused { get; } = Create(typeof(ColorSquare), nameof(ColorSquareBorderBrushFocused));

	/// <summary>The outer ring of the thumb of the square, which keeps the thumb visible on a light color.</summary>
	public static ResourceKey ColorSquareThumbOuterBorderBrush { get; } = Create(typeof(ColorSquare), nameof(ColorSquareThumbOuterBorderBrush));

	/// <summary>The inner ring of the thumb of the square, which keeps the thumb visible on a dark color.</summary>
	public static ResourceKey ColorSquareThumbInnerBorderBrush { get; } = Create(typeof(ColorSquare), nameof(ColorSquareThumbInnerBorderBrush));

	/// <summary>The border of the channel slider.</summary>
	public static ResourceKey ColorSliderBorderBrush { get; } = Create(typeof(ColorSlider), nameof(ColorSliderBorderBrush));

	/// <summary>The border of the channel slider while it holds the keyboard focus.</summary>
	public static ResourceKey ColorSliderBorderBrushFocused { get; } = Create(typeof(ColorSlider), nameof(ColorSliderBorderBrushFocused));

	/// <summary>The fill of the thumb of the channel slider.</summary>
	public static ResourceKey ColorSliderThumbBackground { get; } = Create(typeof(ColorSlider), nameof(ColorSliderThumbBackground));

	/// <summary>The border of the thumb of the channel slider.</summary>
	public static ResourceKey ColorSliderThumbBorderBrush { get; } = Create(typeof(ColorSlider), nameof(ColorSliderThumbBorderBrush));

	/// <summary>The border of a swatch that holds a color.</summary>
	public static ResourceKey ColorSwatchGridSwatchBorderBrush { get; } = Create(typeof(ColorSwatchGrid), nameof(ColorSwatchGridSwatchBorderBrush));

	/// <summary>The border of the swatch whose color is the one the picker shows.</summary>
	public static ResourceKey ColorSwatchGridSwatchBorderBrushSelected { get; } =
		Create(typeof(ColorSwatchGrid), nameof(ColorSwatchGridSwatchBorderBrushSelected));

	/// <summary>The border of the swatch that the keyboard is on, while the grid holds the keyboard focus.</summary>
	public static ResourceKey ColorSwatchGridSwatchBorderBrushCurrent { get; } =
		Create(typeof(ColorSwatchGrid), nameof(ColorSwatchGridSwatchBorderBrushCurrent));

	/// <summary>The fill of a slot that holds no color.</summary>
	public static ResourceKey ColorSwatchGridSwatchEmptyBackground { get; } =
		Create(typeof(ColorSwatchGrid), nameof(ColorSwatchGridSwatchEmptyBackground));

	/// <summary>The border of a slot that holds no color.</summary>
	public static ResourceKey ColorSwatchGridSwatchEmptyBorderBrush { get; } =
		Create(typeof(ColorSwatchGrid), nameof(ColorSwatchGridSwatchEmptyBorderBrush));

	/// <summary>The background of the picker.</summary>
	public static ResourceKey ColorPickerBackground { get; } = Create(typeof(ColorPicker), nameof(ColorPickerBackground));

	/// <summary>The text color of the picker.</summary>
	public static ResourceKey ColorPickerForeground { get; } = Create(typeof(ColorPicker), nameof(ColorPickerForeground));

	/// <summary>The border of the picker.</summary>
	public static ResourceKey ColorPickerBorderBrush { get; } = Create(typeof(ColorPicker), nameof(ColorPickerBorderBrush));

	/// <summary>The text color of the captions of the fields and of the palettes.</summary>
	public static ResourceKey ColorPickerCaptionForeground { get; } = Create(typeof(ColorPicker), nameof(ColorPickerCaptionForeground));

	/// <summary>The border of the swatches that show the opening and the live color.</summary>
	public static ResourceKey ColorPickerPreviewBorderBrush { get; } = Create(typeof(ColorPicker), nameof(ColorPickerPreviewBorderBrush));

	/// <summary>The background of the hex and numeric fields.</summary>
	public static ResourceKey ColorPickerFieldBackground { get; } = Create(typeof(ColorPicker), nameof(ColorPickerFieldBackground));

	/// <summary>The text color of the hex and numeric fields.</summary>
	public static ResourceKey ColorPickerFieldForeground { get; } = Create(typeof(ColorPicker), nameof(ColorPickerFieldForeground));

	/// <summary>The border of the hex and numeric fields.</summary>
	public static ResourceKey ColorPickerFieldBorderBrush { get; } = Create(typeof(ColorPicker), nameof(ColorPickerFieldBorderBrush));

	/// <summary>The border of a field whose text is no value of its channel.</summary>
	public static ResourceKey ColorPickerFieldBorderBrushError { get; } = Create(typeof(ColorPicker), nameof(ColorPickerFieldBorderBrushError));

	/// <summary>
	/// The color of the first cell of the checkerboard that every color with alpha is drawn over, at the top left
	/// of each tile.
	/// </summary>
	public static ResourceKey ColorPickerCheckerboardBrush { get; } = Create(typeof(ColorPicker), nameof(ColorPickerCheckerboardBrush));

	/// <summary>
	/// The color of the cells next to the first one in the checkerboard that every color with alpha is drawn over.
	/// </summary>
	public static ResourceKey ColorPickerCheckerboardAlternateBrush { get; } =
		Create(typeof(ColorPicker), nameof(ColorPickerCheckerboardAlternateBrush));

	/// <summary>
	/// The edge of one cell of the checkerboard in device-independent pixels;
	/// a <see cref="double"/> that is the same in every variant.
	/// </summary>
	public static ResourceKey ColorPickerCheckerboardSize { get; } = Create(typeof(ColorPicker), nameof(ColorPickerCheckerboardSize));

	/// <summary>The fill of the swatch button around its swatch.</summary>
	public static ResourceKey ColorPickerButtonBackground { get; } = Create(typeof(ColorPickerButton), nameof(ColorPickerButtonBackground));

	/// <summary>The border of the swatch button.</summary>
	public static ResourceKey ColorPickerButtonBorderBrush { get; } = Create(typeof(ColorPickerButton), nameof(ColorPickerButtonBorderBrush));

	/// <summary>The border of the swatch button while the pointer is over it.</summary>
	public static ResourceKey ColorPickerButtonBorderBrushHover { get; } =
		Create(typeof(ColorPickerButton), nameof(ColorPickerButtonBorderBrushHover));

	/// <summary>The border of the swatch button while it is pressed.</summary>
	public static ResourceKey ColorPickerButtonBorderBrushPressed { get; } =
		Create(typeof(ColorPickerButton), nameof(ColorPickerButtonBorderBrushPressed));

	/// <summary>The border of the swatch button while it holds the keyboard focus.</summary>
	public static ResourceKey ColorPickerButtonBorderBrushFocused { get; } =
		Create(typeof(ColorPickerButton), nameof(ColorPickerButtonBorderBrushFocused));

	/// <summary>The border of the swatch button while it is disabled.</summary>
	public static ResourceKey ColorPickerButtonBorderBrushDisabled { get; } =
		Create(typeof(ColorPickerButton), nameof(ColorPickerButtonBorderBrushDisabled));

#if AVALONIA
	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.Toolkit.ColorPicker.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.Toolkit.ColorPicker.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.Toolkit.ColorPicker.Wpf;component/Themes/Dark.xaml");
#endif // AVALONIA

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself.
	private static ResourceKey Create(Type owner, string id)
	{
		if (!id.StartsWith(owner.Name, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{owner.Name}'.", nameof(id));

#if AVALONIA
		return id;
#else
		return new ComponentResourceKey(owner, id);
#endif // AVALONIA
	}
}
