#if AVALONIA
using Avalonia.Controls;
using MessageBoxOwner = Avalonia.Controls.TopLevel;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using System.Windows;
using System.Windows.Controls;
using MessageBoxOwner = System.Windows.Window;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// A message box: a question with an icon, a message, an optional input of the host and a row of buttons,
/// which answers with the outcome of the button the person chose.
/// </summary>
/// <remarks>
/// <para>
/// The overload without a generic parameter shows a preset
/// set of buttons and answers a <see cref="MessageBoxOutcome"/>. The generic overloads show the host's own buttons
/// and answer the outcome type of the host. The message may be text or any control, and a text message wraps.
/// A <see cref="MessageBoxInput"/> adds a control of the host below the message, and <c>PromptAsync</c> asks
/// for one line of text.
/// </para>
/// <para>
/// Every overload takes the options of one box, or <see langword="null"/> and the overloads
/// without options for <see cref="DefaultOptions"/>. A host that changes one setting for one box
/// writes <c>DefaultOptions with { ... }</c>.
/// </para>
/// <para>
/// <see cref="MessageBoxWindowOptions.Presentation"/> chooses where the box shows: in a window,
/// which this type is, or as an overlay inside the owner window. Both show one <see cref="MessageBoxContent"/>
/// and answer by the same roles: the button chosen, or the button with the cancel
/// role when the box closes without a choice, which is how Escape and the close button of the window answer,
/// or <see langword="default"/> when no button has that role. The task completes when the box closes.
/// </para>
/// <para>
/// A WPF window opens as a modal dialog and the task is complete when the call returns, whereas an Avalonia window
/// with an owner opens as a dialog too, and one without an owner opens beside the others.
/// </para>
/// </remarks>
public sealed partial class MessageBoxWindow : Window
{
	private static MessageBoxWindowOptions s_defaultOptions = MessageBoxWindowOptions.Default;

	/// <summary>
	/// The options that every box without options of its own reads;
	/// defaults to <see cref="MessageBoxWindowOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host sets its options once at startup,
	/// for example with <c>DefaultOptions = DefaultOptions with { Labels = ... }</c>. A box reads the value
	/// once when it is created, so a box in construction never sees a half-changed default, and an open box keeps
	/// the options it started with.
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
	internal IReadOnlyList<Button> Buttons => (Content as MessageBoxContent)?.Buttons ?? [];

	/// <summary>Shows a message box with a preset set of buttons.</summary>
	/// <param name="owner">
	/// The window the box belongs to, or <see langword="null"/> for the active window, and without one the main window.
	/// An Avalonia owner may be any top level, and one that is no window shows the box as an overlay in that top level.
	/// </param>
	/// <param name="message">The message: text, which wraps, or a control.</param>
	/// <param name="caption">The title of the window, or <see langword="null"/> for none.</param>
	/// <param name="buttons">The preset set of buttons.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="defaultButton">Which button answers Enter.</param>
	/// <param name="options">
	/// The texts, images and presentation of this box, or <see langword="null"/> for <see cref="DefaultOptions"/>.
	/// </param>
	/// <param name="input">
	/// A control of the host that the box shows below its message, or <see langword="null"/> for none.
	/// </param>
	/// <returns>
	/// The outcome of the button the person chose, or of the cancel button when the box closed without a choice.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="buttons"/>, <paramref name="icon"/> or <paramref name="defaultButton"/> is not a defined value.
	/// </exception>
	public static Task<MessageBoxOutcome> ShowAsync(
		MessageBoxOwner? owner,
		object message,
		string? caption = null,
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None,
		MessageBoxWindowOptions? options = null,
		MessageBoxInput? input = null
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		options ??= DefaultOptions;

		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> presets = MessageBoxButtonFactory.Create(buttons, defaultButton, labels: options.Labels);

		return ShowAsync(owner, message, caption, icon, buttons: presets, options, input);
	}

	/// <summary>
	/// Shows a message box with a text field below its message and the OK and Cancel buttons, and answers with the text
	/// the person accepted.
	/// </summary>
	/// <param name="owner">
	/// The window the box belongs to, or <see langword="null"/> for the active window, and without one the main window.
	/// An Avalonia owner may be any top level, and one that is no window shows the box as an overlay in that top level.
	/// </param>
	/// <param name="message">The message above the field: text, which wraps, or a control.</param>
	/// <param name="caption">The title of the window, or <see langword="null"/> for none.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="prompt">
	/// The initial text, the hint and the check of the field,
	/// or <see langword="null"/> for <see cref="MessageBoxPromptOptions.Default"/>.
	/// </param>
	/// <param name="options">
	/// The texts, images and presentation of this box, or <see langword="null"/> for <see cref="DefaultOptions"/>.
	/// </param>
	/// <returns>
	/// The outcome of the button the person chose with the text of the field when that button is OK, or the Cancel
	/// outcome with no text when the person pressed Escape, the Cancel button or the close button of the window.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	/// <remarks>
	/// The OK button has the default role, so it stays disabled and Enter answers nothing while the check
	/// of <paramref name="prompt"/> refuses the text. The labels of <paramref name="options"/> name the buttons.
	/// </remarks>
	public static Task<MessageBoxPromptResult> PromptAsync(
		MessageBoxOwner? owner,
		object message,
		string? caption = null,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxPromptOptions? prompt = null,
		MessageBoxWindowOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		if (!Enum.IsDefined(icon))
			throw new ArgumentOutOfRangeException(nameof(icon));

		return MessageBoxPresenter.PresentPromptAsync(
			owner,
			message,
			caption,
			icon,
			prompt: prompt ?? MessageBoxPromptOptions.Default,
			options: options ?? DefaultOptions,
			isModal: true,
			content: out _
		);
	}

	/// <summary>
	/// Shows a message box with the host's own buttons and the options of <see cref="DefaultOptions"/>.
	/// </summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(MessageBoxOwner?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxWindowOptions?, MessageBoxInput?)" path="/typeparam|/param[not(@name='options' or @name='input')]|/returns"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="message"/> or <paramref name="buttons"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	public static Task<TOutcome> ShowAsync<TOutcome>(
		MessageBoxOwner? owner,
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
	/// <inheritdoc cref="ShowAsync{TOutcome}(MessageBoxOwner?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxWindowOptions?, MessageBoxInput?)" path="/typeparam|/param[not(@name='input')]|/returns|/exception"/>
	public static Task<TOutcome> ShowAsync<TOutcome>(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxWindowOptions? options
	)
		where TOutcome : struct
	{
		return ShowAsync(owner, message, caption, icon, buttons, options, input: null);
	}

	/// <summary>Shows a message box with the host's own buttons and a control of the host below its message.</summary>
	/// <typeparam name="TOutcome">The outcome type of the host's buttons.</typeparam>
	/// <param name="owner">
	/// The window the box belongs to, or <see langword="null"/> for the active window, and without one the main window.
	/// An Avalonia owner may be any top level, and one that is no window shows the box as an overlay in that top level.
	/// </param>
	/// <param name="message">The message: text, which wraps, or a control.</param>
	/// <param name="caption">The title of the window, or <see langword="null"/> for none.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="buttons">The buttons, left to right.</param>
	/// <param name="options">
	/// The texts, images and presentation of this box, or <see langword="null"/> for <see cref="DefaultOptions"/>.
	/// </param>
	/// <param name="input">
	/// A control of the host that the box shows below its message, or <see langword="null"/> for none.
	/// </param>
	/// <returns>
	/// The outcome of the button the person chose, or of the cancel button when the box closed without a choice.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="message"/> or <paramref name="buttons"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	public static Task<TOutcome> ShowAsync<TOutcome>(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxWindowOptions? options,
		MessageBoxInput? input
	)
		where TOutcome : struct
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(buttons);

		if (!Enum.IsDefined(icon))
			throw new ArgumentOutOfRangeException(nameof(icon));

		return MessageBoxPresenter.PresentAsync(
			owner,
			message,
			caption,
			icon,
			buttons,
			options: options ?? DefaultOptions,
			isModal: true,
			input,
			content: out _
		);
	}

	/// <summary>
	/// Picks the active window, or else the main window when it is shown, because a window that is not shown
	/// cannot own a dialog.
	/// </summary>
	internal static Window? ChooseOwner(IEnumerable<Window> windows, Window? mainWindow)
	{
		Window? active = windows.FirstOrDefault(window => window.IsActive);
		return active ?? (mainWindow is not null && IsShown(mainWindow) ? mainWindow : null);
	}
}
