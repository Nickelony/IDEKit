using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
using System.Windows.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>
/// Paints a color that can be translucent over the checkerboard that the theme describes, and tells its owner
/// when the theme changes it.
/// </summary>
/// <remarks>
/// The owner is the element of the tree whose resources, ancestors and application
/// resolve the keys of the checkerboard, which are <see cref="ColorPickerResourceKeys.ColorPickerCheckerboardBrush"/>,
/// <see cref="ColorPickerResourceKeys.ColorPickerCheckerboardAlternateBrush"/> and
/// <see cref="ColorPickerResourceKeys.ColorPickerCheckerboardSize"/>. An opaque color
/// has nothing to show through, so it is a solid brush. A key that a host sets to a brush that is no solid color reads
/// as the Light value, because the pattern needs two plain colors.
/// </remarks>
internal sealed class CheckerboardSource
{
	private const double DefaultCellSize = 8.0;

	private static readonly Brush s_fallbackFirstBrush = ColorPickerSeam.CreateBrush(new ArgbColor(A: 0xFF, R: 0xFF, G: 0xFF, B: 0xFF));
	private static readonly Brush s_fallbackSecondBrush = ColorPickerSeam.CreateBrush(new ArgbColor(A: 0xFF, R: 0xD0, G: 0xD0, B: 0xD0));

	private readonly ThemeResourceSource<Brush> _first;
	private readonly ThemeResourceSource<Brush> _second;

	private readonly ThemeResourceSource<double> _cellSize;

	/// <summary>Creates the checkerboard that an element resolves from its theme.</summary>
	/// <param name="owner">The element that resolves the keys.</param>
	internal CheckerboardSource(Element owner)
	{
		_first = new ThemeResourceSource<Brush>(owner, ColorPickerResourceKeys.ColorPickerCheckerboardBrush, s_fallbackFirstBrush);
		_second = new ThemeResourceSource<Brush>(owner, ColorPickerResourceKeys.ColorPickerCheckerboardAlternateBrush, s_fallbackSecondBrush);
		_cellSize = new ThemeResourceSource<double>(owner, ColorPickerResourceKeys.ColorPickerCheckerboardSize, DefaultCellSize);

		_first.Changed += HandleSourceChanged;
		_second.Changed += HandleSourceChanged;
		_cellSize.Changed += HandleSourceChanged;
	}

	/// <summary>Raised after the theme changed a color or the cell size, so the owner paints again.</summary>
	internal event EventHandler? Changed;

	/// <summary>The color of the first cell of each tile.</summary>
	internal ArgbColor First => ReadColor(_first.Value, s_fallbackFirstBrush);

	/// <summary>The color of the cells next to the first one.</summary>
	internal ArgbColor Second => ReadColor(_second.Value, s_fallbackSecondBrush);

	/// <summary>The edge of one cell, which is at least one pixel.</summary>
	internal double CellSize => Math.Max(1.0, _cellSize.Value);

	/// <summary>
	/// Creates the brush that paints a color: a solid brush when it is opaque, and the color
	/// over the checkerboard otherwise.
	/// </summary>
	/// <param name="color">The color.</param>
	internal Brush Paint(ArgbColor color) =>
		color.A == 255 ? ColorPickerSeam.CreateBrush(color) : ColorPickerSeam.CreateCheckerboard(First, Second, CellSize, over: color);

	/// <summary>
	/// Creates the brush that paints a brush over the checkerboard, for a surface of a known size such as the track
	/// of a slider.
	/// </summary>
	/// <param name="paint">The brush that may be translucent.</param>
	/// <param name="width">The width of the surface.</param>
	/// <param name="height">The height of the surface.</param>
	internal Brush PaintOver(Brush paint, double width, double height) =>
		ColorPickerSeam.CreateOverCheckerboard(paint, First, Second, CellSize, width, height);

	private static ArgbColor ReadColor(Brush? brush, Brush fallback) =>
		ColorPickerSeam.ReadColor(brush) ?? ColorPickerSeam.ReadColor(fallback) ?? default;

	private void HandleSourceChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
