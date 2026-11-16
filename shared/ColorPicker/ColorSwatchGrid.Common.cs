using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.Theming.Wpf;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>
/// A lookless grid of the swatches of a <see cref="ColorPalette"/> that reports a click or a key on a swatch
/// as a gesture.
/// </summary>
/// <remarks>
/// <para>
/// The default template names one part, <c>PART_Items</c> (an items control),
/// whose items are the <see cref="ColorSwatchModel"/> of each slot; the default item template draws
/// a swatch from the model and the keys of <see cref="ColorPickerResourceKeys"/>. A template that lacks the part logs
/// one warning for the type.
/// </para>
/// <para>
/// A click chooses a swatch,
/// a double click commits it and Ctrl and a click assigns the live color to the slot. With the focus, the arrow keys,
/// Home and End move the swatch that the keyboard is on, Space chooses it, Enter commits it, Ctrl and Enter
/// assign to it and Delete empties it. The grid raises <see cref="SwatchInvokedEvent"/> for each gesture
/// and changes nothing itself: a picker above it turns the gesture into a color, and the slot of a palette changes
/// only when the palette is editable.
/// </para>
/// </remarks>
public sealed partial class ColorSwatchGrid
{
	internal const string ItemsPartName = "PART_Items";

	/// <summary>The name that a screen reader reads for the grid when the host sets none.</summary>
	internal const string AutomationName = "Color swatches";

	/// <summary>The name that a screen reader reads for a swatch whose slot holds no color.</summary>
	internal const string EmptySwatchName = "Empty";

	private CheckerboardSource? _checkerboard;
	private ColorPalette? _observedPalette;
	private ColorSwatchModel[] _models = [];
	private bool _hasFocus;

	private CheckerboardSource GetCheckerboard()
	{
		if (_checkerboard is null)
		{
			_checkerboard = new CheckerboardSource(this);
			_checkerboard.Changed += HandleCheckerboardChanged;
		}

		return _checkerboard;
	}

	// The swatches that hold a color with alpha show the checkerboard that the theme gave.
	private void HandleCheckerboardChanged(object? sender, EventArgs e)
	{
		foreach (ColorSwatchModel model in _models)
			model.Repaint(GetCheckerboard());
	}

	/// <summary>
	/// The items control that shows the swatches, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal ItemsControl? ItemsPart { get; private set; }

	/// <summary>The index of the swatch that the keyboard is on.</summary>
	internal int CursorIndex { get; private set; }

	/// <summary>The models of the swatches, one for each slot of the palette.</summary>
	internal IReadOnlyList<ColorSwatchModel> Models => _models;

	/// <summary>Raised after the grid replaced its models, which happens when the palette or a slot changes.</summary>
	internal event EventHandler? ModelsChanged;

	/// <summary>Raised after the selected swatch or the swatch that the keyboard is on changed.</summary>
	internal event EventHandler? StatesChanged;

	/// <summary>Moves the keyboard to a swatch and chooses it, as a click does.</summary>
	/// <param name="index">The index of the swatch.</param>
	internal void ChooseAt(int index)
	{
		if (index < 0 || index >= _models.Length)
			return;

		MoveTo(index);
		Raise(index, ColorSwatchActionKind.Choose);
	}

	/// <summary>Moves the keyboard to a swatch and commits it, as a double click does.</summary>
	/// <param name="index">The index of the swatch.</param>
	internal void CommitAt(int index)
	{
		if (index < 0 || index >= _models.Length)
			return;

		MoveTo(index);
		Raise(index, ColorSwatchActionKind.Commit);
	}

	/// <summary>Moves the keyboard to a swatch and gives the grid the focus.</summary>
	/// <param name="index">The index of the swatch.</param>
	internal void FocusAt(int index)
	{
		if (index < 0 || index >= _models.Length)
			return;

		MoveTo(index);
		_ = Focus();
	}

	private void AttachParts(ItemsControl? items)
	{
		ItemsPart = items;

		if (items is null)
			MissingTemplateReporter.ReportMissingPart(this, ItemsPartName);
	}

	private void HandlePaletteChanged(ColorPalette? oldPalette, ColorPalette? newPalette)
	{
		if (oldPalette is not null)
			oldPalette.Changed -= HandleSlotsChanged;

		_observedPalette = newPalette;

		if (newPalette is not null)
			newPalette.Changed += HandleSlotsChanged;

		Rebuild();
	}

	private void HandleSlotsChanged(object? sender, EventArgs e) => Rebuild();

	private void Rebuild()
	{
		IReadOnlyList<ArgbColor?> slots = _observedPalette?.Slots ?? [];

		_models = [.. slots.Select((color, index) => new ColorSwatchModel(index, color, GetCheckerboard()))];
		CursorIndex = _models.Length == 0 ? 0 : Math.Clamp(CursorIndex, 0, _models.Length - 1);

		UpdateStates();
		SetSwatches(_models);

		ModelsChanged?.Invoke(this, EventArgs.Empty);
	}

	// A swatch is selected when it holds the color that the picker shows, and the first of equal colors is the one that shows it.
	private void UpdateStates()
	{
		int selected = -1;

		if (SelectedColor is { } color)
			selected = Array.FindIndex(_models, model => model.Color == color);

		foreach (ColorSwatchModel model in _models)
		{
			model.IsSelected = model.Index == selected;
			model.IsCurrent = _hasFocus && model.Index == CursorIndex;
		}

		StatesChanged?.Invoke(this, EventArgs.Empty);
	}

	internal void HandleFocusChanged(bool hasFocus)
	{
		_hasFocus = hasFocus;
		UpdateStates();
	}

	/// <summary>Treats a press on an element of the grid as the gesture of the swatch that holds the element.</summary>
	/// <param name="source">The element that the pointer pressed.</param>
	/// <param name="clickCount">The number of presses in a row, where 2 is a double click.</param>
	/// <param name="isControlHeld">Whether Ctrl was held.</param>
	/// <returns><see langword="true"/> when a swatch was pressed, so the event is handled.</returns>
	internal bool HandlePress(object? source, int clickCount, bool isControlHeld)
	{
		if (ColorPickerSeam.FindSwatch(source) is not { } model || _observedPalette is null)
			return false;

		CursorIndex = model.Index;

		Focus();
		UpdateStates();

		Raise(
			model.Index,

			isControlHeld ? ColorSwatchActionKind.Assign
				: clickCount >= 2 ? ColorSwatchActionKind.Commit
				: ColorSwatchActionKind.Choose
		);

		return true;
	}

	/// <summary>Treats a key as a move of the swatch that the keyboard is on, or as a gesture on it.</summary>
	/// <param name="key">The key that was pressed.</param>
	/// <param name="isControlHeld">Whether Ctrl was held.</param>
	/// <returns><see langword="true"/> when the grid took the key, so the event is handled.</returns>
	internal bool HandleKey(Key key, bool isControlHeld)
	{
		if (_models.Length == 0)
			return false;

		int columns = Math.Max(1, Columns);

		switch (key)
		{
			case Key.Left:
				MoveTo(CursorIndex - 1);
				return true;

			case Key.Right:
				MoveTo(CursorIndex + 1);
				return true;

			case Key.Up:
				MoveTo(CursorIndex - columns);
				return true;

			case Key.Down:
				MoveTo(CursorIndex + columns);
				return true;

			case Key.Home:
				MoveTo(0);
				return true;

			case Key.End:
				MoveTo(_models.Length - 1);
				return true;

			case Key.Space:
				Raise(CursorIndex, ColorSwatchActionKind.Choose);
				return true;

			case Key.Enter:
				Raise(CursorIndex, isControlHeld ? ColorSwatchActionKind.Assign : ColorSwatchActionKind.Commit);
				return true;

			case Key.Delete:
				Raise(CursorIndex, ColorSwatchActionKind.Clear);
				return true;

			default:
				return false;
		}
	}

	/// <summary>
	/// Raises the gesture that chooses the swatch the keyboard is on, so a picker takes the color before it commits.
	/// </summary>
	internal void ChooseCurrent() => Raise(CursorIndex, ColorSwatchActionKind.Choose);

	private void MoveTo(int index)
	{
		CursorIndex = Math.Clamp(index, 0, _models.Length - 1);
		UpdateStates();
	}

	private void Raise(int index, ColorSwatchActionKind action)
	{
		if (_observedPalette is null || index < 0 || index >= _observedPalette.Slots.Count)
			return;

		RaiseEvent(new SwatchInvokedEventArgs(routedEvent: SwatchInvokedEvent, source: this, palette: _observedPalette, index, action));
	}
}
