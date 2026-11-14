#if AVALONIAMESSAGEBOX
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Element = Avalonia.Controls.Control;
using PathShape = Avalonia.Controls.Shapes.Path;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Element = System.Windows.FrameworkElement;
using PathShape = System.Windows.Shapes.Path;
#endif // AVALONIAMESSAGEBOX

#if AVALONIAMESSAGEBOX

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIAMESSAGEBOX

/// <summary>The icon, the message and the buttons of a message box, as a lookless control that both presentations of the box show.</summary>
/// <remarks>
/// <para>
/// The default template names these parts: <c>PART_IconHost</c> (a panel), <c>PART_IconGlyph</c> (a path), <c>PART_IconPicture</c> (an image),
/// <c>PART_Message</c> (a content presenter) and <c>PART_Buttons</c> (a panel). A template that lacks a part leaves
/// its behavior off, and one that lacks <c>PART_Buttons</c> also logs one warning for the type, because a box with no buttons cannot answer.
/// </para>
/// <para>
/// The icon kind is a state: WPF templates trigger on <see cref="Icon"/>, and Avalonia themes select
/// the pseudo-classes <c>:question</c>, <c>:error</c>, <c>:warning</c> and <c>:information</c>.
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
	internal const string ButtonsPartName = "PART_Buttons";

	private readonly List<Button> _buttons = [];

	private Element? _iconHost;
	private PathShape? _iconGlyph;
	private Image? _iconPicture;
	private ContentPresenter? _messagePresenter;
	private Panel? _buttonsPanel;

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

	internal Panel? ButtonsPart => _buttonsPanel;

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

			button.Click += (_, _) => Answer(captured.Outcome, closeHost: true);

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

		void Answer(TOutcome outcome, bool closeHost)
		{
			if (_isAnswered)
				return;

			_isAnswered = true;

			answered(outcome);

			if (closeHost)
				CloseHost?.Invoke();
		}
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
#if AVALONIAMESSAGEBOX
		element.IsVisible = shown;
#else
		element.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
#endif // AVALONIAMESSAGEBOX
	}

	private void AttachParts(Element? iconHost, PathShape? iconGlyph, Image? iconPicture, ContentPresenter? messagePresenter, Panel? buttonsPanel)
	{
		DetachButtons();

		_iconHost = iconHost;
		_iconGlyph = iconGlyph;
		_iconPicture = iconPicture;
		_messagePresenter = messagePresenter;
		_buttonsPanel = buttonsPanel;

		if (buttonsPanel is null)
			MissingTemplateReporter.ReportMissingPart(this, ButtonsPartName);

		UpdateIcon();
		UpdateMessage();
		AddButtonsToPanel();
	}

	// The buttons belong to this control and not to a template, so a template that is applied again takes them from the panel of the old one.
	private void DetachButtons() => _buttonsPanel?.Children.Clear();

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
