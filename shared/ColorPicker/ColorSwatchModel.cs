using System.ComponentModel;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using SwatchBrush = Avalonia.Media.IBrush;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
using SwatchBrush = System.Windows.Media.Brush;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>
/// What the template of a swatch reads: the color of one slot of a palette, its brush and the states that mark it.
/// </summary>
/// <remarks>
/// The grid creates one model for each slot and keeps the models while the palette stays the same, so a change
/// of the selected color, of the swatch that the keyboard is on or of the checkerboard behind a color with alpha raises
/// <see cref="INotifyPropertyChanged.PropertyChanged"/> and creates no model.
/// </remarks>
public sealed class ColorSwatchModel : INotifyPropertyChanged
{
	private bool _isSelected;
	private bool _isCurrent;

	internal ColorSwatchModel(int index, ArgbColor? color, CheckerboardSource? checkerboard = null)
	{
		Index = index;
		Color = color;

		Brush = Paint(color, checkerboard);
		Name = color?.ToHex(includeAlpha: color.Value.A != 255);
	}

	private PropertyChangedEventHandler? _propertyChanged;

	/// <summary>
	/// Raised after <see cref="IsSelected"/>, <see cref="IsCurrent"/> or <see cref="Brush"/> changed.
	/// </summary>
	event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
	{
		add => _propertyChanged += value;
		remove => _propertyChanged -= value;
	}

	/// <summary>The index of the slot in its palette.</summary>
	public int Index { get; }

	/// <summary>The color of the slot, or <see langword="null"/> for an empty slot.</summary>
	public ArgbColor? Color { get; }

	/// <summary>
	/// The brush that paints the swatch, or <see langword="null"/> for an empty slot; a color with alpha is drawn
	/// over a checkerboard.
	/// </summary>
	public SwatchBrush? Brush { get; private set; }

	/// <summary>
	/// The color as hexadecimal text, which names the swatch for a tooltip and a screen reader,
	/// or <see langword="null"/> for an empty slot.
	/// </summary>
	public string? Name { get; }

	/// <summary>Whether the slot has no color.</summary>
	public bool IsEmpty => Color is null;

	/// <summary>Whether the slot holds the color that the picker shows.</summary>
	public bool IsSelected
	{
		get => _isSelected;
		internal set => Set(ref _isSelected, value, nameof(IsSelected));
	}

	/// <summary>Whether the keyboard is on this swatch while the grid holds the focus.</summary>
	public bool IsCurrent
	{
		get => _isCurrent;
		internal set => Set(ref _isCurrent, value, nameof(IsCurrent));
	}

	internal void Repaint(CheckerboardSource checkerboard)
	{
		if (Color is not { A: not 255 })
			return;

		Brush = Paint(Color, checkerboard);
		_propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Brush)));
	}

	private static SwatchBrush? Paint(ArgbColor? color, CheckerboardSource? checkerboard) =>
		color is not { } value ? null : checkerboard?.Paint(value) ?? ColorPickerSeam.CreateBrush(value);

	private void Set(ref bool field, bool value, string name)
	{
		if (field == value)
			return;

		field = value;
		_propertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
	}
}
