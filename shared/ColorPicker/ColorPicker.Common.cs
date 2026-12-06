using System.Globalization;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>
/// A lookless picker that holds a committed color and a live one, and composes the parts that edit and show them.
/// </summary>
/// <remarks>
/// <para>
/// The default template names these parts,
/// and a template that lacks one loses its behavior and never throws: <c>PART_Square</c> (a <see cref="ColorSquare"/>),
/// <c>PART_HueSlider</c> and <c>PART_AlphaSlider</c> (a <see cref="ColorSlider"/>),
/// <c>PART_IntensitySlider</c> (a slider), <c>PART_HexField</c>, <c>PART_RedField</c>,
/// <c>PART_GreenField</c>, <c>PART_BlueField</c>, <c>PART_AlphaField</c> and <c>PART_IntensityField</c> (text boxes),
/// <c>PART_Recent</c> (a <see cref="ColorSwatchGrid"/>), <c>PART_Palettes</c> (an items control
/// whose items are the <see cref="Palettes"/>), <c>PART_Current</c> and <c>PART_Opening</c> (borders that show the live
/// and the committed color) and <c>PART_Accept</c> and <c>PART_Cancel</c> (buttons).
/// </para>
/// <para>
/// The states are properties: WPF templates trigger on <see cref="IsExpanded"/>, <see cref="IsAlphaEnabled"/>,
/// <see cref="HasIntensity"/> and <see cref="HasRecentColors"/>, and Avalonia themes select
/// the pseudo-classes <c>:expanded</c>, <c>:alpha-enabled</c>, <c>:has-intensity</c> and <c>:has-recent-colors</c>.
/// </para>
/// <para>
/// A part changes <see cref="LiveColor"/>
/// and nothing else, unless <see cref="UpdateColorLive"/> makes <see cref="Color"/> follow it, and
/// <see cref="Commit"/> and <see cref="Cancel"/> are the only ways to end an edit.
/// The channel fields step with the arrow keys and the Page keys, and the one that has the focus steps with the mouse wheel.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ColorPickerGuide.md">guide</see> describes
/// the gestures.
/// </para>
/// </remarks>
public sealed partial class ColorPicker
{
	internal const string SquarePartName = "PART_Square";
	internal const string HueSliderPartName = "PART_HueSlider";
	internal const string AlphaSliderPartName = "PART_AlphaSlider";
	internal const string IntensitySliderPartName = "PART_IntensitySlider";
	internal const string HexFieldPartName = "PART_HexField";
	internal const string RedFieldPartName = "PART_RedField";
	internal const string GreenFieldPartName = "PART_GreenField";
	internal const string BlueFieldPartName = "PART_BlueField";
	internal const string AlphaFieldPartName = "PART_AlphaField";
	internal const string IntensityFieldPartName = "PART_IntensityField";
	internal const string RecentPartName = "PART_Recent";
	internal const string PalettesPartName = "PART_Palettes";
	internal const string CurrentPartName = "PART_Current";
	internal const string OpeningPartName = "PART_Opening";
	internal const string AcceptPartName = "PART_Accept";
	internal const string CancelPartName = "PART_Cancel";

	// The steps of a channel field: the arrow keys and a notch of the wheel move a channel by the small step, and the Page keys by the large one.
	internal const int ChannelStep = 1;
	internal const int ChannelPageStep = 16;
	internal const double IntensityStep = 1.0;
	internal const double IntensityPageStep = 10.0;

	private readonly List<IDisposable> _partSubscriptions = [];
	private readonly Dictionary<TextBox, string> _shownTexts = [];

	private CheckerboardSource? _checkerboard;
	private HsvColor _live = new(Hue: 0.0, Saturation: 0.0, Value: 0.0);

	private bool _isRefreshing;
	private bool _isCommitting;
	private bool _isFollowing;

	// The committed color and intensity from before the edit that Color follows, which a cancel gives back.
	private bool _hasEditStart;
	private ArgbColor _editStartColor;
	private double _editStartIntensity;

	// The part of a notch of the wheel that has not made a step yet, and the field that it was turned over.
	private double _wheelRemainder;
	private TextBox? _wheelField;

	/// <summary>
	/// Raised after the live color or the live intensity changed, by any part, a key or a swatch, but not by a change
	/// of <see cref="Color"/> that a host made; while <see cref="UpdateColorLive"/> is set, <see cref="Color"/> has
	/// followed the change when the event is raised.
	/// </summary>
	public event EventHandler? LiveColorChanged;

	/// <summary>
	/// Raised after <see cref="Commit"/> made the live color the committed one, whether or not it differs
	/// from the committed color.
	/// </summary>
	public event EventHandler? ColorCommitted;

	/// <summary>Raised after <see cref="Cancel"/> gave the live color back to the committed one.</summary>
	public event EventHandler? ColorCanceled;

	/// <summary>
	/// The color that the parts edit, which becomes <see cref="Color"/> at <see cref="Commit"/>, or at once while
	/// <see cref="UpdateColorLive"/> is set.
	/// </summary>
	/// <remarks>
	/// The hue of the editor survives a gray, so a slider does not jump back to red when the live color has no hue.
	/// </remarks>
	public ArgbColor LiveColor => _live.ToRgb().ToArgb();

	/// <summary>The square, or <see langword="null"/> while the template lacks it.</summary>
	internal ColorSquare? SquarePart { get; private set; }

	/// <summary>The hue slider, or <see langword="null"/> while the template lacks it.</summary>
	internal ColorSlider? HueSliderPart { get; private set; }

	/// <summary>The alpha slider, or <see langword="null"/> while the template lacks it.</summary>
	internal ColorSlider? AlphaSliderPart { get; private set; }

	/// <summary>The intensity slider, or <see langword="null"/> while the template lacks it.</summary>
	internal Slider? IntensitySliderPart { get; private set; }

	/// <summary>The hex field, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBox? HexFieldPart { get; private set; }

	/// <summary>The field of the red channel, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBox? RedFieldPart { get; private set; }

	/// <summary>The field of the green channel, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBox? GreenFieldPart { get; private set; }

	/// <summary>The field of the blue channel, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBox? BlueFieldPart { get; private set; }

	/// <summary>The field of the alpha channel, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBox? AlphaFieldPart { get; private set; }

	/// <summary>The field of the intensity, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBox? IntensityFieldPart { get; private set; }

	/// <summary>The grid of the recent colors, or <see langword="null"/> while the template lacks it.</summary>
	internal ColorSwatchGrid? RecentPart { get; private set; }

	/// <summary>The items control of the palettes, or <see langword="null"/> while the template lacks it.</summary>
	internal ItemsControl? PalettesPart { get; private set; }

	/// <summary>The swatch of the live color, or <see langword="null"/> while the template lacks it.</summary>
	internal Border? CurrentPart { get; private set; }

	/// <summary>The swatch of the committed color, or <see langword="null"/> while the template lacks it.</summary>
	internal Border? OpeningPart { get; private set; }

	/// <summary>The button that commits, or <see langword="null"/> while the template lacks it.</summary>
	internal Button? AcceptPart { get; private set; }

	/// <summary>The button that cancels, or <see langword="null"/> while the template lacks it.</summary>
	internal Button? CancelPart { get; private set; }

	/// <summary>
	/// Makes the live color the committed one, pushes it to the recent colors and raises <see cref="ColorCommitted"/>.
	/// </summary>
	/// <remarks>
	/// Enter in any part and the button of the template call it, and so does the popup of the picker when a click
	/// outside ends it. A host calls it to end an edit that no gesture of the picker ended. While
	/// <see cref="UpdateColorLive"/> is set, <see cref="Color"/> holds the live color already, and the call ends the edit
	/// that a cancel would have undone.
	/// </remarks>
	public void Commit()
	{
		ArgbColor color = LiveColor;
		double intensity = LiveIntensity;

		_isCommitting = true;

		try
		{
			Color = color;
			Intensity = intensity;
		}
		finally
		{
			_isCommitting = false;
		}

		_hasEditStart = false;

		PushRecent(color);
		RefreshPreview();

		ColorCommitted?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Gives the live color back to the committed one and raises <see cref="ColorCanceled"/>.</summary>
	/// <remarks>
	/// Escape in any part and the button of the template call it. <see cref="LiveColorChanged"/> is raised
	/// first when the live color changes, so a host that showed the live colors restores what it showed before it sees
	/// the cancel. While <see cref="UpdateColorLive"/> is set and <see cref="Color"/> followed the live color, the call
	/// gives <see cref="Color"/> and <see cref="Intensity"/> back the values they had before the edit.
	/// </remarks>
	public void Cancel()
	{
		RestoreEditStart();

		bool changed = ResetLive(Color, Intensity);

		RefreshParts();

		if (changed)
			LiveColorChanged?.Invoke(this, EventArgs.Empty);

		ColorCanceled?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Moves the keyboard focus to the part that the user starts with: the hex field of the compact picker,
	/// and the square of the expanded one.
	/// </summary>
	/// <returns><see langword="true"/> when a part took the focus.</returns>
	public bool FocusEntry()
	{
		Control? entry = IsExpanded && SquarePart is not null ? SquarePart : HexFieldPart;

		entry ??= SquarePart;

		return entry?.Focus() ?? false;
	}

	private void InitializeState()
	{
		ResetLive(Color, Intensity);

		RecentColors.Changed += HandleRecentColorsChanged;
		HandleRecentColorsChanged(this, EventArgs.Empty);
	}

	private void AttachParts(Func<string, object?> find)
	{
		foreach (IDisposable subscription in _partSubscriptions)
			subscription.Dispose();

		_partSubscriptions.Clear();
		_shownTexts.Clear();

		SquarePart = find(SquarePartName) as ColorSquare;
		HueSliderPart = find(HueSliderPartName) as ColorSlider;
		AlphaSliderPart = find(AlphaSliderPartName) as ColorSlider;
		IntensitySliderPart = find(IntensitySliderPartName) as Slider;
		HexFieldPart = find(HexFieldPartName) as TextBox;
		RedFieldPart = find(RedFieldPartName) as TextBox;
		GreenFieldPart = find(GreenFieldPartName) as TextBox;
		BlueFieldPart = find(BlueFieldPartName) as TextBox;
		AlphaFieldPart = find(AlphaFieldPartName) as TextBox;
		IntensityFieldPart = find(IntensityFieldPartName) as TextBox;
		RecentPart = find(RecentPartName) as ColorSwatchGrid;
		PalettesPart = find(PalettesPartName) as ItemsControl;
		CurrentPart = find(CurrentPartName) as Border;
		OpeningPart = find(OpeningPartName) as Border;
		AcceptPart = find(AcceptPartName) as Button;
		CancelPart = find(CancelPartName) as Button;

		SubscribePart(
			SquarePart,
			static (square, handler) => square.ColorChanged += handler,
			static (square, handler) => square.ColorChanged -= handler
		);

		SubscribePart(
			HueSliderPart,
			static (slider, handler) => slider.ColorChanged += handler,
			static (slider, handler) => slider.ColorChanged -= handler
		);

		SubscribePart(
			AlphaSliderPart,
			static (slider, handler) => slider.ColorChanged += handler,
			static (slider, handler) => slider.ColorChanged -= handler
		);

		if (IntensitySliderPart is not null)
			_partSubscriptions.Add(ColorPickerSeam.SubscribeValue(IntensitySliderPart, HandleIntensitySliderChanged));

		foreach (TextBox field in Fields())
			_partSubscriptions.Add(ColorPickerSeam.SubscribeLostFocus(field, () => ApplyField(field)));

		foreach (TextBox field in SteppingFields())
			_partSubscriptions.Add(ColorPickerSeam.SubscribeWheel(field, notches => HandleWheel(field, notches)));

		if (AcceptPart is not null)
			_partSubscriptions.Add(ColorPickerSeam.SubscribeClick(AcceptPart, Commit));

		if (CancelPart is not null)
			_partSubscriptions.Add(ColorPickerSeam.SubscribeClick(CancelPart, Cancel));

		RefreshParts();
	}

	private void SubscribePart<TPart>(TPart? part, Action<TPart, EventHandler> subscribe, Action<TPart, EventHandler> unsubscribe)
		where TPart : class
	{
		if (part is null)
			return;

		subscribe(part, HandlePartColorChanged);
		_partSubscriptions.Add(new ActionSubscription(() => unsubscribe(part, HandlePartColorChanged)));
	}

	private IEnumerable<TextBox> Fields()
	{
		foreach (TextBox? field in new[] { HexFieldPart, RedFieldPart, GreenFieldPart, BlueFieldPart, AlphaFieldPart, IntensityFieldPart })
		{
			if (field is not null)
				yield return field;
		}
	}

	// The fields that a key or the wheel steps: the channels and the intensity, and no hex text.
	private IEnumerable<TextBox> SteppingFields()
	{
		foreach (TextBox? field in new[] { RedFieldPart, GreenFieldPart, BlueFieldPart, AlphaFieldPart, IntensityFieldPart })
		{
			if (field is not null)
				yield return field;
		}
	}

	private void HandlePartColorChanged(object? sender, EventArgs e)
	{
		if (_isRefreshing)
			return;

		HsvColor? edited = sender switch
		{
			ColorSquare square => square.Color,
			ColorSlider slider => slider.Color,
			_ => null,
		};

		if (edited is { } color)
			SetLive(color, intensity: null);
	}

	private void HandleIntensitySliderChanged(double value)
	{
		if (!_isRefreshing)
			SetLive(_live, intensity: value);
	}

	private void HandleColorChanged()
	{
		if (_isCommitting || _isFollowing)
			return;

		// A host that assigns the committed color ends the edit that Color followed, and the assigned color is the one that a cancel gives back.
		_hasEditStart = false;

		ResetLive(Color, Intensity);
		RefreshParts();
	}

	private void HandleUpdateColorLiveChanged()
	{
		if (!UpdateColorLive)
		{
			_hasEditStart = false;
			return;
		}

		if (LiveColor != Color || LiveIntensity != Intensity)
			FollowLive();
	}

	// While UpdateColorLive is set, each change of the live color is also a change of Color. The first change of an edit remembers the committed
	// color, so a cancel gives it back.
	private void FollowLive()
	{
		if (!UpdateColorLive)
			return;

		if (!_hasEditStart)
		{
			_editStartColor = Color;
			_editStartIntensity = Intensity;
			_hasEditStart = true;
		}

		_isFollowing = true;

		try
		{
			// A value that already reads the same stays as it was assigned, so a color-only step keeps an intensity that a host set above the maximum.
			if (Color != LiveColor)
				Color = LiveColor;

			if (Intensity != LiveIntensity)
				Intensity = LiveIntensity;
		}
		finally
		{
			_isFollowing = false;
		}

		RefreshPreview();
	}

	private void RestoreEditStart()
	{
		if (!_hasEditStart)
			return;

		_hasEditStart = false;
		_isFollowing = true;

		try
		{
			if (Color != _editStartColor)
				Color = _editStartColor;

			if (Intensity != _editStartIntensity)
				Intensity = _editStartIntensity;
		}
		finally
		{
			_isFollowing = false;
		}
	}

	private void HandleMaxIntensityChanged()
	{
		SetHasIntensity(MaxIntensity > 1.0);

		CoerceValue(IntensityProperty);

		if (LiveIntensity > MaxIntensity)
			SetLive(_live, intensity: MaxIntensity);
		else
			RefreshParts();
	}

	private void HandleIsAlphaEnabledChanged() => SetLive(_live, intensity: null);

	private void HandleRecentColorsChanged(object? sender, EventArgs e) => SetHasRecentColors(RecentColors.Slots.Count > 0);

	/// <summary>
	/// Treats a gesture on a swatch of a grid inside the picker as a new live color, a commit or a change
	/// of an editable palette.
	/// </summary>
	/// <param name="e">The gesture; the method marks it handled.</param>
	internal void HandleSwatchActionRequested(SwatchActionRequestedEventArgs e)
	{
		ColorPalette palette = e.Palette;
		ArgbColor? slot = e.Color;

		switch (e.Action)
		{
			case ColorSwatchActionKind.Choose or ColorSwatchActionKind.Commit:
				if (slot is { } color)
				{
					SetLiveFromArgb(color);

					if (e.Action == ColorSwatchActionKind.Commit)
						Commit();
				}
				else if (palette.IsEditable)
				{
					palette.SetSlot(e.Index, LiveColor);
				}

				break;

			case ColorSwatchActionKind.Assign when palette.IsEditable:
				palette.SetSlot(e.Index, LiveColor);
				break;

			case ColorSwatchActionKind.Clear when palette.IsEditable:
				palette.SetSlot(e.Index, null);
				break;
		}

		e.Handled = true;
	}

	/// <summary>Whether a popup shows the picker, so Enter and Escape always end the edit.</summary>
	internal bool IsInPopup { get; set; }

	/// <summary>
	/// Whether the user changed something that Enter would commit: a live value, or the text of a field.
	/// </summary>
	private bool HasPendingEdit =>
		LiveColor != OpeningColor || LiveIntensity != OpeningIntensity || _shownTexts.Any(shown => shown.Key.Text != shown.Value);

	/// <summary>The color that the edit started from, which is <see cref="Color"/> until <see cref="UpdateColorLive"/> moves it.</summary>
	private ArgbColor OpeningColor => _hasEditStart ? _editStartColor : Color;

	private double OpeningIntensity => _hasEditStart ? _editStartIntensity : Intensity;

	/// <summary>Treats Enter and Escape in the picker as the end of the edit.</summary>
	/// <param name="key">The key that was pressed.</param>
	/// <param name="isControlHeld">Whether Ctrl was held.</param>
	/// <param name="source">The element that holds the focus.</param>
	/// <param name="hasModifiers">
	/// Whether any modifier key was held, which leaves the arrow and Page keys to a text box that selects with them.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the picker took the key, so the event is handled; a picker outside a popup
	/// that holds no change leaves both keys to the host.
	/// </returns>
	internal bool HandleKeyInput(Key key, bool isControlHeld, object? source, bool hasModifiers = false)
	{
		// A channel field steps with or without a pending edit, so the keys are no part of the end of an edit.
		if (!hasModifiers && source is TextBox steppedField && TryStepKey(steppedField, key))
			return true;

		if (!IsInPopup && !HasPendingEdit)
			return false;

		if (key == Key.Escape)
		{
			Cancel();
			return true;
		}

		if (key != Key.Enter)
			return false;

		switch (source)
		{
			case TextBox field when Fields().Contains(field):
				if (ApplyField(field))
					Commit();

				return true;

			case ColorSwatchGrid when isControlHeld:
				return false;

			case ColorSwatchGrid grid:
				grid.ChooseCurrent();
				Commit();

				return true;

			case ColorSquare
			or ColorSlider
			or Slider:
				Commit();
				return true;

			default:
				return false;
		}
	}

	private static double ClampIntensity(double intensity, double maxIntensity) =>
		double.IsNaN(intensity) ? 1.0 : Math.Clamp(intensity, 1.0, Math.Max(1.0, maxIntensity));

	// The editor keeps the hue that it had when the new color has none, so a gray does not send the hue slider back to red.
	private bool ResetLive(ArgbColor color, double intensity)
	{
		ArgbColor before = LiveColor;
		double beforeIntensity = LiveIntensity;

		if (!IsAlphaEnabled)
			color = color with { A = 255 };

		if (before != color)
			_live = RgbColor.FromArgb(color).ToHsv(achromaticHue: _live.Hue);

		LiveIntensity = ClampIntensity(intensity, MaxIntensity);

		return before != LiveColor || beforeIntensity != LiveIntensity;
	}

	internal void SetLiveFromArgb(ArgbColor color)
	{
		if (!IsAlphaEnabled)
			color = color with { A = 255 };

		if (color != LiveColor)
			SetLive(RgbColor.FromArgb(color).ToHsv(achromaticHue: _live.Hue), intensity: null);
	}

	private void SetLive(HsvColor value, double? intensity)
	{
		ArgbColor beforeColor = LiveColor;
		double beforeIntensity = LiveIntensity;

		_live = IsAlphaEnabled ? value : value with { Alpha = 1.0 };

		if (intensity is { } requested)
			LiveIntensity = ClampIntensity(requested, MaxIntensity);

		RefreshParts();

		if (LiveColor == beforeColor && LiveIntensity == beforeIntensity)
			return;

		FollowLive();

		LiveColorChanged?.Invoke(this, EventArgs.Empty);
	}

	private void RefreshParts()
	{
		_isRefreshing = true;

		try
		{
			SetLiveColor(LiveColor);

			if (SquarePart is not null)
				SquarePart.Color = _live;

			if (HueSliderPart is not null)
				HueSliderPart.Color = _live;

			if (AlphaSliderPart is not null)
				AlphaSliderPart.Color = _live;

			if (IntensitySliderPart is not null)
				IntensitySliderPart.Value = LiveIntensity;

			RefreshFields();
			RefreshPreview();
		}
		finally
		{
			_isRefreshing = false;
		}
	}

	private void RefreshFields()
	{
		ArgbColor color = LiveColor;

		SetFieldText(HexFieldPart, color.ToHex(includeAlpha: IsAlphaEnabled));
		SetFieldText(RedFieldPart, color.R.ToString(CultureInfo.InvariantCulture));
		SetFieldText(GreenFieldPart, color.G.ToString(CultureInfo.InvariantCulture));
		SetFieldText(BlueFieldPart, color.B.ToString(CultureInfo.InvariantCulture));
		SetFieldText(AlphaFieldPart, color.A.ToString(CultureInfo.InvariantCulture));
		SetFieldText(IntensityFieldPart, LiveIntensity.ToString("0.##", CultureInfo.CurrentCulture));
	}

	private void SetFieldText(TextBox? field, string text)
	{
		if (field is null)
			return;

		field.Text = text;
		_shownTexts[field] = text;

		ColorPickerSeam.SetInvalid(field, false);
	}

	// A translucent color shows through the checkerboard of the theme, so the swatches of the live and the committed color show the alpha.
	private void RefreshPreview()
	{
		if (CurrentPart is not null)
			CurrentPart.Background = GetOrCreateCheckerboard().Paint(LiveColor);

		if (OpeningPart is not null)
			OpeningPart.Background = GetOrCreateCheckerboard().Paint(OpeningColor);
	}

	private CheckerboardSource GetOrCreateCheckerboard()
	{
		if (_checkerboard is null)
		{
			_checkerboard = new CheckerboardSource(this);
			_checkerboard.Changed += (_, _) => RefreshPreview();
		}

		return _checkerboard;
	}

	private void PushRecent(ArgbColor color)
	{
		IEnumerable<ArgbColor?> older = RecentColors.Slots.Where(slot => slot != color).Take(Math.Max(0, MaxRecentColors - 1));
		RecentColors.Replace([color, .. older]);
	}

	// A field applies when it loses the focus or Enter is pressed in it. A text that is no value of its channel marks the field and changes nothing.
	internal bool ApplyField(TextBox field)
	{
		string text = field.Text?.Trim() ?? string.Empty;

		bool isValid =
			field == HexFieldPart ? TryApplyHex(text)
			: field == IntensityFieldPart ? TryApplyIntensity(text)
			: TryApplyChannel(field, text);

		ColorPickerSeam.SetInvalid(field, !isValid);

		return isValid;
	}

	private bool TryApplyHex(string text)
	{
		string hex = text.StartsWith('#') ? text : "#" + text;

		if (!ArgbColor.TryParse(hex, out ArgbColor color, out bool hasAlpha))
			return false;

		// A text without alpha leaves the alpha of the live color as it is.
		SetLiveFromArgb(hasAlpha ? color : color with { A = LiveColor.A });

		return true;
	}

	private bool TryApplyChannel(TextBox field, string text)
	{
		if (!int.TryParse(s: text, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, result: out int value) || value is < 0 or > 255)
			return false;

		SetLiveFromArgb(WithChannel(LiveColor, field, (byte)value));

		return true;
	}

	// The color with the channel of a field replaced; a field that is no channel leaves the color as it is.
	private ArgbColor WithChannel(ArgbColor color, TextBox field, byte channel)
	{
		if (field == RedFieldPart)
			return color with { R = channel };

		if (field == GreenFieldPart)
			return color with { G = channel };

		if (field == BlueFieldPart)
			return color with { B = channel };

		return field == AlphaFieldPart ? color with { A = IsAlphaEnabled ? channel : (byte)255 } : color;
	}

	private int ChannelOf(ArgbColor color, TextBox field)
	{
		if (field == RedFieldPart)
			return color.R;

		if (field == GreenFieldPart)
			return color.G;

		return field == BlueFieldPart ? color.B : color.A;
	}

	// Up and Down step a field by the small step and PageUp and PageDown by the large one, and any other key is left to the field.
	private bool TryStepKey(TextBox field, Key key)
	{
		(int direction, bool isPage) = key switch
		{
			Key.Up => (1, false),
			Key.Down => (-1, false),
			Key.PageUp => (1, true),
			Key.PageDown => (-1, true),
			_ => (0, false),
		};

		if (direction == 0 || !SteppingFields().Contains(field))
			return false;

		StepField(field, direction, isPage);

		return true;
	}

	// The wheel steps the field that has the focus by one for each notch, and the notches that a fine wheel sends add up until they make one.
	private bool HandleWheel(TextBox field, double notches)
	{
		// A field that does not have the focus leaves the turn to the panel that holds it, which scrolls.
		if (notches == 0.0 || !ColorPickerSeam.HasFocus(field))
			return false;

		if (!ReferenceEquals(field, _wheelField) || Math.Sign(notches) != Math.Sign(_wheelRemainder))
			_wheelRemainder = 0.0;

		_wheelField = field;

		_wheelRemainder += notches;

		int steps = (int)_wheelRemainder;

		_wheelRemainder -= steps;

		if (steps != 0)
			StepField(field, steps, isPage: false);

		return true;
	}

	// A step starts from the text of the field when it is a value of the channel, and from the live value otherwise, and it stays inside the range.
	private void StepField(TextBox field, int steps, bool isPage)
	{
		string text = field.Text?.Trim() ?? string.Empty;

		if (field == IntensityFieldPart)
		{
			bool isValue =
				double.TryParse(s: text, style: NumberStyles.Float, provider: CultureInfo.CurrentCulture, result: out double typed)
				&& typed >= 1.0
				&& typed <= MaxIntensity;

			SetLive(_live, intensity: (isValue ? typed : LiveIntensity) + (steps * (isPage ? IntensityPageStep : IntensityStep)));
		}
		else
		{
			ArgbColor color = LiveColor;

			bool isValue =
				int.TryParse(s: text, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, result: out int typed) && typed is >= 0 and <= 255;

			int next = Math.Clamp((isValue ? typed : ChannelOf(color, field)) + (steps * (isPage ? ChannelPageStep : ChannelStep)), 0, 255);

			SetLiveFromArgb(WithChannel(color, field, (byte)next));
		}

		// A step that reached the end of the range changes nothing, and the text of the field is still the one that it started from.
		RefreshFields();
	}

	private bool TryApplyIntensity(string text)
	{
		if (
			!double.TryParse(s: text, style: NumberStyles.Float, provider: CultureInfo.CurrentCulture, result: out double value)
			|| !double.IsFinite(value)
		)
		{
			return false;
		}

		if (value < 1.0 || value > MaxIntensity)
			return false;

		SetLive(_live, intensity: value);

		return true;
	}

	private sealed class ActionSubscription(Action unsubscribe) : IDisposable
	{
		public void Dispose() => unsubscribe();
	}
}
