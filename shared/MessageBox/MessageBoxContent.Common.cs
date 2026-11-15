#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Element = Avalonia.Controls.Control;
using PathShape = Avalonia.Controls.Shapes.Path;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Element = System.Windows.FrameworkElement;
using PathShape = System.Windows.Shapes.Path;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// The icon, the message, an input of the host and the buttons of a message box, as a lookless control that both presentations of the box show.
/// </summary>
/// <remarks>
/// <para>
/// The default template names these parts: <c>PART_IconHost</c> (a panel), <c>PART_IconGlyph</c> (a path),
/// <c>PART_IconPicture</c> (an image), <c>PART_Message</c> (a content presenter), <c>PART_Input</c> (a content presenter for the input of the host),
/// <c>PART_InputMessage</c> (a text block for the message of the check of the input) and <c>PART_Buttons</c> (a panel). A template that lacks a part
/// leaves its behavior off, and one that lacks <c>PART_Buttons</c> also logs one warning for the type, because a box with no buttons cannot answer.
/// </para>
/// <para>
/// The icon kind is a state: WPF templates trigger on <see cref="Icon"/>,
/// and Avalonia themes select the pseudo-classes <c>:question</c>, <c>:error</c>, <c>:warning</c> and <c>:information</c>.
/// <see cref="HasInput"/> is a state too, which WPF styles trigger on and Avalonia themes select as <c>:has-input</c>.
/// </para>
/// <para>
/// A look is a key of <see cref="MessageBoxResourceKeys"/> or a property of this control, and a host sets either one for every box, or for one box
/// in <see cref="MessageBoxWindowOptions.ConfigureContent"/>.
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

	private Element? _iconHost;
	private PathShape? _iconGlyph;
	private Image? _iconPicture;
	private ContentPresenter? _messagePresenter;
	private TextBlock? _inputMessage;
	private ContentPresenter? _inputPresenter;
	private Panel? _buttonsPanel;

	private MessageBoxInput? _input;
	private Action? _stopListeningToInput;
	private string? _inputProblem;

	private Func<bool>? _cancel;
	private Action? _dismiss;
	private Button? _defaultButton;
	private bool _isAnswered;

	/// <summary>The buttons of the box, left to right, which a test clicks.</summary>
	internal IReadOnlyList<Button> Buttons => _buttons;

	/// <summary>The parts of the applied template, which a test reads; each is <see langword="null"/> while the template lacks it.</summary>
	internal Element? IconHostPart => _iconHost;

	internal PathShape? IconGlyphPart => _iconGlyph;

	internal Image? IconPicturePart => _iconPicture;

	internal ContentPresenter? MessagePart => _messagePresenter;

	internal ContentPresenter? InputPart => _inputPresenter;

	internal TextBlock? InputMessagePart => _inputMessage;

	internal Panel? ButtonsPart => _buttonsPanel;

	/// <summary>
	/// What the check of the input answered last: <see langword="null"/> when the input is acceptable, and otherwise its message, which is empty
	/// for a silent refusal.
	/// </summary>
	internal string? InputProblem => _inputProblem;

	/// <summary>The button with the default role, or <see langword="null"/> when no button has it.</summary>
	internal Button? DefaultButton => _defaultButton;

	/// <summary>Asks the host that shows the box to close it; the host sets it before it shows the box.</summary>
	internal Action? CloseHost { get; set; }

	/// <summary>Creates the buttons of the box, and answers the outcome of the first one that is chosen, once.</summary>
	/// <param name="buttons">The buttons, left to right.</param>
	/// <param name="answered">Receives the outcome when a button, Escape or <see cref="Dismiss"/> answers.</param>
	internal void SetButtons<TOutcome>(IReadOnlyList<MessageBoxButton<TOutcome>> buttons, Action<TOutcome> answered)
		where TOutcome : struct
	{
		DetachButtons();

		_buttons.Clear();

		_defaultButton = null;
		_isAnswered = false;

		TOutcome? cancel = null;

		foreach (MessageBoxButton<TOutcome> definition in buttons)
		{
			if (definition.Roles.HasFlag(MessageBoxButtonRoles.Cancel))
				cancel ??= definition.Outcome;

			MessageBoxButton<TOutcome> captured = definition;
			Button button = CreateButton(captured.Content, captured.Roles, captured.StyleKey);

			button.Click += (_, _) =>
			{
				// A text box tells the box about a change after the change, so the default button asks the check again before it answers.
				if (ReferenceEquals(button, _defaultButton) && !AcceptsInput())
					return;

				Answer(captured.Outcome, closeHost: true);
			};

			if (captured.Roles.HasFlag(MessageBoxButtonRoles.Default))
				_defaultButton ??= button;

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

	/// <summary>Shows the input of the host below the message in place of the one that was there, and checks it.</summary>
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
	/// Runs the check of the input, then disables the default button and shows the message of the check while the input is refused.
	/// </summary>
	internal void Revalidate()
	{
		_inputProblem = _input?.Validate?.Invoke();

		if (_defaultButton is not null)
			_defaultButton.IsEnabled = _inputProblem is null;

		UpdateInputMessage();
	}

	/// <summary>Runs the check of the input and reports whether the input is acceptable.</summary>
	internal bool AcceptsInput()
	{
		Revalidate();
		return _inputProblem is null;
	}

	/// <summary>Answers the outcome of the button with the cancel role, which is how Escape answers.</summary>
	/// <returns><see langword="false"/> when no button has the cancel role, so the box stays open.</returns>
	internal bool TryCancel() => _cancel?.Invoke() == true;

	/// <summary>
	/// Answers the outcome of the button with the cancel role, or the default outcome when none has it, for a box that closed without a choice.
	/// </summary>
	internal void Dismiss() => _dismiss?.Invoke();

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

		_iconHost = iconHost;
		_iconGlyph = iconGlyph;
		_iconPicture = iconPicture;
		_messagePresenter = messagePresenter;
		_inputPresenter = inputPresenter;
		_inputMessage = inputMessage;
		_buttonsPanel = buttonsPanel;

		if (buttonsPanel is null)
			MissingTemplateReporter.ReportMissingPart(this, ButtonsPartName);

		UpdateIcon();
		UpdateMessage();
		UpdateInput();
		UpdateInputMessage();
		AddButtonsToPanel();
	}

	// The buttons belong to this control and not to a template, so a template that is applied again takes them from the panel of the old one.
	private void DetachButtons() => _buttonsPanel?.Children.Clear();

	// The control of the host belongs to this control as well, so the presenter of the old template lets go of it before a new one takes it.
	private void DetachInput()
	{
		if (_inputPresenter is not null)
			_inputPresenter.Content = null;
	}

	private void AddButtonsToPanel()
	{
		if (_buttonsPanel is null)
			return;

		foreach (Button button in _buttons)
			_buttonsPanel.Children.Add(button);
	}

	private void UpdateIcon()
	{
		bool hasImage = IconImage is not null;
		bool hasGlyph = !hasImage && Icon != MessageBoxIcon.None;

		if (_iconHost is not null)
			SetShown(_iconHost, hasImage || hasGlyph);

		if (_iconGlyph is not null)
			SetShown(_iconGlyph, hasGlyph);

		if (_iconPicture is not null)
		{
			_iconPicture.Source = IconImage;
			SetShown(_iconPicture, hasImage);
		}
	}

	// A text message wraps at the maximum text width, and any other object is shown as it is.
	private void UpdateMessage()
	{
		if (_messagePresenter is null)
			return;

		_messagePresenter.Content =
			Message is string text
				? new TextBlock
				{
					Text = text,
					TextWrapping = TextWrapping.Wrap,
					MaxWidth = MaxTextWidth,
				}
				: Message;
	}

	private void UpdateInput()
	{
		if (_inputPresenter is not null)
			_inputPresenter.Content = _input?.Control;
	}

	// The message of the check keeps its line while the input has a check, so the box keeps its size as the message comes and goes. A message is
	// never wider than the least width of the input, so a long message wraps and never widens the box.
	private void UpdateInputMessage()
	{
		if (_inputMessage is null)
			return;

		SetShown(_inputMessage, _input?.Validate is not null);

		_inputMessage.Text = string.IsNullOrEmpty(_inputProblem) ? EmptyMessage : _inputProblem;
		_inputMessage.MaxWidth = MinInputWidth > 0.0 ? MinInputWidth : double.PositiveInfinity;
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

	private Button CreateButton(object content, MessageBoxButtonRoles roles, string? styleKey)
	{
		var button = new Button
		{
			Content = content,
			IsDefault = roles.HasFlag(MessageBoxButtonRoles.Default),
			IsCancel = roles.HasFlag(MessageBoxButtonRoles.Cancel),
		};

		ApplyButtonMetrics(button);
		ApplyButtonStyle(button, styleKey);

		return button;
	}
}
