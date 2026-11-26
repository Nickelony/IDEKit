#if AVALONIA
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.Media;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Theming.Avalonia;
using Element = Avalonia.Controls.Control;
using PathShape = Avalonia.Controls.Shapes.Path;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Theming.Wpf;
using Element = System.Windows.FrameworkElement;
using PathShape = System.Windows.Shapes.Path;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// The icon, the message, an input of the host and the buttons of a message box, as a lookless control
/// that both presentations of the box show.
/// </summary>
/// <remarks>
/// <para>
/// The default template names these parts:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// <c>PART_IconHost</c> (a panel), <c>PART_IconGlyph</c> (a path) and <c>PART_IconPicture</c> (an image).
/// </description>
/// </item>
/// <item>
/// <description>
/// <c>PART_Message</c> (a content presenter) and <c>PART_Input</c> (a content presenter for the input of the host).
/// </description>
/// </item>
/// <item>
/// <description>
/// <c>PART_InputMessage</c> (a text block for the message of the check) and <c>PART_Buttons</c> (a panel).
/// </description>
/// </item>
/// </list>
/// <para>
/// A template that lacks a part leaves its behavior off, and one that lacks
/// <c>PART_Buttons</c> also logs one warning for the type, because a box with no buttons cannot answer.
/// The icon kind is a state: WPF templates trigger on <see cref="Icon"/>, and Avalonia themes
/// select the pseudo-classes <c>:question</c>, <c>:error</c>, <c>:warning</c> and <c>:information</c>.
/// <see cref="HasInput"/> is a state too, which WPF styles trigger on and Avalonia themes select as <c>:has-input</c>.
/// </para>
/// </remarks>
public sealed partial class MessageBoxContent
{
	internal const string IconHostPartName = "PART_IconHost";
	internal const string IconGlyphPartName = "PART_IconGlyph";
	internal const string IconPicturePartName = "PART_IconPicture";
	internal const string MessagePartName = "PART_Message";
	internal const string InputPartName = "PART_Input";
	internal const string InputMessagePartName = "PART_InputMessage";
	internal const string ButtonsPartName = "PART_Buttons";

	// A no-break space keeps the line of the message of the check while the message is empty, so the box does not grow when a message appears.
	private const string EmptyMessage = "\u00A0";

	private readonly List<Button> _buttons = [];

	private MessageBoxInput? _input;
	private Action? _stopListeningToInput;
	private Func<bool>? _cancel;
	private Action? _dismiss;

#if AVALONIA
	private IDisposable? _messageForeground;
#endif // AVALONIA

	private bool _isAnswered;

	/// <summary>The buttons of the box, left to right, which a test clicks.</summary>
	internal IReadOnlyList<Button> Buttons => _buttons;

	/// <summary>
	/// The parts of the applied template, which a test reads; each is <see langword="null"/> while the template
	/// lacks it.
	/// </summary>
	internal Element? IconHostPart { get; private set; }

	internal PathShape? IconGlyphPart { get; private set; }

	internal Image? IconPicturePart { get; private set; }

	internal ContentPresenter? MessagePart { get; private set; }

	internal ContentPresenter? InputPart { get; private set; }

	internal TextBlock? InputMessagePart { get; private set; }

	internal Panel? ButtonsPart { get; private set; }

	/// <summary>
	/// What the check of the input answered last: <see langword="null"/> when the input is acceptable,
	/// and otherwise its message, which is empty for a silent refusal.
	/// </summary>
	internal string? InputProblem { get; private set; }

	/// <summary>The button with the default role, or <see langword="null"/> when no button has it.</summary>
	internal Button? DefaultButton { get; private set; }

	/// <summary>Asks the host that shows the box to close it; the host sets it before it shows the box.</summary>
	internal Action? CloseHost { get; set; }

	/// <summary>
	/// Creates the buttons of the box, and answers the outcome of the first one that is chosen, once.
	/// </summary>
	/// <param name="buttons">The buttons, left to right.</param>
	/// <param name="answered">Receives the outcome when a button, Escape or <see cref="Dismiss"/> answers.</param>
	internal void SetButtons<TOutcome>(IReadOnlyList<MessageBoxButton<TOutcome>> buttons, Action<TOutcome> answered)
		where TOutcome : struct
	{
		DetachButtons();

		_buttons.Clear();

		DefaultButton = null;
		_isAnswered = false;

		TOutcome? cancel = null;

		foreach (MessageBoxButton<TOutcome> definition in buttons)
		{
			if (definition.Roles.HasFlag(ModalButtonRoles.Cancel))
				cancel ??= definition.Outcome;

			MessageBoxButton<TOutcome> captured = definition;
			Button button = CreateButton(captured.Content, captured.Roles, captured.StyleKey);

			button.Click += (_, _) =>
			{
				// A text box tells the box about a change after the change, so the default button asks the check again before it answers.
				if (ReferenceEquals(button, DefaultButton) && !AcceptsInput())
					return;

				Answer(captured.Outcome, closeHost: true);
			};

			if (captured.Roles.HasFlag(ModalButtonRoles.Default))
				DefaultButton ??= button;

			_buttons.Add(button);
		}

		_cancel = () =>
		{
			if (cancel is not { } outcome)
				return false;

			Answer(outcome, closeHost: true);

			return true;
		};

		_dismiss = () => Answer(cancel ?? default, closeHost: false);

		AddButtonsToPanel();
		Revalidate();

		void Answer(TOutcome outcome, bool closeHost)
		{
			if (_isAnswered)
				return;

			_isAnswered = true;

			answered(outcome);

			if (closeHost)
				CloseHost?.Invoke();

			// The control of the host leaves the box with its answer, so the host can show the same control in a box again.
			SetInput(null);
		}
	}

	/// <summary>
	/// Shows the input of the host below the message in place of the one that was there, and checks it.
	/// </summary>
	/// <param name="input">The input, or <see langword="null"/> to show none.</param>
	internal void SetInput(MessageBoxInput? input)
	{
		_stopListeningToInput?.Invoke();
		_stopListeningToInput = null;

		_input?.Attach(revalidate: null);
		_input = input;

		SetHasInput(input is not null);

		if (input is not null)
		{
			input.Attach(Revalidate);
			_stopListeningToInput = ListenToChanges(input.Control, Revalidate);
		}

		UpdateInput();
		Revalidate();
	}

	/// <summary>
	/// Runs the check of the input, then disables the default button and shows the message of the check while the input
	/// is refused.
	/// </summary>
	internal void Revalidate()
	{
		InputProblem = _input?.Validate?.Invoke();

		if (DefaultButton is not null)
			DefaultButton.IsEnabled = InputProblem is null;

		UpdateInputMessage();
	}

	/// <summary>Runs the check of the input and reports whether the input is acceptable.</summary>
	internal bool AcceptsInput()
	{
		Revalidate();
		return InputProblem is null;
	}

	/// <summary>Answers the outcome of the button with the cancel role, which is how Escape answers.</summary>
	/// <returns><see langword="false"/> when no button has the cancel role, so the box stays open.</returns>
	internal bool TryCancel() => _cancel?.Invoke() == true;

	/// <summary>
	/// Answers the outcome of the button with the cancel role, or the default outcome when none has it, for a box
	/// that closed without a choice.
	/// </summary>
	internal void Dismiss() => _dismiss?.Invoke();

#if !AVALONIA
	private static readonly DataTemplate s_buttonTextTemplate = CreateButtonTextTemplate();

	private static DataTemplate CreateButtonTextTemplate()
	{
		// An access text keeps the underscore of a label as the access key of the button, which a text block would draw.
		var text = new FrameworkElementFactory(typeof(AccessText));

		text.SetBinding(AccessText.TextProperty, new Binding());

		text.SetBinding(
			AccessText.ForegroundProperty,
			new Binding(nameof(Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) }
		);

		var template = new DataTemplate { VisualTree = text };

		template.Seal();

		return template;
	}
#endif // !AVALONIA

	private static bool IsFiniteNonNegative(double value) => double.IsFinite(value) && value >= 0.0;

	private static bool IsPositive(double value) => value > 0.0;

	private static bool IsNonNegative(Thickness value) =>
		IsFiniteNonNegative(value.Left) && IsFiniteNonNegative(value.Top) && IsFiniteNonNegative(value.Right) && IsFiniteNonNegative(value.Bottom);

	private static bool IsDefined<TEnum>(TEnum value)
		where TEnum : struct, Enum
	{
		return Enum.IsDefined(value);
	}

	private static void SetShown(Element element, bool shown)
	{
#if AVALONIA
		element.IsVisible = shown;
#else
		element.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
#endif // AVALONIA
	}

	private void AttachParts(
		Element? iconHost,
		PathShape? iconGlyph,
		Image? iconPicture,
		ContentPresenter? messagePresenter,
		ContentPresenter? inputPresenter,
		TextBlock? inputMessage,
		Panel? buttonsPanel
	)
	{
		DetachButtons();
		DetachInput();

		IconHostPart = iconHost;
		IconGlyphPart = iconGlyph;
		IconPicturePart = iconPicture;
		MessagePart = messagePresenter;
		InputPart = inputPresenter;
		InputMessagePart = inputMessage;
		ButtonsPart = buttonsPanel;

		if (buttonsPanel is null)
			MissingTemplateReporter.ReportMissingPart(this, ButtonsPartName);

		UpdateIcon();
		UpdateMessage();
		UpdateInput();
		UpdateInputMessage();
		AddButtonsToPanel();
	}

	// The buttons belong to this control and not to a template, so a template that is applied again takes them from the panel of the old one.
	private void DetachButtons() => ButtonsPart?.Children.Clear();

	// The control of the host belongs to this control as well, so the presenter of the old template lets go of it before a new one takes it.
	private void DetachInput()
	{
		if (InputPart is not null)
			InputPart.Content = null;
	}

	private void AddButtonsToPanel()
	{
		if (ButtonsPart is null)
			return;

		foreach (Button button in _buttons)
			ButtonsPart.Children.Add(button);
	}

	private void UpdateIcon()
	{
		bool hasImage = IconImage is not null;
		bool hasGlyph = !hasImage && Icon != MessageBoxIcon.None;

		if (IconHostPart is not null)
			SetShown(IconHostPart, hasImage || hasGlyph);

		if (IconGlyphPart is not null)
			SetShown(IconGlyphPart, hasGlyph);

		if (IconPicturePart is not null)
		{
			IconPicturePart.Source = IconImage;
			SetShown(IconPicturePart, hasImage);
		}
	}

	// A text message wraps at the maximum text width, and any other object is shown as it is.
	private void UpdateMessage()
	{
		if (MessagePart is null)
			return;

#if AVALONIA
		// The text block that leaves stays subscribed to the foreground of the content until its subscription is released.
		_messageForeground?.Dispose();
		_messageForeground = null;
#endif // AVALONIA

		MessagePart.Content = Message is string text ? CreateMessageText(text) : Message;
	}

	// The text draws with the foreground of the content, bound to it because a text block that inherits its foreground takes the one that an implicit
	// TextBlock style of the host sets.
	private TextBlock CreateMessageText(string text)
	{
		var block = new TextBlock
		{
			Text = text,
			TextWrapping = TextWrapping.Wrap,
			MaxWidth = MaxTextWidth,
		};

#if AVALONIA
		_messageForeground = block.Bind(TextBlock.ForegroundProperty, this.GetObservable(ForegroundProperty));
#else
		block.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Foreground)) { Source = this });
#endif // AVALONIA

		return block;
	}

	private void UpdateInput()
	{
		if (InputPart is not null)
			InputPart.Content = _input?.Control;
	}

	// The message of the check keeps its line while the input has a check, so the box keeps its size as the message comes and goes. A message is
	// never wider than the least width of the input, so a long message wraps and never widens the box.
	private void UpdateInputMessage()
	{
		if (InputMessagePart is null)
			return;

		SetShown(InputMessagePart, _input?.Validate is not null);

		bool hasProblem = !string.IsNullOrEmpty(InputProblem);

		InputMessagePart.Text = hasProblem ? InputProblem : EmptyMessage;
		InputMessagePart.MaxWidth = MinInputWidth > 0.0 ? MinInputWidth : double.PositiveInfinity;

		// A text block of a template is raw to automation, and the blank line that holds the room of the message says nothing, so the text block is a
		// live region that joins the content view only while it holds a message, which a screen reader then announces.
		AutomationProperties.SetLiveSetting(InputMessagePart, AutomationLiveSetting.Polite);

#if AVALONIA
		AutomationProperties.SetAccessibilityView(InputMessagePart, hasProblem ? AccessibilityView.Content : AccessibilityView.Raw);
#else
		// The text block of the default template joins the views by its own peer, and a WPF live region announces a change only when that peer raises
		// one, which it can once a client has asked for the peer.
		if (hasProblem)
			UIElementAutomationPeer.FromElement(InputMessagePart)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
#endif // AVALONIA
	}

	private void UpdateButtons()
	{
		foreach (Button button in _buttons)
			ApplyButtonMetrics(button);
	}

	private void ApplyButtonMetrics(Button button)
	{
		button.MinWidth = MinButtonWidth;
		button.MinHeight = MinButtonHeight;
		button.HorizontalContentAlignment = HorizontalButtonContentAlignment;
		button.VerticalContentAlignment = VerticalButtonContentAlignment;
	}

#if AVALONIA
	// A single underscore marks the access key of the next character and is not part of the name, and a double underscore stands for one underscore.
	private static string RemoveAccessKeyMarkers(string label)
	{
		var name = new System.Text.StringBuilder(label.Length);

		for (int index = 0; index < label.Length; index++)
		{
			if (label[index] != '_')
			{
				_ = name.Append(label[index]);
			}
			else if (index + 1 < label.Length && label[index + 1] == '_')
			{
				_ = name.Append('_');
				index++;
			}
		}

		return name.ToString();
	}
#endif // AVALONIA

	private Button CreateButton(object content, ModalButtonRoles roles, string? styleKey)
	{
		var button = new Button
		{
			Content = content,
			IsDefault = roles.HasFlag(ModalButtonRoles.Default),
			IsCancel = roles.HasFlag(ModalButtonRoles.Cancel),
		};

		ApplyButtonMetrics(button);
		ApplyButtonStyle(button, styleKey);

#if !AVALONIA
		// A text block that inherits its foreground takes the one that an implicit TextBlock style of the host sets, so the label gets one that binds the button.
		if (content is string)
			button.ContentTemplate = s_buttonTextTemplate;
#endif // !AVALONIA

#if AVALONIA
		// Avalonia reads the name of a button from its content as written, so the underscore of an access key would be read out.
		if (content is string label)
			AutomationProperties.SetName(button, RemoveAccessKeyMarkers(label));
#endif // AVALONIA

		return button;
	}
}
