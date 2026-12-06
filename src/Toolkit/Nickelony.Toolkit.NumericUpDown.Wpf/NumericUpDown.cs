using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Nickelony.Toolkit.Theming.Wpf;

namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>
/// A lookless field for a number, with two spinner buttons, keys, the mouse wheel and a drag to scrub.
/// </summary>
/// <remarks>
/// <para>
/// The text box of the field takes the keyboard. A number typed or pasted is read in the culture of the field, and
/// <c>Enter</c> or leaving the field commits it, rounded to <see cref="DecimalPlaces"/> and kept between
/// <see cref="Minimum"/> and <see cref="Maximum"/>. Text that is no number is put back.
/// </para>
/// <list type="bullet">
/// <item><description><c>Up</c> and <c>Down</c> step by <see cref="Increment"/>, and <c>PageUp</c> and <c>PageDown</c> by the large step.</description></item>
/// <item><description><c>Ctrl+Home</c> and <c>Ctrl+End</c> go to the limits, and <c>Escape</c> puts back a number that was typed but not committed.</description></item>
/// <item><description>The wheel, the spinner buttons and <c>Up</c> and <c>Down</c> take the large step while <c>Shift</c> is held.</description></item>
/// <item><description>A press on the field that is not focused, then a drag, scrubs the number; a press without a drag focuses the field and selects its number.</description></item>
/// </list>
/// <para>
/// The large step is <see cref="LargeIncrement"/>, or ten times <see cref="Increment"/> while that is not set. A scrub moves the number by
/// <see cref="Increment"/> for each pixel, by the large step while <c>Shift</c> is held and by a tenth of <see cref="Increment"/> while
/// <c>Ctrl</c> is held, and <see cref="ScrubSensitivity"/> scales all three. The cursor wraps to the other edge of the field when it
/// reaches one, so a drag has no end.
/// </para>
/// </remarks>
public sealed class NumericUpDown : Control
{
	internal const string InputPartName = "PART_Input";
	internal const string IncreasePartName = "PART_Increase";
	internal const string DecreasePartName = "PART_Decrease";

	/// <summary>Identifies the <see cref="Value"/> dependency property.</summary>
	public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
		name: nameof(Value),
		propertyType: typeof(double),
		ownerType: typeof(NumericUpDown),

		typeMetadata: new FrameworkPropertyMetadata(
			defaultValue: 0.0,
			flags: FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
			propertyChangedCallback: (sender, e) => ((NumericUpDown)sender).HandleValueChanged((double)e.OldValue, (double)e.NewValue),
			coerceValueCallback: (sender, value) => ((NumericUpDown)sender).Normalize((double)value)
		),

		validateValueCallback: IsFinite
	);

	/// <summary>Identifies the <see cref="Minimum"/> dependency property.</summary>
	public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
		name: nameof(Minimum),
		propertyType: typeof(double),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(double.MinValue, (sender, _) => ((NumericUpDown)sender).HandleRangeChanged(minimumChanged: true)),
		validateValueCallback: IsFinite
	);

	/// <summary>Identifies the <see cref="Maximum"/> dependency property.</summary>
	public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
		name: nameof(Maximum),
		propertyType: typeof(double),
		ownerType: typeof(NumericUpDown),

		typeMetadata: new FrameworkPropertyMetadata(
			defaultValue: double.MaxValue,
			propertyChangedCallback: (sender, _) => ((NumericUpDown)sender).HandleRangeChanged(minimumChanged: false),
			coerceValueCallback: (sender, value) => Math.Max((double)value, ((NumericUpDown)sender).Minimum)
		),

		validateValueCallback: IsFinite
	);

	/// <summary>Identifies the <see cref="Increment"/> dependency property.</summary>
	public static readonly DependencyProperty IncrementProperty = DependencyProperty.Register(
		name: nameof(Increment),
		propertyType: typeof(double),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(1.0),
		validateValueCallback: IsIncrement
	);

	/// <summary>Identifies the <see cref="LargeIncrement"/> dependency property.</summary>
	public static readonly DependencyProperty LargeIncrementProperty = DependencyProperty.Register(
		name: nameof(LargeIncrement),
		propertyType: typeof(double),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(0.0),
		validateValueCallback: value => value is double number && (number == 0.0 || IsIncrement(value))
	);

	/// <summary>Identifies the <see cref="DecimalPlaces"/> dependency property.</summary>
	public static readonly DependencyProperty DecimalPlacesProperty = DependencyProperty.Register(
		name: nameof(DecimalPlaces),
		propertyType: typeof(int),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(-1, (sender, _) => ((NumericUpDown)sender).HandleDecimalPlacesChanged()),
		validateValueCallback: value => value is int places && places is >= -1 and <= NumericRules.MaxDecimalPlaces
	);

	/// <summary>Identifies the <see cref="FormatString"/> dependency property.</summary>
	public static readonly DependencyProperty FormatStringProperty = DependencyProperty.Register(
		name: nameof(FormatString),
		propertyType: typeof(string),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(null, (sender, _) => ((NumericUpDown)sender).UpdateText()),
		validateValueCallback: value => value is null || (value is string format && NumericText.IsValidFormat(format))
	);

	/// <summary>Identifies the <see cref="Culture"/> dependency property.</summary>
	public static readonly DependencyProperty CultureProperty = DependencyProperty.Register(
		name: nameof(Culture),
		propertyType: typeof(CultureInfo),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(null, (sender, _) => ((NumericUpDown)sender).UpdateText())
	);

	/// <summary>Identifies the <see cref="WrapAround"/> dependency property.</summary>
	public static readonly DependencyProperty WrapAroundProperty = DependencyProperty.Register(
		name: nameof(WrapAround),
		propertyType: typeof(bool),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(false, (sender, _) => ((NumericUpDown)sender).UpdateSpinnerState())
	);

	/// <summary>Identifies the <see cref="AllowMouseWheel"/> dependency property.</summary>
	public static readonly DependencyProperty AllowMouseWheelProperty = DependencyProperty.Register(
		name: nameof(AllowMouseWheel),
		propertyType: typeof(bool),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(true)
	);

	/// <summary>Identifies the <see cref="RequireFocusForMouseWheel"/> dependency property.</summary>
	public static readonly DependencyProperty RequireFocusForMouseWheelProperty = DependencyProperty.Register(
		name: nameof(RequireFocusForMouseWheel),
		propertyType: typeof(bool),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(true)
	);

	/// <summary>Identifies the <see cref="RepeatDelay"/> dependency property.</summary>
	public static readonly DependencyProperty RepeatDelayProperty = DependencyProperty.Register(
		name: nameof(RepeatDelay),
		propertyType: typeof(TimeSpan),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(TimeSpan.FromMilliseconds(400), (sender, _) => ((NumericUpDown)sender).ApplyRepeatTiming()),
		validateValueCallback: value => value is TimeSpan delay && delay >= TimeSpan.Zero && delay.TotalMilliseconds <= int.MaxValue
	);

	/// <summary>Identifies the <see cref="RepeatInterval"/> dependency property.</summary>
	public static readonly DependencyProperty RepeatIntervalProperty = DependencyProperty.Register(
		name: nameof(RepeatInterval),
		propertyType: typeof(TimeSpan),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(TimeSpan.FromMilliseconds(60), (sender, _) => ((NumericUpDown)sender).ApplyRepeatTiming()),
		validateValueCallback: value => value is TimeSpan interval && interval >= TimeSpan.FromMilliseconds(1) && interval.TotalMilliseconds <= int.MaxValue
	);

	/// <summary>Identifies the <see cref="AllowScrubbing"/> dependency property.</summary>
	public static readonly DependencyProperty AllowScrubbingProperty = DependencyProperty.Register(
		name: nameof(AllowScrubbing),
		propertyType: typeof(bool),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(true)
	);

	/// <summary>Identifies the <see cref="ScrubSensitivity"/> dependency property.</summary>
	public static readonly DependencyProperty ScrubSensitivityProperty = DependencyProperty.Register(
		name: nameof(ScrubSensitivity),
		propertyType: typeof(double),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(1.0),
		validateValueCallback: IsPositiveNumber
	);

	/// <summary>
	/// Identifies the <see cref="TextAlignment"/> dependency property, which is the inherited one of <see cref="TextBlock"/>.
	/// </summary>
	public static readonly DependencyProperty TextAlignmentProperty = TextBlock.TextAlignmentProperty.AddOwner(typeof(NumericUpDown));

	private static readonly DependencyPropertyKey s_isScrubbingPropertyKey = DependencyProperty.RegisterReadOnly(
		name: nameof(IsScrubbing),
		propertyType: typeof(bool),
		ownerType: typeof(NumericUpDown),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="IsScrubbing"/> dependency property.</summary>
	public static readonly DependencyProperty IsScrubbingProperty = s_isScrubbingPropertyKey.DependencyProperty;

	private readonly ScrubPrimitives _primitives;

	private TextBox? _input;
	private ButtonBase? _increaseButton;
	private ButtonBase? _decreaseButton;

	private double _pendingWheelDelta;

	private bool _isPressed;
	private Point _pressPoint;
	private ScrubSession? _scrub;

	static NumericUpDown()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(NumericUpDown), new FrameworkPropertyMetadata(typeof(NumericUpDown)));

		// The field takes the focus when a label or a call asks for it and hands it to its text box, so the field itself is no stop of the Tab key.
		FocusableProperty.OverrideMetadata(typeof(NumericUpDown), new FrameworkPropertyMetadata(true));
		IsTabStopProperty.OverrideMetadata(typeof(NumericUpDown), new FrameworkPropertyMetadata(false));
	}

	/// <summary>Creates a numeric field that scrubs by moving the cursor of the system.</summary>
	public NumericUpDown()
		: this(ScrubPrimitives.Default) { }

	internal NumericUpDown(ScrubPrimitives primitives)
	{
		_primitives = primitives;
	}

	/// <summary>Raised after <see cref="Value"/> changed, whether the user, a binding or the code changed it.</summary>
	public event EventHandler<ValueChangedEventArgs>? ValueChanged;

	/// <summary>Raised when a drag to scrub starts to change the number, once the pointer has moved past the drag distance of the system.</summary>
	public event EventHandler? ScrubStarted;

	/// <summary>Raised when a drag to scrub ends, whether the user released the button or the field lost the pointer.</summary>
	public event EventHandler? ScrubCompleted;

	/// <summary>
	/// The number that the field holds, rounded to <see cref="DecimalPlaces"/> and kept between <see cref="Minimum"/> and
	/// <see cref="Maximum"/>; defaults to <c>0</c>.
	/// </summary>
	/// <remarks>
	/// A number outside the limits is coerced to the nearest limit, and the base value is kept, so a later change of the limits
	/// can give the number back. The user changes the number without replacing a binding, so a two-way binding survives
	/// a key, the wheel and a scrub.
	/// </remarks>
	/// <exception cref="ArgumentException">The assigned value is not a finite number.</exception>
	public double Value
	{
		get => (double)GetValue(ValueProperty);
		set => SetValue(ValueProperty, value);
	}

	/// <summary>The lowest number the field accepts; defaults to <see cref="double.MinValue"/>.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a finite number.</exception>
	public double Minimum
	{
		get => (double)GetValue(MinimumProperty);
		set => SetValue(MinimumProperty, value);
	}

	/// <summary>
	/// The highest number the field accepts, never below <see cref="Minimum"/>; defaults to <see cref="double.MaxValue"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not a finite number.</exception>
	public double Maximum
	{
		get => (double)GetValue(MaximumProperty);
		set => SetValue(MaximumProperty, value);
	}

	/// <summary>
	/// The size of one small step, which <c>Up</c>, <c>Down</c>, the wheel and the spinner buttons take; defaults to <c>1</c>.
	/// </summary>
	/// <remarks>
	/// A step is never finer than the grid of <see cref="DecimalPlaces"/>: <c>0.05</c> with one place steps by <c>0.1</c>, so a key does
	/// not round back to the value.
	/// </remarks>
	/// <exception cref="ArgumentException">The assigned value is not a finite number of at least <c>1e-15</c>.</exception>
	public double Increment
	{
		get => (double)GetValue(IncrementProperty);
		set => SetValue(IncrementProperty, value);
	}

	/// <summary>
	/// The size of one large step, which <c>PageUp</c>, <c>PageDown</c> and <c>Shift</c> take; <c>0</c> means ten times
	/// <see cref="Increment"/>, and it defaults to <c>0</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not <c>0</c> or a finite number of at least <c>1e-15</c>.</exception>
	public double LargeIncrement
	{
		get => (double)GetValue(LargeIncrementProperty);
		set => SetValue(LargeIncrementProperty, value);
	}

	/// <summary>
	/// The number of decimal places that <see cref="Value"/> rounds to, from <c>0</c> to <c>15</c>; <c>-1</c> keeps every digit, and
	/// the value defaults to <c>-1</c>.
	/// </summary>
	/// <remarks>
	/// Halves round away from zero. While <see cref="FormatString"/> is <see langword="null"/>, the text shows this many places. With
	/// <c>-1</c>, a typed number is kept as it is, and a step or a scrub rounds to the places of the step and of the value, so a step of
	/// <c>0.1</c> ten times reaches <c>1</c>.
	/// </remarks>
	/// <exception cref="ArgumentException">The assigned value is below <c>-1</c> or above <c>15</c>.</exception>
	public int DecimalPlaces
	{
		get => (int)GetValue(DecimalPlacesProperty);
		set => SetValue(DecimalPlacesProperty, value);
	}

	/// <summary>
	/// The standard or custom numeric format string that writes <see cref="Value"/> in the text box; <see langword="null"/> writes
	/// <see cref="DecimalPlaces"/> places, or up to 15 significant digits for <c>-1</c>, and it defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The field reads back only text that is a plain number, so a format that adds units or group separators shows its text until
	/// the user edits it, and then the user types a plain number.
	/// </remarks>
	/// <exception cref="ArgumentException">The assigned value is not a format string that <see cref="double.ToString(string)"/> accepts.</exception>
	public string? FormatString
	{
		get => (string?)GetValue(FormatStringProperty);
		set => SetValue(FormatStringProperty, value);
	}

	/// <summary>
	/// The culture whose decimal separator and signs the field writes and reads; <see langword="null"/> follows
	/// <see cref="CultureInfo.CurrentCulture"/> and it defaults to <see langword="null"/>.
	/// </summary>
	public CultureInfo? Culture
	{
		get => (CultureInfo?)GetValue(CultureProperty);
		set => SetValue(CultureProperty, value);
	}

	/// <summary>
	/// Whether a step past a limit lands on the other limit instead of stopping, in a scrub as with a key;
	/// defaults to <see langword="false"/>.
	/// </summary>
	public bool WrapAround
	{
		get => (bool)GetValue(WrapAroundProperty);
		set => SetValue(WrapAroundProperty, value);
	}

	/// <summary>Whether the mouse wheel steps the number; defaults to <see langword="true"/>.</summary>
	public bool AllowMouseWheel
	{
		get => (bool)GetValue(AllowMouseWheelProperty);
		set => SetValue(AllowMouseWheelProperty, value);
	}

	/// <summary>
	/// Whether the wheel steps the number only while the field holds the keyboard focus, so a wheel over an unfocused field scrolls
	/// the page; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// A host whose fields sit in a panel that does not scroll sets <see langword="false"/>, so that the wheel steps the field
	/// under the pointer.
	/// </remarks>
	public bool RequireFocusForMouseWheel
	{
		get => (bool)GetValue(RequireFocusForMouseWheelProperty);
		set => SetValue(RequireFocusForMouseWheelProperty, value);
	}

	/// <summary>
	/// The time that a spinner button waits before it repeats while held; defaults to 400 milliseconds.
	/// </summary>
	/// <remarks>
	/// The control gives the time, in whole milliseconds, to each spinner button of the template that is a <see cref="RepeatButton"/>.
	/// </remarks>
	/// <exception cref="ArgumentException">The assigned value is negative or longer than <see cref="int.MaxValue"/> milliseconds.</exception>
	public TimeSpan RepeatDelay
	{
		get => (TimeSpan)GetValue(RepeatDelayProperty);
		set => SetValue(RepeatDelayProperty, value);
	}

	/// <summary>
	/// The time between two repeats of a held spinner button, at least one millisecond; defaults to 60 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is shorter than one millisecond or longer than <see cref="int.MaxValue"/> milliseconds.</exception>
	public TimeSpan RepeatInterval
	{
		get => (TimeSpan)GetValue(RepeatIntervalProperty);
		set => SetValue(RepeatIntervalProperty, value);
	}

	/// <summary>
	/// Whether a press on the field that is not focused and a drag change the number; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// A press without a drag focuses the field and selects its number, and a press on a focused field selects text as in any text box.
	/// </remarks>
	public bool AllowScrubbing
	{
		get => (bool)GetValue(AllowScrubbingProperty);
		set => SetValue(AllowScrubbingProperty, value);
	}

	/// <summary>
	/// The factor that scales the change of the number for each pixel of a scrub; defaults to <c>1</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not a finite number above <c>0</c>.</exception>
	public double ScrubSensitivity
	{
		get => (double)GetValue(ScrubSensitivityProperty);
		set => SetValue(ScrubSensitivityProperty, value);
	}

	/// <summary>The alignment of the number in the text box; defaults to <see cref="System.Windows.TextAlignment.Left"/>.</summary>
	public TextAlignment TextAlignment
	{
		get => (TextAlignment)GetValue(TextAlignmentProperty);
		set => SetValue(TextAlignmentProperty, value);
	}

	/// <summary>Whether a drag to scrub is changing the number.</summary>
	public bool IsScrubbing => (bool)GetValue(IsScrubbingProperty);

	internal TextBox? InputPart => _input;

	internal ButtonBase? IncreasePart => _increaseButton;

	internal ButtonBase? DecreasePart => _decreaseButton;

	private CultureInfo CurrentCulture => Culture ?? CultureInfo.CurrentCulture;

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		AttachParts(
			GetTemplateChild(InputPartName) as TextBox,
			GetTemplateChild(IncreasePartName) as ButtonBase,
			GetTemplateChild(DecreasePartName) as ButtonBase
		);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new NumericUpDownAutomationPeer(this);

	/// <inheritdoc/>
	protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
	{
		base.OnPropertyChanged(e);

		if (e.Property != IsEnabledProperty)
			return;

		UpdateSpinnerState();

		if (!IsEnabled)
			EndPress();
	}

	/// <inheritdoc/>
	protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
	{
		base.OnGotKeyboardFocus(e);

		if (ReferenceEquals(e.NewFocus, this) && _input is not null)
			_ = _input.Focus();
	}

	/// <inheritdoc/>
	protected override void OnPreviewKeyDown(KeyEventArgs e)
	{
		base.OnPreviewKeyDown(e);

		if (!e.Handled && HandleKey(e.Key, e.KeyboardDevice.Modifiers))
			e.Handled = true;
	}

	/// <inheritdoc/>
	protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
	{
		base.OnPreviewMouseWheel(e);

		if (!e.Handled && HandleWheel(e.Delta, Keyboard.Modifiers))
			e.Handled = true;
	}

	/// <inheritdoc/>
	protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		base.OnPreviewMouseLeftButtonDown(e);

		if (e.Handled || !CanScrubFrom(e.OriginalSource) || !CaptureMouse())
			return;

		BeginPress(e.GetPosition(this));
		e.Handled = true;
	}

	/// <inheritdoc/>
	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);

		if (!_isPressed)
			return;

		if (e.LeftButton != MouseButtonState.Pressed)
			ReleaseMouseCapture();
		else
			MoveTo(e.GetPosition(this), Keyboard.Modifiers);
	}

	/// <inheritdoc/>
	protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
	{
		base.OnMouseLeftButtonUp(e);

		if (!_isPressed)
			return;

		bool wasClick = EndPress();

		ReleaseMouseCapture();

		if (wasClick)
			FocusInput();

		e.Handled = true;
	}

	/// <inheritdoc/>
	protected override void OnLostMouseCapture(MouseEventArgs e)
	{
		base.OnLostMouseCapture(e);

		_ = EndPress();
	}

	// The key rules, which the test calls without a keyboard: the result tells whether the key is used up.
	internal bool HandleKey(Key key, ModifierKeys modifiers)
	{
		switch (key)
		{
			// Enter commits the text and stays unhandled, so the default button of a dialog still runs.
			case Key.Enter:
				CommitText();
				return false;

			// Escape puts back an edit, and with nothing to put back it reaches the cancel button of a dialog.
			case Key.Escape:
				return RevertText();

			case Key.Up:
				StepBy(+1, coarse: modifiers.HasFlag(ModifierKeys.Shift));
				return true;

			case Key.Down:
				StepBy(-1, coarse: modifiers.HasFlag(ModifierKeys.Shift));
				return true;

			case Key.PageUp:
				StepBy(+1, coarse: true);
				return true;

			case Key.PageDown:
				StepBy(-1, coarse: true);
				return true;

			// Plain Home and End keep moving the caret of the text box.
			case Key.Home when modifiers == ModifierKeys.Control:
				CommitText();
				SetCurrentValue(ValueProperty, Normalize(Minimum));
				return true;

			case Key.End when modifiers == ModifierKeys.Control:
				CommitText();
				SetCurrentValue(ValueProperty, Normalize(Maximum));
				return true;

			default:
				return false;
		}
	}

	// The wheel rules: a wheel that reports less than a notch at a time adds up to one, and the result tells whether the turn is used up.
	internal bool HandleWheel(int delta, ModifierKeys modifiers)
	{
		if (delta == 0 || !AllowMouseWheel || (RequireFocusForMouseWheel && !IsKeyboardFocusWithin))
			return false;

		CommitText();

		int notches = NumericRules.TakeWheelNotches(ref _pendingWheelDelta, delta);

		for (int i = 0; i < Math.Abs(notches); i++)
			StepBy(Math.Sign(notches), coarse: modifiers.HasFlag(ModifierKeys.Shift));

		return true;
	}

	// Whether a press at this source starts a scrub: on the text of a field that is not being edited.
	internal bool CanScrubFrom(object? source) =>
		AllowScrubbing && IsEnabled && _input is { IsKeyboardFocusWithin: false } input && IsWithin(source, input);

	internal void BeginPress(Point point)
	{
		_isPressed = true;
		_pressPoint = point;
	}

	// Moves a pressed pointer to a position of the field; the drag starts once the pointer has moved past the drag distance of the system.
	internal void MoveTo(Point point, ModifierKeys modifiers)
	{
		if (!_isPressed)
			return;

		if (_scrub is not { } scrub)
		{
			if (Math.Abs(point.X - _pressPoint.X) >= SystemParameters.MinimumHorizontalDragDistance)
				StartScrub(point.X);

			return;
		}

		double step = NumericRules.ScrubStep(
			Increment,
			LargeIncrement,
			coarse: modifiers.HasFlag(ModifierKeys.Shift),
			fine: modifiers.HasFlag(ModifierKeys.Control)
		);

		if (!scrub.TryMove(point.X, ActualWidth, step, ScrubSensitivity))
			return;

		SetCurrentValue(ValueProperty, Normalize(scrub.Value));

		// A handler of the value, or a binding, may have ended the drag by disabling the field or by showing a dialog that takes the capture.
		if (!_isPressed || !ReferenceEquals(_scrub, scrub))
			return;

		if (scrub.WarpTarget is double target)
			WarpCursor(scrub, new Point(target, Math.Clamp(point.Y, 0.0, Math.Max(0.0, ActualHeight - 1.0))));
	}

	// Ends a press and a drag; the result tells whether the press was a click, which moved the pointer less than the drag distance.
	internal bool EndPress()
	{
		if (!_isPressed)
			return false;

		_isPressed = false;

		if (_scrub is null)
			return true;

		_scrub = null;

		SetValue(s_isScrubbingPropertyKey, false);
		ScrubCompleted?.Invoke(this, EventArgs.Empty);

		return false;
	}

	internal void SetAutomationValue(double value) => SetCurrentValue(ValueProperty, Normalize(value));

	private static bool IsFinite(object value) => value is double number && double.IsFinite(number);

	private static bool IsPositiveNumber(object value) => value is double number && double.IsFinite(number) && number > 0.0;

	private static bool IsIncrement(object value) => value is double number && double.IsFinite(number) && number >= NumericRules.MinIncrement;

	private static bool IsWithin(object? source, DependencyObject container)
	{
		DependencyObject? current = source as DependencyObject;

		while (current is not null)
		{
			if (ReferenceEquals(current, container))
				return true;

			current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
		}

		return false;
	}

	// The value that the field holds for a number the user or a client wrote: a binding receives the number that is written, before the coercion that only
	// changes the field, so every such write is rounded and kept between the limits first.
	private double Normalize(double value) => NumericRules.Normalize(value, Minimum, Maximum, DecimalPlaces);

	private string FormatValue(double value) => NumericText.Format(value, FormatString, DecimalPlaces, CurrentCulture);

	private void HandleValueChanged(double oldValue, double newValue)
	{
		UpdateText();
		UpdateSpinnerState();

		ValueChanged?.Invoke(this, new ValueChangedEventArgs(oldValue, newValue));

		(UIElementAutomationPeer.FromElement(this) as NumericUpDownAutomationPeer)?.RaiseValueChanged(oldValue, newValue);
	}

	private void HandleRangeChanged(bool minimumChanged)
	{
		if (minimumChanged)
			CoerceValue(MaximumProperty);

		CoerceValue(ValueProperty);
		UpdateSpinnerState();
	}

	private void HandleDecimalPlacesChanged()
	{
		CoerceValue(ValueProperty);
		UpdateText();
	}

	private void StartScrub(double x)
	{
		_scrub = new ScrubSession(Value, x, Minimum, Maximum, WrapAround, DecimalPlaces);

		SetValue(s_isScrubbingPropertyKey, true);
		ScrubStarted?.Invoke(this, EventArgs.Empty);
	}

	private void WarpCursor(ScrubSession scrub, Point local)
	{
		if (PresentationSource.FromVisual(this) is null)
			return;

		// The system may put the cursor somewhere other than the target, so the drag goes on from where the cursor stands.
		if (_primitives.TrySetCursorPosition(PointToScreen(local)) is { } landed)
			scrub.ConfirmWarp(PointFromScreen(landed).X);
	}

	private void FocusInput()
	{
		if (_input is null)
			return;

		_ = _input.Focus();
		_input.SelectAll();
	}

	private void StepBy(int direction, bool coarse)
	{
		CommitText();

		double size = NumericRules.EffectiveStep(coarse ? NumericRules.LargeStep(Increment, LargeIncrement) : Increment, DecimalPlaces);

		SetCurrentValue(ValueProperty, NumericRules.Step(Value, direction * size, Minimum, Maximum, WrapAround, DecimalPlaces));
	}

	// Reads the text of the box into the value. Text that equals what the field wrote is skipped, so a format that the field cannot read
	// back, such as one with units, never turns a click away into a change.
	private void CommitText()
	{
		if (_input is null)
			return;

		if (_input.Text != FormatValue(Value) && NumericText.TryParse(_input.Text, CurrentCulture, out double parsed))
			SetCurrentValue(ValueProperty, Normalize(parsed));

		UpdateText();
	}

	private bool RevertText()
	{
		if (_input is null || _input.Text == FormatValue(Value))
			return false;

		UpdateText();

		return true;
	}

	private void UpdateText()
	{
		if (_input is null)
			return;

		string text = FormatValue(Value);

		if (_input.Text != text)
			_input.Text = text;
	}

	// The repeat timing is the whole milliseconds of the two properties, given to each spinner button that is a RepeatButton.
	private void ApplyRepeatTiming()
	{
		foreach (ButtonBase? button in new[] { _increaseButton, _decreaseButton })
		{
			if (button is not RepeatButton repeat)
				continue;

			repeat.Delay = (int)RepeatDelay.TotalMilliseconds;
			repeat.Interval = (int)RepeatInterval.TotalMilliseconds;
		}
	}

	private void UpdateSpinnerState()
	{
		if (_increaseButton is not null)
			_increaseButton.IsEnabled = IsEnabled && (WrapAround || Value < Maximum);

		if (_decreaseButton is not null)
			_decreaseButton.IsEnabled = IsEnabled && (WrapAround || Value > Minimum);
	}

	private void AttachParts(TextBox? input, ButtonBase? increase, ButtonBase? decrease)
	{
		DetachParts();

		_input = input;
		_increaseButton = increase;
		_decreaseButton = decrease;

		if (_input is null)
		{
			MissingTemplateReporter.ReportMissingPart(this, InputPartName);
		}
		else
		{
			_input.PreviewTextInput += HandleInputTextInput;
			_input.LostKeyboardFocus += HandleInputLostKeyboardFocus;

			DataObject.AddPastingHandler(_input, HandleInputPasting);
			InputMethod.SetIsInputMethodEnabled(_input, false);

			UpdateText();
		}

		if (_increaseButton is not null)
			_increaseButton.Click += HandleIncreaseClick;

		if (_decreaseButton is not null)
			_decreaseButton.Click += HandleDecreaseClick;

		ApplyRepeatTiming();
		UpdateSpinnerState();
	}

	private void DetachParts()
	{
		if (_input is not null)
		{
			_input.PreviewTextInput -= HandleInputTextInput;
			_input.LostKeyboardFocus -= HandleInputLostKeyboardFocus;

			DataObject.RemovePastingHandler(_input, HandleInputPasting);
		}

		if (_increaseButton is not null)
			_increaseButton.Click -= HandleIncreaseClick;

		if (_decreaseButton is not null)
			_decreaseButton.Click -= HandleDecreaseClick;
	}

	private void HandleIncreaseClick(object sender, RoutedEventArgs e) => StepBy(+1, coarse: Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));

	private void HandleDecreaseClick(object sender, RoutedEventArgs e) => StepBy(-1, coarse: Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));

	// Keyboard focus leaves the text box for a toolbar, a menu, another window or another host without the logical focus leaving it, so the commit
	// follows the keyboard. The context menu of the box takes the focus and gives it back, and a commit there would rewrite the text that a paste
	// is about to go into.
	private void HandleInputLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		if (!IsInContextMenuOfInput(e.NewFocus))
			CommitText();
	}

	private bool IsInContextMenuOfInput(IInputElement? focus)
	{
		DependencyObject? current = focus as DependencyObject;

		while (current is not null)
		{
			if (current is ContextMenu menu)
				return ReferenceEquals(menu.PlacementTarget, _input);

			current = LogicalTreeHelper.GetParent(current) ?? (current is Visual ? VisualTreeHelper.GetParent(current) : null);
		}

		return false;
	}

	private void HandleInputTextInput(object sender, TextCompositionEventArgs e)
	{
		if (sender is not TextBox box || !NumericText.IsAcceptableWhileTyping(Proposed(box, e.Text), CurrentCulture, allowNegative: Minimum < 0.0))
			e.Handled = true;
	}

	private void HandleInputPasting(object sender, DataObjectPastingEventArgs e)
	{
		if (
			sender is not TextBox box
			|| e.DataObject.GetData(DataFormats.UnicodeText) is not string pasted
			|| !NumericText.TryParse(Proposed(box, pasted), CurrentCulture, out _)
		)
		{
			e.CancelCommand();
		}
	}

	// The text the box would hold once the input replaces its selection.
	private static string Proposed(TextBox box, string input) => box.Text.Remove(box.SelectionStart, box.SelectionLength).Insert(box.SelectionStart, input);
}
