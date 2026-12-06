using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

public sealed partial class ColorPicker : TemplatedControl
{
	/// <summary>Identifies the <see cref="Color"/> styled property.</summary>
	public static readonly StyledProperty<ArgbColor> ColorProperty = AvaloniaProperty.Register<ColorPicker, ArgbColor>(
		nameof(Color),
		ArgbColor.Black,
		defaultBindingMode: BindingMode.TwoWay
	);

	/// <summary>Identifies the <see cref="Intensity"/> styled property.</summary>
	public static readonly StyledProperty<double> IntensityProperty = AvaloniaProperty.Register<ColorPicker, double>(
		name: nameof(Intensity),
		defaultValue: 1.0,
		defaultBindingMode: BindingMode.TwoWay,
		validate: IsAtLeastOne,
		coerce: static (picker, value) => ClampIntensity(value, ((ColorPicker)picker).MaxIntensity)
	);

	/// <summary>Identifies the <see cref="MaxIntensity"/> styled property.</summary>
	public static readonly StyledProperty<double> MaxIntensityProperty = AvaloniaProperty.Register<ColorPicker, double>(
		nameof(MaxIntensity),
		1.0,
		validate: IsAtLeastOne
	);

	/// <summary>Identifies the <see cref="IsAlphaEnabled"/> styled property.</summary>
	public static readonly StyledProperty<bool> IsAlphaEnabledProperty = AvaloniaProperty.Register<ColorPicker, bool>(nameof(IsAlphaEnabled), true);

	/// <summary>Identifies the <see cref="UpdateColorLive"/> styled property.</summary>
	public static readonly StyledProperty<bool> UpdateColorLiveProperty = AvaloniaProperty.Register<ColorPicker, bool>(nameof(UpdateColorLive));

	/// <summary>Identifies the <see cref="IsExpanded"/> styled property.</summary>
	public static readonly StyledProperty<bool> IsExpandedProperty = AvaloniaProperty.Register<ColorPicker, bool>(
		nameof(IsExpanded),
		defaultBindingMode: BindingMode.TwoWay
	);

	/// <summary>Identifies the <see cref="Palettes"/> styled property.</summary>
	public static readonly StyledProperty<IReadOnlyList<ColorPalette>?> PalettesProperty = AvaloniaProperty.Register<
		ColorPicker,
		IReadOnlyList<ColorPalette>?
	>(nameof(Palettes));

	/// <summary>Identifies the <see cref="MaxRecentColors"/> styled property.</summary>
	public static readonly StyledProperty<int> MaxRecentColorsProperty = AvaloniaProperty.Register<ColorPicker, int>(
		nameof(MaxRecentColors),
		12,
		validate: value => value > 0
	);

	/// <summary>Identifies the <see cref="Labels"/> styled property.</summary>
	public static readonly StyledProperty<ColorPickerLabels> LabelsProperty = AvaloniaProperty.Register<ColorPicker, ColorPickerLabels>(
		nameof(Labels),
		ColorPickerLabels.Default,
		validate: value => value is not null
	);

	/// <summary>
	/// Identifies the <c>IsInvalid</c> attached property, which a template reads to show the error border of a field
	/// whose text is no value.
	/// </summary>
	public static readonly AttachedProperty<bool> IsInvalidProperty = AvaloniaProperty.RegisterAttached<ColorPicker, TextBox, bool>("IsInvalid");

	/// <summary>Identifies the <see cref="RecentColors"/> direct property.</summary>
	public static readonly DirectProperty<ColorPicker, ColorPalette> RecentColorsProperty = AvaloniaProperty.RegisterDirect<ColorPicker, ColorPalette>(
		nameof(RecentColors),
		picker => picker.RecentColors
	);

	/// <summary>Identifies the <see cref="LiveColor"/> direct property.</summary>
	public static readonly DirectProperty<ColorPicker, ArgbColor> LiveColorProperty = AvaloniaProperty.RegisterDirect<ColorPicker, ArgbColor>(
		nameof(LiveColor),
		picker => picker.LiveColor
	);

	/// <summary>Identifies the <see cref="LiveIntensity"/> direct property.</summary>
	public static readonly DirectProperty<ColorPicker, double> LiveIntensityProperty = AvaloniaProperty.RegisterDirect<ColorPicker, double>(
		nameof(LiveIntensity),
		picker => picker.LiveIntensity
	);

	/// <summary>Identifies the <see cref="HasIntensity"/> direct property.</summary>
	public static readonly DirectProperty<ColorPicker, bool> HasIntensityProperty = AvaloniaProperty.RegisterDirect<ColorPicker, bool>(
		nameof(HasIntensity),
		picker => picker.HasIntensity
	);

	/// <summary>Identifies the <see cref="HasRecentColors"/> direct property.</summary>
	public static readonly DirectProperty<ColorPicker, bool> HasRecentColorsProperty = AvaloniaProperty.RegisterDirect<ColorPicker, bool>(
		nameof(HasRecentColors),
		picker => picker.HasRecentColors
	);

	private ArgbColor _liveColor = ArgbColor.Black;
	private double _liveIntensity = 1.0;

	private bool _hasIntensity;
	private bool _hasRecentColors;

	static ColorPicker()
	{
		ColorProperty.Changed.AddClassHandler<ColorPicker>((picker, _) => picker.HandleColorChanged());
		IntensityProperty.Changed.AddClassHandler<ColorPicker>((picker, _) => picker.HandleColorChanged());
		MaxIntensityProperty.Changed.AddClassHandler<ColorPicker>((picker, _) => picker.HandleMaxIntensityChanged());

		IsAlphaEnabledProperty.Changed.AddClassHandler<ColorPicker>(
			(picker, _) =>
			{
				picker.PseudoClasses.Set(":alpha-enabled", picker.IsAlphaEnabled);
				picker.HandleIsAlphaEnabledChanged();
			}
		);

		UpdateColorLiveProperty.Changed.AddClassHandler<ColorPicker>((picker, _) => picker.HandleUpdateColorLiveChanged());
		IsExpandedProperty.Changed.AddClassHandler<ColorPicker>((picker, _) => picker.PseudoClasses.Set(":expanded", picker.IsExpanded));
		IsInvalidProperty.Changed.AddClassHandler<TextBox>((field, e) => field.Classes.Set("invalid", e.NewValue is true));
	}

	/// <summary>Creates a picker that holds opaque black and has no palettes.</summary>
	public ColorPicker()
	{
		RecentColors = new ColorPalette("Recent", []);

		PseudoClasses.Set(":alpha-enabled", true);

		AddHandler(ColorSwatchGrid.SwatchActionRequestedEvent, (_, e) => HandleSwatchActionRequested(e));

		AddHandler(
			KeyDownEvent,

			(_, e) =>
			{
				if (HandleKeyInput(e.Key, e.KeyModifiers.HasFlag(KeyModifiers.Control), e.Source, e.KeyModifiers != KeyModifiers.None))
					e.Handled = true;
			},

			RoutingStrategies.Tunnel
		);

		InitializeState();
	}

	/// <summary>The committed color, in the range of the picker; defaults to opaque black.</summary>
	/// <remarks>
	/// A host sets it to open the picker on a color. Only <see cref="Commit"/> changes
	/// it from the inside, unless <see cref="UpdateColorLive"/> makes it follow the live color, and an assignment of
	/// <see cref="Color"/> or <see cref="Intensity"/> resets <see cref="LiveColor"/> and <see cref="LiveIntensity"/> to the
	/// committed ones.
	/// </remarks>
	public ArgbColor Color
	{
		get => GetValue(ColorProperty);
		set => SetValue(ColorProperty, value);
	}

	/// <summary>
	/// The committed intensity, between <c>1</c> and <see cref="MaxIntensity"/>; defaults to <c>1</c>. Only
	/// <see cref="Commit"/> changes it from the inside, unless <see cref="UpdateColorLive"/> makes it follow the live
	/// intensity.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is below <c>1</c> or not a finite number.</exception>
	/// <remarks>
	/// A value above <see cref="MaxIntensity"/> reads as the maximum, and the assigned value is kept, so it reads
	/// as itself again when the maximum allows it, whichever of the two a host assigns first.
	/// </remarks>
	public double Intensity
	{
		get => GetValue(IntensityProperty);
		set => SetValue(IntensityProperty, value);
	}

	/// <summary>
	/// The largest intensity that the user can set; above <c>1</c> the picker shows the intensity parts,
	/// and the default of <c>1</c> hides them and keeps the intensity at <c>1</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is below <c>1</c> or not a finite number.</exception>
	public double MaxIntensity
	{
		get => GetValue(MaxIntensityProperty);
		set => SetValue(MaxIntensityProperty, value);
	}

	/// <summary>Whether the color has an alpha channel; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// Without it the picker keeps the alpha opaque, formats the hex text as <c>#RRGGBB</c>, and the default template
	/// hides the alpha parts.
	/// </remarks>
	public bool IsAlphaEnabled
	{
		get => GetValue(IsAlphaEnabledProperty);
		set => SetValue(IsAlphaEnabledProperty, value);
	}

	/// <summary>
	/// Whether <see cref="Color"/> and <see cref="Intensity"/> follow the live color at once, instead of changing only at
	/// <see cref="Commit"/>; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host that binds <see cref="Color"/> two-way sees each step of a drag, a key or a field, and <see cref="LiveColorChanged"/>
	/// is raised after <see cref="Color"/> followed. The first live change of an edit remembers the committed color and
	/// intensity, and <see cref="Cancel"/> gives them back; <see cref="Commit"/> keeps the live color and ends the edit.
	/// </para>
	/// <para>
	/// A host that assigns <see cref="Color"/> or <see cref="Intensity"/> ends the edit and sets the color that a cancel gives
	/// back, and turning the property off ends the following and leaves the color as it stands. Turning it on while the
	/// live color differs from <see cref="Color"/> makes <see cref="Color"/> take the live color.
	/// </para>
	/// </remarks>
	public bool UpdateColorLive
	{
		get => GetValue(UpdateColorLiveProperty);
		set => SetValue(UpdateColorLiveProperty, value);
	}

	/// <summary>
	/// Whether the picker shows the square, the sliders and the numeric fields besides the compact parts;
	/// defaults to <see langword="false"/>.
	/// </summary>
	public bool IsExpanded
	{
		get => GetValue(IsExpandedProperty);
		set => SetValue(IsExpandedProperty, value);
	}

	/// <summary>
	/// The palettes that the picker shows below the recent colors, or <see langword="null"/> for none.
	/// </summary>
	public IReadOnlyList<ColorPalette>? Palettes
	{
		get => GetValue(PalettesProperty);
		set => SetValue(PalettesProperty, value);
	}

	/// <summary>The number of recent colors that the picker keeps; defaults to <c>12</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is not positive.</exception>
	public int MaxRecentColors
	{
		get => GetValue(MaxRecentColorsProperty);
		set => SetValue(MaxRecentColorsProperty, value);
	}

	/// <summary>The texts of the default template; defaults to <see cref="ColorPickerLabels.Default"/>.</summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	public ColorPickerLabels Labels
	{
		get => GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
	}

	/// <summary>
	/// The recent colors, newest first, which each commit updates; a host fills it from its settings and saves
	/// it from its change event.
	/// </summary>
	public ColorPalette RecentColors { get; }

	/// <summary>
	/// The intensity that the parts edit, which becomes <see cref="Intensity"/> at <see cref="Commit"/>, or at once while
	/// <see cref="UpdateColorLive"/> is set.
	/// </summary>
	/// <remarks>
	/// A binding can read it, as it can read <see cref="LiveColor"/>; it is read-only, and it follows the parts, a key and
	/// a change of <see cref="Intensity"/> or <see cref="MaxIntensity"/>.
	/// </remarks>
	public double LiveIntensity
	{
		get => _liveIntensity;
		private set => SetAndRaise(LiveIntensityProperty, ref _liveIntensity, value);
	}

	/// <summary>Whether <see cref="MaxIntensity"/> is above <c>1</c>, so the intensity parts show.</summary>
	public bool HasIntensity => _hasIntensity;

	/// <summary>
	/// Whether <see cref="RecentColors"/> has a slot, so its swatches show; a list that a host filled with empty slots
	/// counts.
	/// </summary>
	public bool HasRecentColors => _hasRecentColors;

	/// <summary>Returns whether the text of a field is no value of its channel.</summary>
	/// <param name="element">The field whose text is checked.</param>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	public static bool GetIsInvalid(TextBox element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(IsInvalidProperty);
	}

	/// <summary>
	/// Sets whether the text of a field is no value of its channel, which the default template shows
	/// with the error border.
	/// </summary>
	/// <param name="element">The field.</param>
	/// <param name="value">Whether the text is no value.</param>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	public static void SetIsInvalid(TextBox element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(IsInvalidProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);
		AttachParts(e.NameScope.Find);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, ColorPickerResourceKeys.ThemeUri);
	}

	private static bool IsAtLeastOne(double value) => double.IsFinite(value) && value >= 1.0;

	private void SetLiveColor(ArgbColor value) => SetAndRaise(LiveColorProperty, ref _liveColor, value);

	private void SetHasIntensity(bool value)
	{
		SetAndRaise(HasIntensityProperty, ref _hasIntensity, value);
		PseudoClasses.Set(":has-intensity", value);
	}

	private void SetHasRecentColors(bool value)
	{
		SetAndRaise(HasRecentColorsProperty, ref _hasRecentColors, value);
		PseudoClasses.Set(":has-recent-colors", value);
	}
}
