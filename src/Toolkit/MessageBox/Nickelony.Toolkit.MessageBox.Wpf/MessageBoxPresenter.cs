using System.Diagnostics.CodeAnalysis;
using System.Windows;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;

namespace Nickelony.Toolkit.MessageBox.Wpf;

public static partial class MessageBoxPresenter
{
	/// <summary>Shows a message box with a preset set of buttons and blocks until the user closes it.</summary>
	/// <inheritdoc cref="ShowAsync(Window?, object, string?, MessageBoxButtons, MessageBoxIcon, MessageBoxDefaultButton, MessageBoxPresentationOptions?, MessageBoxInput?, CancellationToken)" path="/param|/returns|/exception"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation or a window that is not modal, which only <c>ShowAsync</c> supports.
	/// </exception>
	/// <remarks>
	/// The box is a modal dialog that runs inside the call, so the call
	/// returns the outcome itself, as <see cref="System.Windows.MessageBox.Show(string)"/> does. It shares its body
	/// with <c>ShowAsync</c> and differs only in running the dialog in the call and handing back the outcome instead of
	/// the task.
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static MessageBoxOutcome Show(
		Window? owner,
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

		RejectNonBlocking(options);

		options ??= DefaultOptions;

		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> presets = MessageBoxButtonFactory.Create(buttons, defaultButton, labels: options.Labels);

		return Show(owner, message, caption, presets, icon, options, input, cancellationToken);
	}

	/// <summary>Shows a message box with a text field below its message and blocks until the user closes it.</summary>
	/// <inheritdoc cref="PromptAsync(Window?, object, string?, MessageBoxIcon, MessageBoxPromptOptions?, MessageBoxPresentationOptions?, CancellationToken)" path="/param|/returns|/exception|/remarks"/>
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
		MessageBoxPresentationOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(message);

		RejectNonBlocking(options);

		return Complete(PromptCoreAsync(owner, message, caption, icon, prompt, options, blocks: true, cancellationToken));
	}

	/// <summary>Shows a message box with the host's own buttons and blocks until the user closes it.</summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxIcon, MessageBoxPresentationOptions?)" path="/typeparam|/param|/returns|/exception"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation or a window that is not modal, which only <c>ShowAsync</c> supports.
	/// </exception>
	public static TOutcome Show<TOutcome>(
		Window? owner,
		object message,
		string? caption,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxIcon icon,
		MessageBoxPresentationOptions? options
	)
		where TOutcome : struct
	{
		return Show(owner, message, caption, buttons, icon, options, input: null);
	}

	/// <summary>
	/// Shows a message box with the host's own buttons and a control of the host below its message,
	/// and blocks until the user closes it.
	/// </summary>
	/// <inheritdoc cref="ShowAsync{TOutcome}(Window?, object, string?, IReadOnlyList{MessageBoxButton{TOutcome}}, MessageBoxIcon, MessageBoxPresentationOptions?, MessageBoxInput?, CancellationToken)" path="/typeparam|/param|/returns|/exception"/>
	/// <exception cref="InvalidOperationException">
	/// The options select the overlay presentation or a window that is not modal, which only <c>ShowAsync</c> supports.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public static TOutcome Show<TOutcome>(
		Window? owner,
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

		RejectNonBlocking(options);

		return Complete(ShowCoreAsync(owner, message, caption, buttons, icon, options, input, blocks: true, cancellationToken));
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
