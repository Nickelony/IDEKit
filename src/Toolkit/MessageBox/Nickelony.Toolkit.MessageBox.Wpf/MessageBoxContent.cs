using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Nickelony.Toolkit.Modal;
using PathShape = System.Windows.Shapes.Path;

namespace Nickelony.Toolkit.MessageBox.Wpf;

public sealed partial class MessageBoxContent : Control
{
	/// <summary>Identifies the <see cref="Message"/> dependency property.</summary>
	public static readonly DependencyProperty MessageProperty = Register<object?>(nameof(Message), null, changed: HandleMessageChanged);

	/// <summary>Identifies the <see cref="Icon"/> dependency property.</summary>
	public static readonly DependencyProperty IconProperty = Register(
		name: nameof(Icon),
		defaultValue: MessageBoxIcon.None,
		validate: IsDefined,
		changed: HandleIconChanged
	);

	/// <summary>Identifies the <see cref="IconImage"/> dependency property.</summary>
	public static readonly DependencyProperty IconImageProperty = Register<ImageSource?>(nameof(IconImage), null, changed: HandleIconChanged);

	/// <summary>
	/// Identifies the <see cref="CornerRadius"/> dependency property, which is the one of <see cref="Border"/>.
	/// </summary>
	public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(MessageBoxContent));

	/// <summary>Identifies the <see cref="IconWidth"/> dependency property.</summary>
	public static readonly DependencyProperty IconWidthProperty = Register(nameof(IconWidth), 32.0, IsFiniteNonNegative);

	/// <summary>Identifies the <see cref="IconHeight"/> dependency property.</summary>
	public static readonly DependencyProperty IconHeightProperty = Register(nameof(IconHeight), 32.0, IsFiniteNonNegative);

	/// <summary>Identifies the <see cref="MinButtonWidth"/> dependency property.</summary>
	public static readonly DependencyProperty MinButtonWidthProperty = Register(
		name: nameof(MinButtonWidth),
		defaultValue: 75.0,
		validate: IsFiniteNonNegative,
		changed: HandleButtonChanged
	);

	/// <summary>Identifies the <see cref="MinButtonHeight"/> dependency property.</summary>
	public static readonly DependencyProperty MinButtonHeightProperty = Register(
		name: nameof(MinButtonHeight),
		defaultValue: 23.0,
		validate: IsFiniteNonNegative,
		changed: HandleButtonChanged
	);

	/// <summary>Identifies the <see cref="MaxTextWidth"/> dependency property.</summary>
	public static readonly DependencyProperty MaxTextWidthProperty = Register(
		name: nameof(MaxTextWidth),
		defaultValue: 560.0,
		validate: IsPositive,
		changed: HandleMessageChanged
	);

	/// <summary>Identifies the <see cref="IconToMessageSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty IconToMessageSpacingProperty = Register(nameof(IconToMessageSpacing), 12.0, IsFiniteNonNegative);

	/// <summary>Identifies the <see cref="ButtonSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty ButtonSpacingProperty = Register(nameof(ButtonSpacing), 6.0, IsFiniteNonNegative);

	/// <summary>Identifies the <see cref="MinInputWidth"/> dependency property.</summary>
	public static readonly DependencyProperty MinInputWidthProperty = Register(
		name: nameof(MinInputWidth),
		defaultValue: 280.0,
		validate: IsFiniteNonNegative,
		changed: HandleInputChanged
	);

	/// <summary>Identifies the <see cref="MessageToInputSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty MessageToInputSpacingProperty = Register(nameof(MessageToInputSpacing), 12.0, IsFiniteNonNegative);

	private static readonly DependencyPropertyKey s_hasInputKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasInput),
		propertyType: typeof(bool),
		ownerType: typeof(MessageBoxContent),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="HasInput"/> dependency property.</summary>
	public static readonly DependencyProperty HasInputProperty = s_hasInputKey.DependencyProperty;

	/// <summary>Identifies the <see cref="MessagePanelToButtonsPanelSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty MessagePanelToButtonsPanelSpacingProperty = Register(
		nameof(MessagePanelToButtonsPanelSpacing),
		0.0,
		IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="MessagePanelPadding"/> dependency property.</summary>
	public static readonly DependencyProperty MessagePanelPaddingProperty = Register(nameof(MessagePanelPadding), new Thickness(20), IsNonNegative);

	/// <summary>Identifies the <see cref="ButtonsPanelPadding"/> dependency property.</summary>
	public static readonly DependencyProperty ButtonsPanelPaddingProperty = Register(nameof(ButtonsPanelPadding), new Thickness(12), IsNonNegative);

	/// <summary>Identifies the <see cref="ButtonsPanelBackground"/> dependency property.</summary>
	public static readonly DependencyProperty ButtonsPanelBackgroundProperty = Register<Brush?>(nameof(ButtonsPanelBackground), null);

	/// <summary>Identifies the <see cref="DialogContentOrientation"/> dependency property.</summary>
	public static readonly DependencyProperty DialogContentOrientationProperty = Register(
		nameof(DialogContentOrientation),
		Orientation.Vertical,
		IsDefined
	);

	/// <summary>Identifies the <see cref="MessagePanelOrientation"/> dependency property.</summary>
	public static readonly DependencyProperty MessagePanelOrientationProperty = Register(
		nameof(MessagePanelOrientation),
		Orientation.Horizontal,
		IsDefined
	);

	/// <summary>Identifies the <see cref="ButtonsPanelOrientation"/> dependency property.</summary>
	public static readonly DependencyProperty ButtonsPanelOrientationProperty = Register(
		nameof(ButtonsPanelOrientation),
		Orientation.Horizontal,
		IsDefined
	);

	/// <summary>Identifies the <see cref="HorizontalMessagePanelAlignment"/> dependency property.</summary>
	public static readonly DependencyProperty HorizontalMessagePanelAlignmentProperty = Register(
		nameof(HorizontalMessagePanelAlignment),
		HorizontalAlignment.Center,
		IsDefined
	);

	/// <summary>Identifies the <see cref="VerticalMessagePanelAlignment"/> dependency property.</summary>
	public static readonly DependencyProperty VerticalMessagePanelAlignmentProperty = Register(
		nameof(VerticalMessagePanelAlignment),
		VerticalAlignment.Center,
		IsDefined
	);

	/// <summary>Identifies the <see cref="HorizontalButtonsPanelAlignment"/> dependency property.</summary>
	public static readonly DependencyProperty HorizontalButtonsPanelAlignmentProperty = Register(
		nameof(HorizontalButtonsPanelAlignment),
		HorizontalAlignment.Right,
		IsDefined
	);

	/// <summary>Identifies the <see cref="VerticalButtonsPanelAlignment"/> dependency property.</summary>
	public static readonly DependencyProperty VerticalButtonsPanelAlignmentProperty = Register(
		nameof(VerticalButtonsPanelAlignment),
		VerticalAlignment.Center,
		IsDefined
	);

	/// <summary>Identifies the <see cref="HorizontalIconAlignment"/> dependency property.</summary>
	public static readonly DependencyProperty HorizontalIconAlignmentProperty = Register(
		nameof(HorizontalIconAlignment),
		HorizontalAlignment.Center,
		IsDefined
	);

	/// <summary>Identifies the <see cref="VerticalIconAlignment"/> dependency property.</summary>
	public static readonly DependencyProperty VerticalIconAlignmentProperty = Register(
		nameof(VerticalIconAlignment),
		VerticalAlignment.Center,
		IsDefined
	);

	/// <summary>Identifies the <see cref="HorizontalMessageAlignment"/> dependency property.</summary>
	public static readonly DependencyProperty HorizontalMessageAlignmentProperty = Register(
		nameof(HorizontalMessageAlignment),
		HorizontalAlignment.Center,
		IsDefined
	);

	/// <summary>Identifies the <see cref="VerticalMessageAlignment"/> dependency property.</summary>
	public static readonly DependencyProperty VerticalMessageAlignmentProperty = Register(
		nameof(VerticalMessageAlignment),
		VerticalAlignment.Center,
		IsDefined
	);

	/// <summary>Identifies the <see cref="HorizontalButtonContentAlignment"/> dependency property.</summary>
	public static readonly DependencyProperty HorizontalButtonContentAlignmentProperty = Register(
		name: nameof(HorizontalButtonContentAlignment),
		defaultValue: HorizontalAlignment.Center,
		validate: IsDefined,
		changed: HandleButtonChanged
	);

	/// <summary>Identifies the <see cref="VerticalButtonContentAlignment"/> dependency property.</summary>
	public static readonly DependencyProperty VerticalButtonContentAlignmentProperty = Register(
		name: nameof(VerticalButtonContentAlignment),
		defaultValue: VerticalAlignment.Center,
		validate: IsDefined,
		changed: HandleButtonChanged
	);

	static MessageBoxContent() =>
		DefaultStyleKeyProperty.OverrideMetadata(typeof(MessageBoxContent), new FrameworkPropertyMetadata(typeof(MessageBoxContent)));

	/// <summary>
	/// The message: text, which wraps at <see cref="MaxTextWidth"/>, or a control; defaults to <see langword="null"/>.
	/// </summary>
	public object? Message
	{
		get => GetValue(MessageProperty);
		set => SetValue(MessageProperty, value);
	}

	/// <summary>
	/// The icon beside the message; defaults to <see cref="MessageBoxIcon.None"/>, which leaves the room
	/// to the message.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined icon.</exception>
	public MessageBoxIcon Icon
	{
		get => (MessageBoxIcon)GetValue(IconProperty);
		set => SetValue(IconProperty, value);
	}

	/// <summary>
	/// An image shown in place of the glyph of the icon, even for a box without an icon;
	/// defaults to <see langword="null"/>.
	/// </summary>
	public ImageSource? IconImage
	{
		get => (ImageSource?)GetValue(IconImageProperty);
		set => SetValue(IconImageProperty, value);
	}

	/// <summary>The radius of the corners of the frame, which the default template gives its border.</summary>
	public CornerRadius CornerRadius
	{
		get => (CornerRadius)GetValue(CornerRadiusProperty);
		set => SetValue(CornerRadiusProperty, value);
	}

	/// <summary>The width of the icon area, and the size the system icon is loaded at; defaults to <c>32</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double IconWidth
	{
		get => (double)GetValue(IconWidthProperty);
		set => SetValue(IconWidthProperty, value);
	}

	/// <summary>
	/// The height of the icon area, and the size the system icon is loaded at; defaults to <c>32</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double IconHeight
	{
		get => (double)GetValue(IconHeightProperty);
		set => SetValue(IconHeightProperty, value);
	}

	/// <summary>The least width of a button; defaults to <c>75</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double MinButtonWidth
	{
		get => (double)GetValue(MinButtonWidthProperty);
		set => SetValue(MinButtonWidthProperty, value);
	}

	/// <summary>The least height of a button; defaults to <c>23</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double MinButtonHeight
	{
		get => (double)GetValue(MinButtonHeightProperty);
		set => SetValue(MinButtonHeightProperty, value);
	}

	/// <summary>
	/// The width at which a text message wraps; defaults to <c>560</c>, and a message that is no text ignores it.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is zero, negative or not a number.</exception>
	public double MaxTextWidth
	{
		get => (double)GetValue(MaxTextWidthProperty);
		set => SetValue(MaxTextWidthProperty, value);
	}

	/// <summary>
	/// Whether the box shows an input of the host below its message, so a style gives such a box another look.
	/// </summary>
	public bool HasInput => (bool)GetValue(HasInputProperty);

	/// <summary>
	/// The least width of the input, which a message of the check never exceeds either; defaults to <c>280</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double MinInputWidth
	{
		get => (double)GetValue(MinInputWidthProperty);
		set => SetValue(MinInputWidthProperty, value);
	}

	/// <summary>The space between the message and the input; defaults to <c>12</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double MessageToInputSpacing
	{
		get => (double)GetValue(MessageToInputSpacingProperty);
		set => SetValue(MessageToInputSpacingProperty, value);
	}

	/// <summary>The space between the icon and the message; defaults to <c>12</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double IconToMessageSpacing
	{
		get => (double)GetValue(IconToMessageSpacingProperty);
		set => SetValue(IconToMessageSpacingProperty, value);
	}

	/// <summary>The space between two buttons; defaults to <c>6</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double ButtonSpacing
	{
		get => (double)GetValue(ButtonSpacingProperty);
		set => SetValue(ButtonSpacingProperty, value);
	}

	/// <summary>The space between the message panel and the bar of the buttons; defaults to <c>0</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double MessagePanelToButtonsPanelSpacing
	{
		get => (double)GetValue(MessagePanelToButtonsPanelSpacingProperty);
		set => SetValue(MessagePanelToButtonsPanelSpacingProperty, value);
	}

	/// <summary>The space around the icon and the message together; defaults to <c>20</c> on every side.</summary>
	/// <exception cref="ArgumentException">A side of the assigned value is negative or not finite.</exception>
	public Thickness MessagePanelPadding
	{
		get => (Thickness)GetValue(MessagePanelPaddingProperty);
		set => SetValue(MessagePanelPaddingProperty, value);
	}

	/// <summary>The space around the buttons; defaults to <c>12</c> on every side.</summary>
	/// <exception cref="ArgumentException">A side of the assigned value is negative or not finite.</exception>
	public Thickness ButtonsPanelPadding
	{
		get => (Thickness)GetValue(ButtonsPanelPaddingProperty);
		set => SetValue(ButtonsPanelPaddingProperty, value);
	}

	/// <summary>
	/// The background of the bar behind the buttons, which the default theme takes
	/// from <see cref="MessageBoxResourceKeys"/>.
	/// </summary>
	public Brush? ButtonsPanelBackground
	{
		get => (Brush?)GetValue(ButtonsPanelBackgroundProperty);
		set => SetValue(ButtonsPanelBackgroundProperty, value);
	}

	/// <summary>
	/// The orientation of the message panel and the buttons; defaults to vertical, which puts the buttons below.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined orientation.</exception>
	public Orientation DialogContentOrientation
	{
		get => (Orientation)GetValue(DialogContentOrientationProperty);
		set => SetValue(DialogContentOrientationProperty, value);
	}

	/// <summary>
	/// The orientation of the icon and the message; defaults to horizontal, which puts the icon beside the message.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined orientation.</exception>
	public Orientation MessagePanelOrientation
	{
		get => (Orientation)GetValue(MessagePanelOrientationProperty);
		set => SetValue(MessagePanelOrientationProperty, value);
	}

	/// <summary>The orientation of the buttons; defaults to horizontal.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined orientation.</exception>
	public Orientation ButtonsPanelOrientation
	{
		get => (Orientation)GetValue(ButtonsPanelOrientationProperty);
		set => SetValue(ButtonsPanelOrientationProperty, value);
	}

	/// <summary>The horizontal alignment of the icon and the message together; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalMessagePanelAlignment
	{
		get => (HorizontalAlignment)GetValue(HorizontalMessagePanelAlignmentProperty);
		set => SetValue(HorizontalMessagePanelAlignmentProperty, value);
	}

	/// <summary>The vertical alignment of the icon and the message together; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalMessagePanelAlignment
	{
		get => (VerticalAlignment)GetValue(VerticalMessagePanelAlignmentProperty);
		set => SetValue(VerticalMessagePanelAlignmentProperty, value);
	}

	/// <summary>The horizontal alignment of the buttons; defaults to right.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalButtonsPanelAlignment
	{
		get => (HorizontalAlignment)GetValue(HorizontalButtonsPanelAlignmentProperty);
		set => SetValue(HorizontalButtonsPanelAlignmentProperty, value);
	}

	/// <summary>The vertical alignment of the buttons; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalButtonsPanelAlignment
	{
		get => (VerticalAlignment)GetValue(VerticalButtonsPanelAlignmentProperty);
		set => SetValue(VerticalButtonsPanelAlignmentProperty, value);
	}

	/// <summary>The horizontal alignment of the icon in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalIconAlignment
	{
		get => (HorizontalAlignment)GetValue(HorizontalIconAlignmentProperty);
		set => SetValue(HorizontalIconAlignmentProperty, value);
	}

	/// <summary>The vertical alignment of the icon in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalIconAlignment
	{
		get => (VerticalAlignment)GetValue(VerticalIconAlignmentProperty);
		set => SetValue(VerticalIconAlignmentProperty, value);
	}

	/// <summary>The horizontal alignment of the message in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalMessageAlignment
	{
		get => (HorizontalAlignment)GetValue(HorizontalMessageAlignmentProperty);
		set => SetValue(HorizontalMessageAlignmentProperty, value);
	}

	/// <summary>The vertical alignment of the message in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalMessageAlignment
	{
		get => (VerticalAlignment)GetValue(VerticalMessageAlignmentProperty);
		set => SetValue(VerticalMessageAlignmentProperty, value);
	}

	/// <summary>The horizontal alignment of the content of a button; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalButtonContentAlignment
	{
		get => (HorizontalAlignment)GetValue(HorizontalButtonContentAlignmentProperty);
		set => SetValue(HorizontalButtonContentAlignmentProperty, value);
	}

	/// <summary>The vertical alignment of the content of a button; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalButtonContentAlignment
	{
		get => (VerticalAlignment)GetValue(VerticalButtonContentAlignmentProperty);
		set => SetValue(VerticalButtonContentAlignmentProperty, value);
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		AttachParts(
			iconHost: GetTemplateChild(IconHostPartName) as FrameworkElement,
			iconGlyph: GetTemplateChild(IconGlyphPartName) as PathShape,
			iconPicture: GetTemplateChild(IconPicturePartName) as Image,
			messagePresenter: GetTemplateChild(MessagePartName) as ContentPresenter,
			inputPresenter: GetTemplateChild(InputPartName) as ContentPresenter,
			inputMessage: GetTemplateChild(InputMessagePartName) as TextBlock,
			buttonsPanel: GetTemplateChild(ButtonsPartName) as Panel
		);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new MessageBoxContentAutomationPeer(this);

	private static DependencyProperty Register<T>(
		string name,
		T defaultValue,
		Func<T, bool>? validate = null,
		PropertyChangedCallback? changed = null
	)
	{
		return DependencyProperty.Register(
			name,
			propertyType: typeof(T),
			ownerType: typeof(MessageBoxContent),
			typeMetadata: new FrameworkPropertyMetadata(defaultValue, changed),
			validateValueCallback: validate is null ? null : value => validate((T)value)
		);
	}

	private static void HandleMessageChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
		((MessageBoxContent)sender).UpdateMessage();

	private static void HandleInputChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
		((MessageBoxContent)sender).UpdateInputMessage();

	private static void HandleIconChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) => ((MessageBoxContent)sender).UpdateIcon();

	private static void HandleButtonChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
		((MessageBoxContent)sender).UpdateButtons();

	// The style key of a button, then MessageBoxResourceKeys.MessageBoxContentButtonStyle, looks up as a resource, and a button that
	// finds neither keeps the style of its button type. A local style value, even one from a key that finds nothing, would hide the host's implicit style,
	// so the style is set only once a key resolves.
	private void ApplyButtonStyle(Button button, string? styleKey)
	{
		void Resolve()
		{
			// The lookup starts at the content until the button loads, and then at the button, which reaches the resources of the owner window.
			FrameworkElement lookup = button.IsLoaded ? button : this;

			Style? desired =
				(styleKey is null ? null : lookup.TryFindResource(styleKey) as Style)
				?? lookup.TryFindResource(MessageBoxResourceKeys.MessageBoxContentButtonStyle) as Style;

			if (desired is not null)
				button.Style = desired;
		}

		Resolve();

		button.Loaded += (_, _) => Resolve();
	}

	private void SetHasInput(bool hasInput) => SetValue(s_hasInputKey, hasInput);

	/// <inheritdoc/>
	/// <remarks>
	/// The focus goes to the first control of the input that takes it, and a text box selects its text.
	/// </remarks>
	bool IModalContent.TryFocusInitial()
	{
		if (_input is null || FindFocusable(_input.Control) is not { } target)
			return false;

		// A window that is not active keeps the logical focus on the control and takes the keyboard focus when it activates.
		_ = target.Focus();

		(target as TextBox)?.SelectAll();

		return true;
	}

	private static UIElement? FindFocusable(DependencyObject root)
	{
		if (root is UIElement { Focusable: true, IsEnabled: true, IsVisible: true } element and not Control { IsTabStop: false })
			return element;

		int count = VisualTreeHelper.GetChildrenCount(root);

		for (int index = 0; index < count; index++)
		{
			if (FindFocusable(VisualTreeHelper.GetChild(root, index)) is { } found)
				return found;
		}

		return null;
	}

	// A change of text, password, selection or toggle bubbles up from the control of the host, whichever control raised it, and a handler that asks
	// for handled events too still hears a change that a control inside the control of the host already handled.
	private static Action ListenToChanges(FrameworkElement control, Action changed)
	{
		var routed = new RoutedEventHandler((_, _) => changed());
		var text = new TextChangedEventHandler((_, _) => changed());
		var selection = new SelectionChangedEventHandler((_, _) => changed());
		var value = new RoutedPropertyChangedEventHandler<double>((_, _) => changed());

		control.AddHandler(TextBoxBase.TextChangedEvent, text, handledEventsToo: true);
		control.AddHandler(PasswordBox.PasswordChangedEvent, routed, handledEventsToo: true);
		control.AddHandler(Selector.SelectionChangedEvent, selection, handledEventsToo: true);
		control.AddHandler(ToggleButton.CheckedEvent, routed, handledEventsToo: true);
		control.AddHandler(ToggleButton.UncheckedEvent, routed, handledEventsToo: true);
		control.AddHandler(ToggleButton.IndeterminateEvent, routed, handledEventsToo: true);
		control.AddHandler(RangeBase.ValueChangedEvent, value, handledEventsToo: true);

		return () =>
		{
			control.RemoveHandler(TextBoxBase.TextChangedEvent, text);
			control.RemoveHandler(PasswordBox.PasswordChangedEvent, routed);
			control.RemoveHandler(Selector.SelectionChangedEvent, selection);
			control.RemoveHandler(ToggleButton.CheckedEvent, routed);
			control.RemoveHandler(ToggleButton.UncheckedEvent, routed);
			control.RemoveHandler(ToggleButton.IndeterminateEvent, routed);
			control.RemoveHandler(RangeBase.ValueChangedEvent, value);
		};
	}

	/// <summary>Raises the click of a button the way a press would.</summary>
	internal static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

	// The box is a pane that holds a message, an input of the host and buttons, which the visual tree exposes as its children, and it is
	// named by its message when that is text, unless the host named it.
	private sealed class MessageBoxContentAutomationPeer(MessageBoxContent owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

		protected override string GetClassNameCore() => nameof(MessageBoxContent);

		protected override string GetNameCore()
		{
			string name = base.GetNameCore();

			return !string.IsNullOrEmpty(name) ? name : ((MessageBoxContent)Owner).Message as string ?? string.Empty;
		}
	}
}
