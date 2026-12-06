using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

public sealed partial class ColorSwatchGrid : TemplatedControl
{
	/// <summary>Identifies the <see cref="SwatchActionRequested"/> routed event, which bubbles from the grid.</summary>
	public static readonly RoutedEvent<SwatchActionRequestedEventArgs> SwatchActionRequestedEvent = RoutedEvent.Register<ColorSwatchGrid, SwatchActionRequestedEventArgs>(
		nameof(SwatchActionRequested),
		RoutingStrategies.Bubble
	);

	/// <summary>Identifies the <see cref="Palette"/> styled property.</summary>
	public static readonly StyledProperty<ColorPalette?> PaletteProperty = AvaloniaProperty.Register<ColorSwatchGrid, ColorPalette?>(nameof(Palette));

	/// <summary>Identifies the <see cref="SelectedColor"/> styled property.</summary>
	public static readonly StyledProperty<ArgbColor?> SelectedColorProperty = AvaloniaProperty.Register<ColorSwatchGrid, ArgbColor?>(
		nameof(SelectedColor)
	);

	/// <summary>Identifies the <see cref="Columns"/> styled property.</summary>
	public static readonly StyledProperty<int> ColumnsProperty = AvaloniaProperty.Register<ColorSwatchGrid, int>(
		nameof(Columns),
		8,
		validate: value => value > 0
	);

	/// <summary>Identifies the <see cref="Labels"/> styled property.</summary>
	public static readonly StyledProperty<ColorPickerLabels> LabelsProperty = AvaloniaProperty.Register<ColorSwatchGrid, ColorPickerLabels>(
		nameof(Labels),
		ColorPickerLabels.Default,
		validate: value => value is not null
	);

	/// <summary>Identifies the <see cref="Swatches"/> direct property.</summary>
	public static readonly DirectProperty<ColorSwatchGrid, IReadOnlyList<ColorSwatchModel>> SwatchesProperty = AvaloniaProperty.RegisterDirect<
		ColorSwatchGrid,
		IReadOnlyList<ColorSwatchModel>
	>(nameof(Swatches), grid => grid.Swatches);

	private IReadOnlyList<ColorSwatchModel> _swatches = [];

	static ColorSwatchGrid()
	{
		FocusableProperty.OverrideDefaultValue<ColorSwatchGrid>(true);

		PaletteProperty.Changed.AddClassHandler<ColorSwatchGrid>(
			(grid, e) => grid.HandlePaletteChanged((ColorPalette?)e.OldValue, (ColorPalette?)e.NewValue)
		);

		SelectedColorProperty.Changed.AddClassHandler<ColorSwatchGrid>((grid, _) => grid.UpdateStates());
	}

	/// <summary>Creates a grid that shows no palette.</summary>
	public ColorSwatchGrid()
	{
		GotFocus += (_, _) => HandleFocusChanged(true);
		LostFocus += (_, _) => HandleFocusChanged(false);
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
		get => GetValue(PaletteProperty);
		set => SetValue(PaletteProperty, value);
	}

	/// <summary>
	/// The color that the picker shows, whose swatch the grid marks as selected, or <see langword="null"/> for none.
	/// </summary>
	public ArgbColor? SelectedColor
	{
		get => GetValue(SelectedColorProperty);
		set => SetValue(SelectedColorProperty, value);
	}

	/// <summary>The number of swatches in a row, which the up and down keys move by; defaults to <c>8</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is not positive.</exception>
	public int Columns
	{
		get => GetValue(ColumnsProperty);
		set => SetValue(ColumnsProperty, value);
	}

	/// <summary>
	/// The texts that name the grid and its empty swatches for a screen reader;
	/// defaults to <see cref="ColorPickerLabels.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	public ColorPickerLabels Labels
	{
		get => GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
	}

	/// <summary>
	/// The swatches of <see cref="Palette"/>, one model for each slot, which the default template shows.
	/// </summary>
	public IReadOnlyList<ColorSwatchModel> Swatches => _swatches;

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);
		AttachParts(e.NameScope.Find<ItemsControl>(ItemsPartName));
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, ColorPickerResourceKeys.ThemeUri);
		HandleShown();
	}

	/// <inheritdoc/>
	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnDetachedFromVisualTree(e);
		HandleHidden();
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ColorSwatchGridAutomationPeer(this);

	/// <inheritdoc/>
	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		base.OnPointerPressed(e);

		if (
			e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
			&& HandlePress(e.Source, e.ClickCount, e.KeyModifiers.HasFlag(KeyModifiers.Control))
		)
		{
			e.Handled = true;
		}
	}

	/// <inheritdoc/>
	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);

		if (HandleKey(e.Key, e.KeyModifiers.HasFlag(KeyModifiers.Control)))
			e.Handled = true;
	}

	private void SetSwatches(IReadOnlyList<ColorSwatchModel> swatches) => SetAndRaise(SwatchesProperty, ref _swatches, swatches);
}
