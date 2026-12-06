using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

public sealed partial class ColorSwatchGrid : Control
{
	/// <summary>Identifies the <see cref="SwatchActionRequested"/> routed event, which bubbles from the grid.</summary>
	public static readonly RoutedEvent SwatchActionRequestedEvent = EventManager.RegisterRoutedEvent(
		name: nameof(SwatchActionRequested),
		routingStrategy: RoutingStrategy.Bubble,
		handlerType: typeof(EventHandler<SwatchActionRequestedEventArgs>),
		ownerType: typeof(ColorSwatchGrid)
	);

	/// <summary>Identifies the <see cref="Palette"/> dependency property.</summary>
	public static readonly DependencyProperty PaletteProperty = DependencyProperty.Register(
		name: nameof(Palette),
		propertyType: typeof(ColorPalette),
		ownerType: typeof(ColorSwatchGrid),

		typeMetadata: new FrameworkPropertyMetadata(
			defaultValue: null,

			propertyChangedCallback: (sender, e) =>
				((ColorSwatchGrid)sender).HandlePaletteChanged((ColorPalette?)e.OldValue, (ColorPalette?)e.NewValue)
		)
	);

	/// <summary>Identifies the <see cref="SelectedColor"/> dependency property.</summary>
	public static readonly DependencyProperty SelectedColorProperty = DependencyProperty.Register(
		name: nameof(SelectedColor),
		propertyType: typeof(ArgbColor?),
		ownerType: typeof(ColorSwatchGrid),
		typeMetadata: new FrameworkPropertyMetadata(null, (sender, _) => ((ColorSwatchGrid)sender).UpdateStates())
	);

	/// <summary>Identifies the <see cref="Columns"/> dependency property.</summary>
	public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
		name: nameof(Columns),
		propertyType: typeof(int),
		ownerType: typeof(ColorSwatchGrid),
		typeMetadata: new FrameworkPropertyMetadata(8),
		validateValueCallback: value => (int)value > 0
	);

	/// <summary>Identifies the <see cref="Labels"/> dependency property.</summary>
	public static readonly DependencyProperty LabelsProperty = DependencyProperty.Register(
		name: nameof(Labels),
		propertyType: typeof(ColorPickerLabels),
		ownerType: typeof(ColorSwatchGrid),
		typeMetadata: new FrameworkPropertyMetadata(ColorPickerLabels.Default),
		validateValueCallback: value => value is not null
	);

	private static readonly DependencyPropertyKey s_swatchesPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(Swatches),
		propertyType: typeof(IReadOnlyList<ColorSwatchModel>),
		ownerType: typeof(ColorSwatchGrid),
		typeMetadata: new FrameworkPropertyMetadata(Array.Empty<ColorSwatchModel>())
	);

	/// <summary>Identifies the <see cref="Swatches"/> dependency property.</summary>
	public static readonly DependencyProperty SwatchesProperty = s_swatchesPropertyKey.DependencyProperty;

	static ColorSwatchGrid()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(ColorSwatchGrid), new FrameworkPropertyMetadata(typeof(ColorSwatchGrid)));
		FocusableProperty.OverrideMetadata(typeof(ColorSwatchGrid), new FrameworkPropertyMetadata(true));
	}

	/// <summary>Creates a grid that shows no palette.</summary>
	public ColorSwatchGrid()
	{
		Loaded += (_, _) => HandleShown();
		Unloaded += (_, _) => HandleHidden();
	}

	/// <summary>
	/// Raised when the user chooses, commits, assigns or clears a swatch, and bubbles to the picker or the host
	/// above the grid.
	/// </summary>
	public event EventHandler<SwatchActionRequestedEventArgs> SwatchActionRequested
	{
		add => AddHandler(SwatchActionRequestedEvent, value);
		remove => RemoveHandler(SwatchActionRequestedEvent, value);
	}

	/// <summary>
	/// The palette that the grid shows, or <see langword="null"/> for an empty grid;
	/// defaults to <see langword="null"/>.
	/// </summary>
	public ColorPalette? Palette
	{
		get => (ColorPalette?)GetValue(PaletteProperty);
		set => SetValue(PaletteProperty, value);
	}

	/// <summary>
	/// The color that the picker shows, whose swatch the grid marks as selected, or <see langword="null"/> for none.
	/// </summary>
	public ArgbColor? SelectedColor
	{
		get => (ArgbColor?)GetValue(SelectedColorProperty);
		set => SetValue(SelectedColorProperty, value);
	}

	/// <summary>The number of swatches in a row, which the up and down keys move by; defaults to <c>8</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is not positive.</exception>
	public int Columns
	{
		get => (int)GetValue(ColumnsProperty);
		set => SetValue(ColumnsProperty, value);
	}

	/// <summary>
	/// The texts that name the grid and its empty swatches for a screen reader;
	/// defaults to <see cref="ColorPickerLabels.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	public ColorPickerLabels Labels
	{
		get => (ColorPickerLabels)GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
	}

	/// <summary>
	/// The swatches of <see cref="Palette"/>, one model for each slot, which the default template shows.
	/// </summary>
	public IReadOnlyList<ColorSwatchModel> Swatches => (IReadOnlyList<ColorSwatchModel>)GetValue(SwatchesProperty);

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		AttachParts(GetTemplateChild(ItemsPartName) as ItemsControl);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ColorSwatchGridAutomationPeer(this);

	/// <inheritdoc/>
	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		base.OnMouseLeftButtonDown(e);

		if (HandlePress(e.OriginalSource, e.ClickCount, Keyboard.Modifiers.HasFlag(ModifierKeys.Control)))
			e.Handled = true;
	}

	/// <inheritdoc/>
	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);

		if (HandleKey(e.Key, Keyboard.Modifiers.HasFlag(ModifierKeys.Control)))
			e.Handled = true;
	}

	/// <inheritdoc/>
	protected override void OnIsKeyboardFocusedChanged(DependencyPropertyChangedEventArgs e)
	{
		base.OnIsKeyboardFocusedChanged(e);
		HandleFocusChanged((bool)e.NewValue);
	}

	private void SetSwatches(IReadOnlyList<ColorSwatchModel> swatches) => SetValue(s_swatchesPropertyKey, swatches);
}
