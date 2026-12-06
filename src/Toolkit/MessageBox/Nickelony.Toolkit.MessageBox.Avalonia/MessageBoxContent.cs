using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Theming.Avalonia;
using PathShape = Avalonia.Controls.Shapes.Path;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

public sealed partial class MessageBoxContent : TemplatedControl
{
	/// <summary>Identifies the <see cref="Message"/> styled property.</summary>
	public static readonly StyledProperty<object?> MessageProperty = AvaloniaProperty.Register<MessageBoxContent, object?>(nameof(Message));

	/// <summary>Identifies the <see cref="Icon"/> styled property.</summary>
	public static readonly StyledProperty<MessageBoxIcon> IconProperty = AvaloniaProperty.Register<MessageBoxContent, MessageBoxIcon>(
		nameof(Icon),
		MessageBoxIcon.None,
		validate: IsDefined
	);

	/// <summary>Identifies the <see cref="IconImage"/> styled property.</summary>
	public static readonly StyledProperty<IImage?> IconImageProperty = AvaloniaProperty.Register<MessageBoxContent, IImage?>(nameof(IconImage));

	/// <summary>Identifies the <see cref="IconWidth"/> styled property.</summary>
	public static readonly StyledProperty<double> IconWidthProperty = AvaloniaProperty.Register<MessageBoxContent, double>(
		nameof(IconWidth),
		32.0,
		validate: IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="IconHeight"/> styled property.</summary>
	public static readonly StyledProperty<double> IconHeightProperty = AvaloniaProperty.Register<MessageBoxContent, double>(
		nameof(IconHeight),
		32.0,
		validate: IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="MinButtonWidth"/> styled property.</summary>
	public static readonly StyledProperty<double> MinButtonWidthProperty = AvaloniaProperty.Register<MessageBoxContent, double>(
		nameof(MinButtonWidth),
		100.0,
		validate: IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="MinButtonHeight"/> styled property.</summary>
	public static readonly StyledProperty<double> MinButtonHeightProperty = AvaloniaProperty.Register<MessageBoxContent, double>(
		nameof(MinButtonHeight),
		0.0,
		validate: IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="MaxTextWidth"/> styled property.</summary>
	public static readonly StyledProperty<double> MaxTextWidthProperty = AvaloniaProperty.Register<MessageBoxContent, double>(
		nameof(MaxTextWidth),
		560.0,
		validate: IsPositive
	);

	/// <summary>Identifies the <see cref="IconToMessageSpacing"/> styled property.</summary>
	public static readonly StyledProperty<double> IconToMessageSpacingProperty = AvaloniaProperty.Register<MessageBoxContent, double>(
		nameof(IconToMessageSpacing),
		16.0,
		validate: IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="ButtonSpacing"/> styled property.</summary>
	public static readonly StyledProperty<double> ButtonSpacingProperty = AvaloniaProperty.Register<MessageBoxContent, double>(
		nameof(ButtonSpacing),
		8.0,
		validate: IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="MinInputWidth"/> styled property.</summary>
	public static readonly StyledProperty<double> MinInputWidthProperty = AvaloniaProperty.Register<MessageBoxContent, double>(
		nameof(MinInputWidth),
		320.0,
		validate: IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="MessageToInputSpacing"/> styled property.</summary>
	public static readonly StyledProperty<double> MessageToInputSpacingProperty = AvaloniaProperty.Register<MessageBoxContent, double>(
		nameof(MessageToInputSpacing),
		12.0,
		validate: IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="HasInput"/> direct property.</summary>
	public static readonly DirectProperty<MessageBoxContent, bool> HasInputProperty = AvaloniaProperty.RegisterDirect<MessageBoxContent, bool>(
		nameof(HasInput),
		content => content.HasInput
	);

	/// <summary>Identifies the <see cref="MessagePanelToButtonsPanelSpacing"/> styled property.</summary>
	public static readonly StyledProperty<double> MessagePanelToButtonsPanelSpacingProperty = AvaloniaProperty.Register<MessageBoxContent, double>(
		nameof(MessagePanelToButtonsPanelSpacing),
		0.0,
		validate: IsFiniteNonNegative
	);

	/// <summary>Identifies the <see cref="MessagePanelPadding"/> styled property.</summary>
	public static readonly StyledProperty<Thickness> MessagePanelPaddingProperty = AvaloniaProperty.Register<MessageBoxContent, Thickness>(
		nameof(MessagePanelPadding),
		new Thickness(20),
		validate: IsNonNegative
	);

	/// <summary>Identifies the <see cref="ButtonsPanelPadding"/> styled property.</summary>
	public static readonly StyledProperty<Thickness> ButtonsPanelPaddingProperty = AvaloniaProperty.Register<MessageBoxContent, Thickness>(
		nameof(ButtonsPanelPadding),
		new Thickness(12),
		validate: IsNonNegative
	);

	/// <summary>Identifies the <see cref="ButtonsPanelBackground"/> styled property.</summary>
	public static readonly StyledProperty<IBrush?> ButtonsPanelBackgroundProperty = AvaloniaProperty.Register<MessageBoxContent, IBrush?>(
		nameof(ButtonsPanelBackground)
	);

	/// <summary>Identifies the <see cref="DialogContentOrientation"/> styled property.</summary>
	public static readonly StyledProperty<Orientation> DialogContentOrientationProperty = AvaloniaProperty.Register<MessageBoxContent, Orientation>(
		nameof(DialogContentOrientation),
		Orientation.Vertical,
		validate: IsDefined
	);

	/// <summary>Identifies the <see cref="MessagePanelOrientation"/> styled property.</summary>
	public static readonly StyledProperty<Orientation> MessagePanelOrientationProperty = AvaloniaProperty.Register<MessageBoxContent, Orientation>(
		nameof(MessagePanelOrientation),
		Orientation.Horizontal,
		validate: IsDefined
	);

	/// <summary>Identifies the <see cref="ButtonsPanelOrientation"/> styled property.</summary>
	public static readonly StyledProperty<Orientation> ButtonsPanelOrientationProperty = AvaloniaProperty.Register<MessageBoxContent, Orientation>(
		nameof(ButtonsPanelOrientation),
		Orientation.Horizontal,
		validate: IsDefined
	);

	/// <summary>Identifies the <see cref="HorizontalMessagePanelAlignment"/> styled property.</summary>
	public static readonly StyledProperty<HorizontalAlignment> HorizontalMessagePanelAlignmentProperty = AvaloniaProperty.Register<
		MessageBoxContent,
		HorizontalAlignment
	>(nameof(HorizontalMessagePanelAlignment), HorizontalAlignment.Center, validate: IsDefined);

	/// <summary>Identifies the <see cref="VerticalMessagePanelAlignment"/> styled property.</summary>
	public static readonly StyledProperty<VerticalAlignment> VerticalMessagePanelAlignmentProperty = AvaloniaProperty.Register<
		MessageBoxContent,
		VerticalAlignment
	>(nameof(VerticalMessagePanelAlignment), VerticalAlignment.Center, validate: IsDefined);

	/// <summary>Identifies the <see cref="HorizontalButtonsPanelAlignment"/> styled property.</summary>
	public static readonly StyledProperty<HorizontalAlignment> HorizontalButtonsPanelAlignmentProperty = AvaloniaProperty.Register<
		MessageBoxContent,
		HorizontalAlignment
	>(nameof(HorizontalButtonsPanelAlignment), HorizontalAlignment.Right, validate: IsDefined);

	/// <summary>Identifies the <see cref="VerticalButtonsPanelAlignment"/> styled property.</summary>
	public static readonly StyledProperty<VerticalAlignment> VerticalButtonsPanelAlignmentProperty = AvaloniaProperty.Register<
		MessageBoxContent,
		VerticalAlignment
	>(nameof(VerticalButtonsPanelAlignment), VerticalAlignment.Center, validate: IsDefined);

	/// <summary>Identifies the <see cref="HorizontalIconAlignment"/> styled property.</summary>
	public static readonly StyledProperty<HorizontalAlignment> HorizontalIconAlignmentProperty = AvaloniaProperty.Register<
		MessageBoxContent,
		HorizontalAlignment
	>(nameof(HorizontalIconAlignment), HorizontalAlignment.Center, validate: IsDefined);

	/// <summary>Identifies the <see cref="VerticalIconAlignment"/> styled property.</summary>
	public static readonly StyledProperty<VerticalAlignment> VerticalIconAlignmentProperty = AvaloniaProperty.Register<
		MessageBoxContent,
		VerticalAlignment
	>(nameof(VerticalIconAlignment), VerticalAlignment.Center, validate: IsDefined);

	/// <summary>Identifies the <see cref="HorizontalMessageAlignment"/> styled property.</summary>
	public static readonly StyledProperty<HorizontalAlignment> HorizontalMessageAlignmentProperty = AvaloniaProperty.Register<
		MessageBoxContent,
		HorizontalAlignment
	>(nameof(HorizontalMessageAlignment), HorizontalAlignment.Center, validate: IsDefined);

	/// <summary>Identifies the <see cref="VerticalMessageAlignment"/> styled property.</summary>
	public static readonly StyledProperty<VerticalAlignment> VerticalMessageAlignmentProperty = AvaloniaProperty.Register<
		MessageBoxContent,
		VerticalAlignment
	>(nameof(VerticalMessageAlignment), VerticalAlignment.Center, validate: IsDefined);

	/// <summary>Identifies the <see cref="HorizontalButtonContentAlignment"/> styled property.</summary>
	public static readonly StyledProperty<HorizontalAlignment> HorizontalButtonContentAlignmentProperty = AvaloniaProperty.Register<
		MessageBoxContent,
		HorizontalAlignment
	>(nameof(HorizontalButtonContentAlignment), HorizontalAlignment.Center, validate: IsDefined);

	/// <summary>Identifies the <see cref="VerticalButtonContentAlignment"/> styled property.</summary>
	public static readonly StyledProperty<VerticalAlignment> VerticalButtonContentAlignmentProperty = AvaloniaProperty.Register<
		MessageBoxContent,
		VerticalAlignment
	>(nameof(VerticalButtonContentAlignment), VerticalAlignment.Center, validate: IsDefined);

	private bool _hasInput;

	static MessageBoxContent()
	{
		MinInputWidthProperty.Changed.AddClassHandler<MessageBoxContent>((content, _) => content.UpdateInputMessage());
		MessageProperty.Changed.AddClassHandler<MessageBoxContent>((content, _) => content.UpdateMessage());
		MaxTextWidthProperty.Changed.AddClassHandler<MessageBoxContent>((content, _) => content.UpdateMessage());
		IconProperty.Changed.AddClassHandler<MessageBoxContent>((content, _) => content.HandleIconChanged());
		IconImageProperty.Changed.AddClassHandler<MessageBoxContent>((content, _) => content.UpdateIcon());
		MinButtonWidthProperty.Changed.AddClassHandler<MessageBoxContent>((content, _) => content.UpdateButtons());
		MinButtonHeightProperty.Changed.AddClassHandler<MessageBoxContent>((content, _) => content.UpdateButtons());
		HorizontalButtonContentAlignmentProperty.Changed.AddClassHandler<MessageBoxContent>((content, _) => content.UpdateButtons());
		VerticalButtonContentAlignmentProperty.Changed.AddClassHandler<MessageBoxContent>((content, _) => content.UpdateButtons());
	}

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
		get => GetValue(IconProperty);
		set => SetValue(IconProperty, value);
	}

	/// <summary>
	/// An image shown in place of the glyph of the icon, even for a box without an icon;
	/// defaults to <see langword="null"/>.
	/// </summary>
	public IImage? IconImage
	{
		get => GetValue(IconImageProperty);
		set => SetValue(IconImageProperty, value);
	}

	/// <summary>The width of the icon area; defaults to <c>32</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double IconWidth
	{
		get => GetValue(IconWidthProperty);
		set => SetValue(IconWidthProperty, value);
	}

	/// <summary>The height of the icon area; defaults to <c>32</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double IconHeight
	{
		get => GetValue(IconHeightProperty);
		set => SetValue(IconHeightProperty, value);
	}

	/// <summary>The least width of a button; defaults to <c>100</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double MinButtonWidth
	{
		get => GetValue(MinButtonWidthProperty);
		set => SetValue(MinButtonWidthProperty, value);
	}

	/// <summary>The least height of a button; defaults to <c>0</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double MinButtonHeight
	{
		get => GetValue(MinButtonHeightProperty);
		set => SetValue(MinButtonHeightProperty, value);
	}

	/// <summary>
	/// The width at which a text message wraps; defaults to <c>560</c>, and a message that is no text ignores it.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is zero, negative or not a number.</exception>
	public double MaxTextWidth
	{
		get => GetValue(MaxTextWidthProperty);
		set => SetValue(MaxTextWidthProperty, value);
	}

	/// <summary>
	/// Whether the box shows an input of the host below its message, so a style gives such a box another look.
	/// </summary>
	public bool HasInput => _hasInput;

	/// <summary>
	/// The least width of the input, which a message of the check never exceeds either; defaults to <c>320</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double MinInputWidth
	{
		get => GetValue(MinInputWidthProperty);
		set => SetValue(MinInputWidthProperty, value);
	}

	/// <summary>The space between the message and the input; defaults to <c>12</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double MessageToInputSpacing
	{
		get => GetValue(MessageToInputSpacingProperty);
		set => SetValue(MessageToInputSpacingProperty, value);
	}

	/// <summary>The space between the icon and the message; defaults to <c>16</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double IconToMessageSpacing
	{
		get => GetValue(IconToMessageSpacingProperty);
		set => SetValue(IconToMessageSpacingProperty, value);
	}

	/// <summary>The space between two buttons; defaults to <c>8</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double ButtonSpacing
	{
		get => GetValue(ButtonSpacingProperty);
		set => SetValue(ButtonSpacingProperty, value);
	}

	/// <summary>The space between the message panel and the bar of the buttons; defaults to <c>0</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is negative or not finite.</exception>
	public double MessagePanelToButtonsPanelSpacing
	{
		get => GetValue(MessagePanelToButtonsPanelSpacingProperty);
		set => SetValue(MessagePanelToButtonsPanelSpacingProperty, value);
	}

	/// <summary>The space around the icon and the message together; defaults to <c>20</c> on every side.</summary>
	/// <exception cref="ArgumentException">A side of the assigned value is negative or not finite.</exception>
	public Thickness MessagePanelPadding
	{
		get => GetValue(MessagePanelPaddingProperty);
		set => SetValue(MessagePanelPaddingProperty, value);
	}

	/// <summary>The space around the buttons; defaults to <c>12</c> on every side.</summary>
	/// <exception cref="ArgumentException">A side of the assigned value is negative or not finite.</exception>
	public Thickness ButtonsPanelPadding
	{
		get => GetValue(ButtonsPanelPaddingProperty);
		set => SetValue(ButtonsPanelPaddingProperty, value);
	}

	/// <summary>
	/// The background of the bar behind the buttons, which the default theme takes
	/// from <see cref="MessageBoxResourceKeys"/>.
	/// </summary>
	public IBrush? ButtonsPanelBackground
	{
		get => GetValue(ButtonsPanelBackgroundProperty);
		set => SetValue(ButtonsPanelBackgroundProperty, value);
	}

	/// <summary>
	/// The orientation of the message panel and the buttons; defaults to vertical, which puts the buttons below.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined orientation.</exception>
	public Orientation DialogContentOrientation
	{
		get => GetValue(DialogContentOrientationProperty);
		set => SetValue(DialogContentOrientationProperty, value);
	}

	/// <summary>
	/// The orientation of the icon and the message; defaults to horizontal, which puts the icon beside the message.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined orientation.</exception>
	public Orientation MessagePanelOrientation
	{
		get => GetValue(MessagePanelOrientationProperty);
		set => SetValue(MessagePanelOrientationProperty, value);
	}

	/// <summary>The orientation of the buttons; defaults to horizontal.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined orientation.</exception>
	public Orientation ButtonsPanelOrientation
	{
		get => GetValue(ButtonsPanelOrientationProperty);
		set => SetValue(ButtonsPanelOrientationProperty, value);
	}

	/// <summary>The horizontal alignment of the icon and the message together; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalMessagePanelAlignment
	{
		get => GetValue(HorizontalMessagePanelAlignmentProperty);
		set => SetValue(HorizontalMessagePanelAlignmentProperty, value);
	}

	/// <summary>The vertical alignment of the icon and the message together; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalMessagePanelAlignment
	{
		get => GetValue(VerticalMessagePanelAlignmentProperty);
		set => SetValue(VerticalMessagePanelAlignmentProperty, value);
	}

	/// <summary>The horizontal alignment of the buttons; defaults to right.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalButtonsPanelAlignment
	{
		get => GetValue(HorizontalButtonsPanelAlignmentProperty);
		set => SetValue(HorizontalButtonsPanelAlignmentProperty, value);
	}

	/// <summary>The vertical alignment of the buttons; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalButtonsPanelAlignment
	{
		get => GetValue(VerticalButtonsPanelAlignmentProperty);
		set => SetValue(VerticalButtonsPanelAlignmentProperty, value);
	}

	/// <summary>The horizontal alignment of the icon in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalIconAlignment
	{
		get => GetValue(HorizontalIconAlignmentProperty);
		set => SetValue(HorizontalIconAlignmentProperty, value);
	}

	/// <summary>The vertical alignment of the icon in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalIconAlignment
	{
		get => GetValue(VerticalIconAlignmentProperty);
		set => SetValue(VerticalIconAlignmentProperty, value);
	}

	/// <summary>The horizontal alignment of the message in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalMessageAlignment
	{
		get => GetValue(HorizontalMessageAlignmentProperty);
		set => SetValue(HorizontalMessageAlignmentProperty, value);
	}

	/// <summary>The vertical alignment of the message in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalMessageAlignment
	{
		get => GetValue(VerticalMessageAlignmentProperty);
		set => SetValue(VerticalMessageAlignmentProperty, value);
	}

	/// <summary>The horizontal alignment of the content of a button; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalButtonContentAlignment
	{
		get => GetValue(HorizontalButtonContentAlignmentProperty);
		set => SetValue(HorizontalButtonContentAlignmentProperty, value);
	}

	/// <summary>The vertical alignment of the content of a button; defaults to center.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalButtonContentAlignment
	{
		get => GetValue(VerticalButtonContentAlignmentProperty);
		set => SetValue(VerticalButtonContentAlignmentProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		AttachParts(
			iconHost: e.NameScope.Find<Control>(IconHostPartName),
			iconGlyph: e.NameScope.Find<PathShape>(IconGlyphPartName),
			iconPicture: e.NameScope.Find<Image>(IconPicturePartName),
			messagePresenter: e.NameScope.Find<ContentPresenter>(MessagePartName),
			inputPresenter: e.NameScope.Find<ContentPresenter>(InputPartName),
			inputMessage: e.NameScope.Find<TextBlock>(InputMessagePartName),
			buttonsPanel: e.NameScope.Find<Panel>(ButtonsPartName)
		);

		UpdateIconPseudoClasses();
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, MessageBoxResourceKeys.ThemeUri);
	}

	private void SetHasInput(bool hasInput)
	{
		SetAndRaise(HasInputProperty, ref _hasInput, hasInput);
		PseudoClasses.Set(":has-input", hasInput);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The focus goes to the first control of the input that takes it, and a text box selects its text.
	/// </remarks>
	bool IModalContent.TryFocusInitial()
	{
		if (_input is null || FindFocusable(_input.Control) is not { } target)
			return false;

		_ = target.Focus(NavigationMethod.Tab);

		(target as TextBox)?.SelectAll();

		return true;
	}

	private static InputElement? FindFocusable(Visual root)
	{
		if (root is InputElement { Focusable: true, IsTabStop: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } element)
			return element;

		foreach (Visual child in root.GetVisualChildren())
		{
			if (FindFocusable(child) is { } found)
				return found;
		}

		return null;
	}

	// A change of text, selection or toggle bubbles up from the control of the host, whichever control raised it, and a handler that asks for
	// handled events too still hears a change that a control inside the control of the host already handled.
	private static Action ListenToChanges(Control control, Action changed)
	{
		EventHandler<TextChangedEventArgs> text = (_, _) => changed();
		EventHandler<SelectionChangedEventArgs> selection = (_, _) => changed();
		EventHandler<RoutedEventArgs> toggle = (_, _) => changed();

		control.AddHandler(routedEvent: TextBox.TextChangedEvent, handler: text, routes: RoutingStrategies.Bubble, handledEventsToo: true);

		control.AddHandler(
			routedEvent: SelectingItemsControl.SelectionChangedEvent,
			handler: selection,
			routes: RoutingStrategies.Bubble,
			handledEventsToo: true
		);

		control.AddHandler(
			routedEvent: ToggleButton.IsCheckedChangedEvent,
			handler: toggle,
			routes: RoutingStrategies.Bubble,
			handledEventsToo: true
		);

		return () =>
		{
			control.RemoveHandler(TextBox.TextChangedEvent, text);
			control.RemoveHandler(SelectingItemsControl.SelectionChangedEvent, selection);
			control.RemoveHandler(ToggleButton.IsCheckedChangedEvent, toggle);
		};
	}

	private void HandleIconChanged()
	{
		UpdateIconPseudoClasses();
		UpdateIcon();
	}

	private void UpdateIconPseudoClasses()
	{
		PseudoClasses.Set(":question", Icon == MessageBoxIcon.Question);
		PseudoClasses.Set(":error", Icon == MessageBoxIcon.Error);
		PseudoClasses.Set(":warning", Icon == MessageBoxIcon.Warning);
		PseudoClasses.Set(":information", Icon == MessageBoxIcon.Information);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new MessageBoxContentAutomationPeer(this);

	// The key of the content is a style class of every button, and the key of one button adds its own space-separated classes.
	private static void ApplyButtonStyle(Button button, string? styleKey)
	{
		button.Classes.Add(MessageBoxResourceKeys.MessageBoxContentButtonStyleClass);

		if (styleKey is not null)
			button.Classes.AddRange(styleKey.Split(' ', StringSplitOptions.RemoveEmptyEntries));
	}

	/// <summary>Raises the click of a button the way a press would.</summary>
	internal static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

	// The box is a pane that holds a message, an input of the host and buttons, which the visual tree exposes as its children, and it is
	// named by its message when that is text, unless the host named it.
	private sealed class MessageBoxContentAutomationPeer(MessageBoxContent owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

		protected override string GetClassNameCore() => nameof(MessageBoxContent);

		protected override string? GetNameCore()
		{
			string? name = base.GetNameCore();

			return !string.IsNullOrEmpty(name) ? name : ((MessageBoxContent)Owner).Message as string;
		}
	}
}
