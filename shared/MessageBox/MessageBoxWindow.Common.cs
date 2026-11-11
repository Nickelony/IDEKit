#if AVALONIAMESSAGEBOX
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Element = Avalonia.Controls.Control;
#else
using System.Windows;
using System.Windows.Controls;
using Element = System.Windows.FrameworkElement;
#endif // AVALONIAMESSAGEBOX

#if AVALONIAMESSAGEBOX

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIAMESSAGEBOX

/// <summary>
/// A message box: a window with an icon, a message and a row of buttons, which answers with the outcome of the button the person chose.
/// </summary>
/// <remarks>
/// <para>
/// The overload without a generic parameter shows a preset set of buttons and answers a <see cref="MessageBoxOutcome"/>. The generic overloads show
/// the host's own buttons and answer the outcome type of the host. The message may be text or any control, and a text message wraps.
/// </para>
/// <para>
/// Every overload takes the options of one box, or <see langword="null"/> and the overloads without options for <see cref="DefaultOptions"/>.
/// A host that changes one setting for one box writes <c>DefaultOptions with { ... }</c>.
/// </para>
/// <para>
/// The window answers the outcome of the button with the cancel role when it closes without a choice, which is how Escape
/// and the close button answer, and answers <see langword="default"/> when no button has that role. The task completes when the window closes.
/// A WPF window opens as a modal dialog and the task is complete when the call returns, whereas an Avalonia window with an owner opens
/// as a dialog too, and one without an owner opens beside the others.
/// </para>
/// </remarks>
public sealed partial class MessageBoxWindow : Window
{
	private static MessageBoxWindowOptions s_defaultOptions = MessageBoxWindowOptions.Default;

	private readonly List<Button> _buttons = [];
	private readonly MessageBoxWindowOptions _options;

	/// <summary>The key of the theme style for the window: a WPF resource key, or an Avalonia style class.</summary>
	public static string WindowStyleKey { get; } = "MessageBoxWindow";

	/// <summary>The key of the theme style for every button: a WPF resource key, or an Avalonia style class.</summary>
	public static string ButtonStyleKey { get; } = "MessageBoxButton";

	/// <summary>The options that every box without options of its own reads; defaults to <see cref="MessageBoxWindowOptions.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host sets its look once at startup, for example with <c>DefaultOptions = DefaultOptions with { ButtonSpacing = 10 }</c>.
	/// A box reads the value once when it is created, so a box in construction never sees a half-changed default, and an open box keeps the options
	/// it started with.
	/// </remarks>
	public static MessageBoxWindowOptions DefaultOptions
	{
		get => Volatile.Read(ref s_defaultOptions);
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Volatile.Write(ref s_defaultOptions, value);
		}
	}

	/// <summary>The buttons of the box, left to right, which a test clicks.</summary>
	internal IReadOnlyList<Button> Buttons => _buttons;

	/// <summary>Shows a message box with a preset set of buttons.</summary>
	/// <param name="owner">The window the box belongs to, or <see langword="null"/> for the active window, and without one the main window.</param>
	/// <param name="message">The message: text, which wraps, or a control.</param>
	/// <param name="caption">The title of the window, or <see langword="null"/> for none.</param>
	/// <param name="buttons">The preset set of buttons.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="defaultButton">Which button answers Enter.</param>
	/// <param name="options">The look and behavior of this box, or <see langword="null"/> for <see cref="DefaultOptions"/>.</param>
	/// <returns>The outcome of the button the person chose, or of the cancel button when the window closed without a choice.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="buttons"/>, <paramref name="icon"/> or <paramref name="defaultButton"/> is not a defined value.
	/// </exception>
	public static Task<MessageBoxOutcome> ShowAsync(
		Window? owner,
		object message,
		string? caption = null,
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None,
		MessageBoxWindowOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		options ??= DefaultOptions;

		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> presets = MessageBoxButtonFactory.Create(
			buttons,
			defaultButton,
			labels: options.Labels,
			defaultButtonStyleKey: options.DefaultButtonStyleKey
		);

		return ShowAsync(owner, message, caption, icon, buttons: presets, options);
	}

	/// <summary>Shows a message box with the host's own buttons and the options of <see cref="DefaultOptions"/>.</summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxWindowOptions?)" path="/typeparam|/param[not(@name='options')]|/returns"/>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> or <paramref name="buttons"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	public static Task<TOutcome> ShowAsync<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons
	)
		where TOutcome : struct
	{
		return ShowAsync(owner, message, caption, icon, buttons, options: null);
	}

	/// <summary>Shows a message box with the host's own buttons.</summary>
	/// <typeparam name="TOutcome">The outcome type of the host's buttons.</typeparam>
	/// <param name="owner">The window the box belongs to, or <see langword="null"/> for the active window, and without one the main window.</param>
	/// <param name="message">The message: text, which wraps, or a control.</param>
	/// <param name="caption">The title of the window, or <see langword="null"/> for none.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="buttons">The buttons, left to right.</param>
	/// <param name="options">The look and behavior of this box, or <see langword="null"/> for <see cref="DefaultOptions"/>.</param>
	/// <returns>The outcome of the button the person chose, or of the cancel button when the window closed without a choice.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> or <paramref name="buttons"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	public static Task<TOutcome> ShowAsync<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxWindowOptions? options
	)
		where TOutcome : struct
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(buttons);

		if (!Enum.IsDefined(icon))
			throw new ArgumentOutOfRangeException(nameof(icon));

		MessageBoxWindowOptions chosen = options ?? DefaultOptions;

#if AVALONIAMESSAGEBOX
		Window? chosenOwner = owner ?? FindOwner();
#else
		Window? chosenOwner = owner ?? FindOwner(chosen);
#endif // AVALONIAMESSAGEBOX

		return Create(message, caption, icon, options: chosen).PresentAsync(chosenOwner, buttons, isModal: true);
	}

	/// <summary>Creates the window without showing it, so a test presents it as a window that does not block.</summary>
	internal static MessageBoxWindow Create(object message, string? caption, MessageBoxIcon icon, MessageBoxWindowOptions options) =>
		new(message, caption, icon, options);

	/// <summary>Adds the buttons, shows the window and returns the task that completes when it closes.</summary>
	internal Task<TOutcome> PresentAsync<TOutcome>(Window? owner, IReadOnlyList<MessageBoxButton<TOutcome>> buttons, bool isModal)
		where TOutcome : struct
	{
		TOutcome? chosen = null;
		TOutcome? cancel = null;

		foreach (MessageBoxButton<TOutcome> definition in buttons)
		{
			if (definition.Roles.HasFlag(MessageBoxButtonRoles.Cancel))
				cancel ??= definition.Outcome;

			MessageBoxButton<TOutcome> captured = definition;
			Button button = CreateButton(captured.Content, captured.Roles, captured.StyleKey);

			button.Click += (_, _) =>
			{
				chosen = captured.Outcome;
				Close();
			};

			_buttons.Add(button);
			AddToButtonsPanel(button, isLast: _buttons.Count == buttons.Count);
		}

		var completion = new TaskCompletionSource<TOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);

		Closed += (_, _) => completion.TrySetResult(chosen ?? cancel ?? default);

		ShowWindow(owner, isModal);

		return completion.Task;
	}

	/// <summary>Picks the active window, or else the main window when it is shown, because a window that is not shown cannot own a dialog.</summary>
	internal static Window? ChooseOwner(IEnumerable<Window> windows, Window? mainWindow)
	{
		Window? active = windows.FirstOrDefault(window => window.IsActive);
		return active ?? (mainWindow is not null && IsShown(mainWindow) ? mainWindow : null);
	}

	private static Element CreateMessage(object message, double maxTextWidth)
	{
		if (message is string text)
		{
			return new TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap,
				MaxWidth = maxTextWidth,
			};
		}

		return new ContentPresenter { Content = message };
	}
}
