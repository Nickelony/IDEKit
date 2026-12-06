using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

public sealed partial class ColorPicker : Control
{
	/// <summary>Identifies the <see cref="Color"/> dependency property.</summary>
	public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
		name: nameof(Color),
		propertyType: typeof(ArgbColor),
		ownerType: typeof(ColorPicker),

		typeMetadata: new FrameworkPropertyMetadata(
			defaultValue: ArgbColor.Black,
			flags: FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
			propertyChangedCallback: (sender, _) => ((ColorPicker)sender).HandleColorChanged()
		)
	);

	/// <summary>Identifies the <see cref="Intensity"/> dependency property.</summary>
	public static readonly DependencyProperty IntensityProperty = DependencyProperty.Register(
		name: nameof(Intensity),
		propertyType: typeof(double),
		ownerType: typeof(ColorPicker),

		typeMetadata: new FrameworkPropertyMetadata(
			defaultValue: 1.0,
			flags: FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
			propertyChangedCallback: (sender, _) => ((ColorPicker)sender).HandleColorChanged(),
			coerceValueCallback: (sender, value) => ClampIntensity((double)value, ((ColorPicker)sender).MaxIntensity)
		),

		validateValueCallback: value => IsAtLeastOne((double)value)
	);

	/// <summary>Identifies the <see cref="MaxIntensity"/> dependency property.</summary>
	public static readonly DependencyProperty MaxIntensityProperty = DependencyProperty.Register(
		name: nameof(MaxIntensity),
		propertyType: typeof(double),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(1.0, (sender, _) => ((ColorPicker)sender).HandleMaxIntensityChanged()),
		validateValueCallback: value => IsAtLeastOne((double)value)
	);

	/// <summary>Identifies the <see cref="IsAlphaEnabled"/> dependency property.</summary>
	public static readonly DependencyProperty IsAlphaEnabledProperty = DependencyProperty.Register(
		name: nameof(IsAlphaEnabled),
		propertyType: typeof(bool),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(true, (sender, _) => ((ColorPicker)sender).HandleIsAlphaEnabledChanged())
	);

	/// <summary>Identifies the <see cref="UpdateColorLive"/> dependency property.</summary>
	public static readonly DependencyProperty UpdateColorLiveProperty = DependencyProperty.Register(
		name: nameof(UpdateColorLive),
		propertyType: typeof(bool),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(false, (sender, _) => ((ColorPicker)sender).HandleUpdateColorLiveChanged())
	);

	/// <summary>Identifies the <see cref="IsExpanded"/> dependency property.</summary>
	public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
		name: nameof(IsExpanded),
		propertyType: typeof(bool),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault)
	);

	/// <summary>Identifies the <see cref="Palettes"/> dependency property.</summary>
	public static readonly DependencyProperty PalettesProperty = DependencyProperty.Register(
		name: nameof(Palettes),
		propertyType: typeof(IReadOnlyList<ColorPalette>),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(null)
	);

	/// <summary>Identifies the <see cref="MaxRecentColors"/> dependency property.</summary>
	public static readonly DependencyProperty MaxRecentColorsProperty = DependencyProperty.Register(
		name: nameof(MaxRecentColors),
		propertyType: typeof(int),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(12),
		validateValueCallback: value => (int)value > 0
	);

	/// <summary>Identifies the <see cref="Labels"/> dependency property.</summary>
	public static readonly DependencyProperty LabelsProperty = DependencyProperty.Register(
		name: nameof(Labels),
		propertyType: typeof(ColorPickerLabels),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(ColorPickerLabels.Default),
		validateValueCallback: value => value is not null
	);

	/// <summary>
	/// Identifies the <c>IsInvalid</c> attached property, which a template reads to show the error border of a field
	/// whose text is no value.
	/// </summary>
	public static readonly DependencyProperty IsInvalidProperty = DependencyProperty.RegisterAttached(
		name: "IsInvalid",
		propertyType: typeof(bool),
		ownerType: typeof(ColorPicker),
		defaultMetadata: new FrameworkPropertyMetadata(false)
	);

	private static readonly DependencyPropertyKey s_recentColorsPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(RecentColors),
		propertyType: typeof(ColorPalette),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(null)
	);

	private static readonly DependencyPropertyKey s_liveColorPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(LiveColor),
		propertyType: typeof(ArgbColor),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(ArgbColor.Black)
	);

	private static readonly DependencyPropertyKey s_liveIntensityPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(LiveIntensity),
		propertyType: typeof(double),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(1.0)
	);

	private static readonly DependencyPropertyKey s_hasIntensityPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasIntensity),
		propertyType: typeof(bool),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	private static readonly DependencyPropertyKey s_hasRecentColorsPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasRecentColors),
		propertyType: typeof(bool),
		ownerType: typeof(ColorPicker),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="RecentColors"/> dependency property.</summary>
	public static readonly DependencyProperty RecentColorsProperty = s_recentColorsPropertyKey.DependencyProperty;

	/// <summary>Identifies the <see cref="LiveColor"/> dependency property.</summary>
	public static readonly DependencyProperty LiveColorProperty = s_liveColorPropertyKey.DependencyProperty;

	/// <summary>Identifies the <see cref="LiveIntensity"/> dependency property.</summary>
	public static readonly DependencyProperty LiveIntensityProperty = s_liveIntensityPropertyKey.DependencyProperty;

	/// <summary>Identifies the <see cref="HasIntensity"/> dependency property.</summary>
	public static readonly DependencyProperty HasIntensityProperty = s_hasIntensityPropertyKey.DependencyProperty;

	/// <summary>Identifies the <see cref="HasRecentColors"/> dependency property.</summary>
	public static readonly DependencyProperty HasRecentColorsProperty = s_hasRecentColorsPropertyKey.DependencyProperty;

	static ColorPicker()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(ColorPicker), new FrameworkPropertyMetadata(typeof(ColorPicker)));
		IsTabStopProperty.OverrideMetadata(typeof(ColorPicker), new FrameworkPropertyMetadata(false));
	}

	/// <summary>Creates a picker that holds opaque black and has no palettes.</summary>
	public ColorPicker()
	{
		SetValue(s_recentColorsPropertyKey, new ColorPalette("Recent", []));
		AddHandler(ColorSwatchGrid.SwatchActionRequestedEvent, (EventHandler<SwatchActionRequestedEventArgs>)((_, e) => HandleSwatchActionRequested(e)));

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
		get => (ArgbColor)GetValue(ColorProperty);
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
		get => (double)GetValue(IntensityProperty);
		set => SetValue(IntensityProperty, value);
	}

	/// <summary>
	/// The largest intensity that the user can set; above <c>1</c> the picker shows the intensity parts,
	/// and the default of <c>1</c> hides them and keeps the intensity at <c>1</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is below <c>1</c> or not a finite number.</exception>
	public double MaxIntensity
	{
		get => (double)GetValue(MaxIntensityProperty);
		set => SetValue(MaxIntensityProperty, value);
	}

	/// <summary>Whether the color has an alpha channel; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// Without it the picker keeps the alpha opaque, formats the hex text as <c>#RRGGBB</c>, and the default template
	/// hides the alpha parts.
	/// </remarks>
	public bool IsAlphaEnabled
	{
		get => (bool)GetValue(IsAlphaEnabledProperty);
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
		get => (bool)GetValue(UpdateColorLiveProperty);
		set => SetValue(UpdateColorLiveProperty, value);
	}

	/// <summary>
	/// Whether the picker shows the square, the sliders and the numeric fields besides the compact parts;
	/// defaults to <see langword="false"/>.
	/// </summary>
	public bool IsExpanded
	{
		get => (bool)GetValue(IsExpandedProperty);
		set => SetValue(IsExpandedProperty, value);
	}

	/// <summary>
	/// The palettes that the picker shows below the recent colors, or <see langword="null"/> for none.
	/// </summary>
	public IReadOnlyList<ColorPalette>? Palettes
	{
		get => (IReadOnlyList<ColorPalette>?)GetValue(PalettesProperty);
		set => SetValue(PalettesProperty, value);
	}

	/// <summary>The number of recent colors that the picker keeps; defaults to <c>12</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is not positive.</exception>
	public int MaxRecentColors
	{
		get => (int)GetValue(MaxRecentColorsProperty);
		set => SetValue(MaxRecentColorsProperty, value);
	}

	/// <summary>The texts of the default template; defaults to <see cref="ColorPickerLabels.Default"/>.</summary>
	/// <exception cref="ArgumentException">The assigned value is <see langword="null"/>.</exception>
	public ColorPickerLabels Labels
	{
		get => (ColorPickerLabels)GetValue(LabelsProperty);
		set => SetValue(LabelsProperty, value);
	}

	/// <summary>
	/// The recent colors, newest first, which each commit updates; a host fills it from its settings and saves
	/// it from its change event.
	/// </summary>
	public ColorPalette RecentColors => (ColorPalette)GetValue(RecentColorsProperty);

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
		get => (double)GetValue(LiveIntensityProperty);
		private set => SetValue(s_liveIntensityPropertyKey, value);
	}

	/// <summary>Whether <see cref="MaxIntensity"/> is above <c>1</c>, so the intensity parts show.</summary>
	public bool HasIntensity => (bool)GetValue(HasIntensityProperty);

	/// <summary>
	/// Whether <see cref="RecentColors"/> has a slot, so its swatches show; a list that a host filled with empty slots
	/// counts.
	/// </summary>
	public bool HasRecentColors => (bool)GetValue(HasRecentColorsProperty);

	/// <summary>Returns whether the text of a field is no value of its channel.</summary>
	/// <param name="element">The field whose text is checked.</param>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	public static bool GetIsInvalid(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (bool)element.GetValue(IsInvalidProperty);
	}

	/// <summary>
	/// Sets whether the text of a field is no value of its channel, which the default template shows
	/// with the error border.
	/// </summary>
	/// <param name="element">The field.</param>
	/// <param name="value">Whether the text is no value.</param>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	public static void SetIsInvalid(DependencyObject element, bool value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(IsInvalidProperty, value);
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		AttachParts(GetTemplateChild);
	}

	/// <inheritdoc/>
	protected override void OnPreviewKeyDown(KeyEventArgs e)
	{
		base.OnPreviewKeyDown(e);

		if (HandleKeyInput(e.Key, Keyboard.Modifiers.HasFlag(ModifierKeys.Control), e.OriginalSource, Keyboard.Modifiers != ModifierKeys.None))
			e.Handled = true;
	}

	private static bool IsAtLeastOne(double value) => double.IsFinite(value) && value >= 1.0;

	private void SetLiveColor(ArgbColor value) => SetValue(s_liveColorPropertyKey, value);

	private void SetHasIntensity(bool value) => SetValue(s_hasIntensityPropertyKey, value);

	private void SetHasRecentColors(bool value) => SetValue(s_hasRecentColorsPropertyKey, value);
}
