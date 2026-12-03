using System.Windows;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;

namespace Nickelony.Toolkit.MessageBox.Wpf;

public static partial class MessageBoxPresenter
{
	/// <summary>Shows a message box with a preset set of buttons and blocks until the user closes it.</summary>
	/// <inheritdoc cref="ShowAsync(Window?, object, string?, MessageBoxButtons, MessageBoxIcon, MessageBoxDefaultButton, MessageBoxPresentationOptions?, MessageBoxInput?)" path="/param|/returns|/exception"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation or a window that is not modal, which only <c>ShowAsync</c> supports.
	/// </exception>
	/// <remarks>
	/// The box is a modal dialog that runs inside the call, so the call
	/// returns the outcome itself, as <see cref="System.Windows.MessageBox.Show(string)"/> does. It shares its body
	/// with <c>ShowAsync</c> and differs only in running the dialog in the call and handing back the outcome instead of
	/// the task.
	/// </remarks>
	public static MessageBoxOutcome Show(
		Window? owner,
		object message,
		string? caption = null,
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None,
		MessageBoxPresentationOptions? options = null,
		MessageBoxInput? input = null
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		RejectNonBlocking(options);

		options ??= DefaultOptions;

		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> presets = MessageBoxButtonFactory.Create(buttons, defaultButton, labels: options.Labels);

		return Show(owner, message, caption, icon, presets, options, input);
	}

	/// <summary>Shows a message box with a text field below its message and blocks until the user closes it.</summary>
	/// <inheritdoc cref="PromptAsync(Window?, object, string?, MessageBoxIcon, MessageBoxPromptOptions?, MessageBoxPresentationOptions?)" path="/param|/returns|/exception|/remarks"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation or a window that is not modal, which only <c>PromptAsync</c>
	/// supports.
	/// </exception>
	public static MessageBoxPromptResult Prompt(
		Window? owner,
		object message,
		string? caption = null,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxPromptOptions? prompt = null,
		MessageBoxPresentationOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		RejectNonBlocking(options);

		return Complete(PromptCoreAsync(owner, message, caption, icon, prompt, options, blocks: true));
	}

	/// <summary>
	/// Shows a message box with the host's own buttons and the options of <see cref="DefaultOptions"/>,
	/// and blocks until the user closes it.
	/// </summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxPresentationOptions?, MessageBoxInput?)" path="/typeparam|/param[not(@name='options' or @name='input')]|/returns"/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="message"/> or <paramref name="buttons"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	/// <exception cref="InvalidOperationException">
	/// The options of <see cref="DefaultOptions"/> select the overlay presentation or a window that is not modal.
	/// </exception>
	public static TOutcome Show<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons
	)
		where TOutcome : struct
	{
		return Show(owner, message, caption, icon, buttons, options: null);
	}

	/// <summary>Shows a message box with the host's own buttons and blocks until the user closes it.</summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxPresentationOptions?)" path="/typeparam|/param|/returns|/exception"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation or a window that is not modal, which only <c>ShowAsync</c> supports.
	/// </exception>
	public static TOutcome Show<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxPresentationOptions? options
	)
		where TOutcome : struct
	{
		return Show(owner, message, caption, icon, buttons, options, input: null);
	}

	/// <summary>
	/// Shows a message box with the host's own buttons and a control of the host below its message,
	/// and blocks until the user closes it.
	/// </summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, MessageBoxIcon, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxPresentationOptions?, MessageBoxInput?)" path="/typeparam|/param|/returns|/exception"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation or a window that is not modal, which only <c>ShowAsync</c> supports.
	/// </exception>
	public static TOutcome Show<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxPresentationOptions? options,
		MessageBoxInput? input
	)
		where TOutcome : struct
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(buttons);

		RejectNonBlocking(options);

		return Complete(ShowCoreAsync(owner, message, caption, icon, buttons, options, input, blocks: true));
	}

	// An overlay cannot run a modal loop on the thread of its caller, and a window that is not modal returns before the answer, so the blocking
	// call is a modal window only.
	private static void RejectNonBlocking(MessageBoxPresentationOptions? options)
	{
		ModalOptions modal = (options ?? DefaultOptions).Modal;

		if (modal.Presentation == ModalPresentationMode.Overlay)
			throw new InvalidOperationException("The overlay presentation shows through ShowAsync only; Show blocks on a modal window.");

		if (!modal.IsModal)
			throw new InvalidOperationException("A window that is not modal returns before the answer; Show waits for a modal window.");
	}

	// The dialog runs inside the call, so the task of a blocking box is complete and this never waits.
	private static TOutcome Complete<TOutcome>(Task<TOutcome> task)
		where TOutcome : struct
	{
		return task.GetAwaiter().GetResult();
	}
}
