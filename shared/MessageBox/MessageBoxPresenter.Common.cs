using System.Diagnostics.CodeAnalysis;
#if AVALONIA
using MessageBoxOwner = Avalonia.Controls.TopLevel;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using MessageBoxOwner = System.Windows.Window;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// A message box: a question with an icon, a message, an optional host input and a row of buttons,
/// which answers with the outcome of the button the user chose.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The overload without a generic parameter shows a preset set of buttons and answers
/// a <see cref="MessageBoxOutcome"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The generic overloads show the host's own buttons and answer the outcome type of the host. They take their arguments
/// in the order of the preset overload: the caption, the buttons, then the icon.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <see cref="MessageBoxInput"/> adds a control of the host below the message, and <c>PromptAsync</c> asks
/// for one line of text.
/// </description>
/// </item>
/// <item>
/// <description>
/// Every overload takes the options of one box, or uses <see cref="DefaultOptions"/> when it has none.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <see cref="CancellationToken"/> closes the box when it is canceled, and the task then throws
/// <see cref="OperationCanceledException"/>, because the outcome of a box names the choice of the user and not how the
/// run ended.
/// </description>
/// </item>
/// <item>
/// <description>
/// A WPF window opens as a modal dialog, and an Avalonia window with an owner opens
/// as a dialog too, whereas one without an owner opens beside the others. The box is a content that
/// <c>ModalPresenter</c> of <c>Nickelony.Toolkit.Modal</c> shows.
/// </description>
/// </item>
/// </list>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/MessageBoxGuide.md">message box guide</see>
/// covers the presentations, the answer of a close and the blocking calls.
/// </remarks>
public static partial class MessageBoxPresenter
{
	private const string OverloadJustification =
		"The preset overload takes a MessageBoxButtons and the generic one a list of buttons, so a call never binds to the wrong one.";

	private static MessageBoxPresentationOptions s_defaultOptions = MessageBoxPresentationOptions.Default;

	/// <summary>
	/// The options that every box without options of its own reads;
	/// defaults to <see cref="MessageBoxPresentationOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host sets its options once at startup,
	/// for example with <c>DefaultOptions = DefaultOptions with { Labels = ... }</c>. A box reads the value
	/// once when it is created, so a box in construction never sees a half-changed default, and an open box keeps
	/// the options it started with.
	/// </remarks>
	public static MessageBoxPresentationOptions DefaultOptions
	{
		get => Volatile.Read(ref s_defaultOptions);
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Volatile.Write(ref s_defaultOptions, value);
		}
	}

	/// <summary>Shows a message box with a preset set of buttons.</summary>
	/// <param name="owner">
	/// The window the box belongs to, or <see langword="null"/> for the active window, and without one the main window
	/// when it is shown. An Avalonia owner may be any top level, and one that is no window shows the box as an
	/// overlay in it.
	/// </param>
	/// <param name="message">The message: text, which wraps, or a control.</param>
	/// <param name="caption">The title of the window, or <see langword="null"/> for none.</param>
	/// <param name="buttons">The preset set of buttons.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="defaultButton">
	/// Which button answers Enter; defaults to the first button, and <see cref="MessageBoxDefaultButton.None"/> leaves Enter
	/// without an answer.
	/// </param>
	/// <param name="options">
	/// The texts, images and presentation of this box, or <see langword="null"/> for <see cref="DefaultOptions"/>.
	/// </param>
	/// <param name="input">
	/// A control of the host that the box shows below its message, or <see langword="null"/> for none.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that closes the box when it is canceled, and then the task throws <see cref="OperationCanceledException"/>.
	/// </param>
	/// <returns>
	/// The outcome of the button the user chose. When the box closes without a choice, the outcome of the button with the
	/// cancel role, or <see cref="MessageBoxOutcome.None"/> when the set has none, as for the Yes and No set and the Abort,
	/// Retry and Ignore set.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="buttons"/>, <paramref name="icon"/> or <paramref name="defaultButton"/> is not a defined value.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the user answered, or is canceled already.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static Task<MessageBoxOutcome> ShowAsync(
		MessageBoxOwner? owner,
		object message,
		string? caption = null,
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1,
		MessageBoxPresentationOptions? options = null,
		MessageBoxInput? input = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		options ??= DefaultOptions;

		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> presets = MessageBoxButtonFactory.Create(buttons, defaultButton, labels: options.Labels);

		return ShowAsync(owner, message, caption, presets, icon, options, input, cancellationToken);
	}

	/// <summary>
	/// Shows a message box with a text field below its message and the OK and Cancel buttons, and answers with the text
	/// the user accepted.
	/// </summary>
	/// <param name="owner">
	/// The window the box belongs to, or <see langword="null"/> for the active window, and without one the main window
	/// when it is shown. An Avalonia owner may be any top level, and one that is no window shows the box as an
	/// overlay in it.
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
	/// <param name="cancellationToken">
	/// A token that closes the box when it is canceled, and then the task throws <see cref="OperationCanceledException"/>.
	/// </param>
	/// <returns>
	/// The outcome of the button the user chose, with the text of the field when that button is OK. The Cancel outcome
	/// has no text, and the user gets it with Escape, the Cancel button or the window's close button.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the user answered, or is canceled already.
	/// </exception>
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
		MessageBoxPresentationOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		return PromptCoreAsync(owner, message, caption, icon, prompt, options, blocks: false, cancellationToken);
	}

	/// <summary>Shows a message box with the host's own buttons.</summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(MessageBoxOwner?, object, string?, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxIcon, MessageBoxPresentationOptions?, MessageBoxInput?, CancellationToken)" path="/typeparam|/param[not(@name='input' or @name='cancellationToken')]|/returns|/exception[not(@cref='OperationCanceledException')]"/>
	public static Task<TOutcome> ShowAsync<TOutcome>(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxIcon icon,
		MessageBoxPresentationOptions? options
	)
		where TOutcome : struct
	{
		return ShowAsync(owner, message, caption, buttons, icon, options, input: null);
	}

	/// <summary>Shows a message box with the host's own buttons and a control of the host below its message.</summary>
	/// <typeparam name="TOutcome">
	/// The outcome type of the host's buttons. A box that closes without a choice answers <see langword="default"/> when no
	/// button has the cancel role, so a host enum whose zero member is a real answer, such as <c>Save</c>, gives one button
	/// the cancel role.
	/// </typeparam>
	/// <param name="owner">
	/// The window the box belongs to, or <see langword="null"/> for the active window, and without one the main window
	/// when it is shown. An Avalonia owner may be any top level, and one that is no window shows the box as an
	/// overlay in it.
	/// </param>
	/// <param name="message">The message: text, which wraps, or a control.</param>
	/// <param name="caption">The title of the window, or <see langword="null"/> for none.</param>
	/// <param name="buttons">The buttons, left to right.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="options">
	/// The texts, images and presentation of this box, or <see langword="null"/> for <see cref="DefaultOptions"/>.
	/// </param>
	/// <param name="input">
	/// A control of the host that the box shows below its message, or <see langword="null"/> for none.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that closes the box when it is canceled, and then the task throws <see cref="OperationCanceledException"/>.
	/// </param>
	/// <returns>
	/// The outcome of the button the user chose. When the box closes without a choice, the outcome of the button with the
	/// cancel role, or <see langword="default"/> of <typeparamref name="TOutcome"/> when none has it.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="message"/> or <paramref name="buttons"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	/// <exception cref="ArgumentException"><paramref name="buttons"/> is empty, so the user could not answer.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the user answered, or is canceled already.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static Task<TOutcome> ShowAsync<TOutcome>(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxIcon icon,
		MessageBoxPresentationOptions? options,
		MessageBoxInput? input,
		CancellationToken cancellationToken = default
	)
		where TOutcome : struct
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(buttons);

		return ShowCoreAsync(owner, message, caption, buttons, icon, options, input, blocks: false, cancellationToken);
	}

	// A WPF window that is modal runs its own loop on the thread of the caller when blocks is set, which only the blocking calls do.
	private static Task<TOutcome> ShowCoreAsync<TOutcome>(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxIcon icon,
		MessageBoxPresentationOptions? options,
		MessageBoxInput? input,
		bool blocks,
		CancellationToken cancellationToken
	)
		where TOutcome : struct
	{
		if (!Enum.IsDefined(icon))
			throw new ArgumentOutOfRangeException(nameof(icon));

		if (buttons.Count == 0)
			throw new ArgumentException("A message box needs at least one button, or the user could not answer it.", nameof(buttons));

		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled<TOutcome>(cancellationToken);

		return MessageBoxPresenter.PresentAsync(
			owner,
			message,
			caption,
			icon,
			buttons,
			options: options ?? DefaultOptions,
			input,
			blocks,
			cancellationToken,
			content: out _
		);
	}

	private static Task<MessageBoxPromptResult> PromptCoreAsync(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		MessageBoxPromptOptions? prompt,
		MessageBoxPresentationOptions? options,
		bool blocks,
		CancellationToken cancellationToken
	)
	{
		if (!Enum.IsDefined(icon))
			throw new ArgumentOutOfRangeException(nameof(icon));

		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled<MessageBoxPromptResult>(cancellationToken);

		return MessageBoxPresenter.PresentPromptAsync(
			owner,
			message,
			caption,
			icon,
			prompt: prompt ?? MessageBoxPromptOptions.Default,
			options: options ?? DefaultOptions,
			blocks,
			cancellationToken,
			content: out _
		);
	}
}
