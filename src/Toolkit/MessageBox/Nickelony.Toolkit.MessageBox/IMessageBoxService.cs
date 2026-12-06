using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.MessageBox;

/// <summary>
/// Asks the user a question in a message box and returns the answer, from a view model that names no window.
/// </summary>
/// <remarks>
/// <para>
/// The service decides the owner of each box, so a call names none, and it holds the texts, images and presentation of its
/// boxes, so a view model and its tests name this interface with no engine reference. The static
/// <c>MessageBoxPresenter</c> of each engine stays for a host that has the window at hand and wants the options of a call.
/// </para>
/// <para>
/// A call must come from the thread of the UI, and the task completes on the context that the caller had. A box that closes
/// without a choice answers the outcome of the button with the cancel role, as the presenter does.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members.
/// </para>
/// </remarks>
[SuppressMessage(
	"ApiDesign",
	"RS0026:Do not add multiple public overloads with optional parameters",
	Justification = "The preset overload takes a MessageBoxButtons and the generic one a list of buttons, so a call never binds to the wrong one."
)]
public interface IMessageBoxService
{
	/// <summary>Shows a message box with a preset set of buttons.</summary>
	/// <param name="message">The message: text, which wraps, or a control of the engine.</param>
	/// <param name="caption">The title of the box, or <see langword="null"/> for none.</param>
	/// <param name="buttons">The preset set of buttons.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="defaultButton">
	/// Which button answers Enter; defaults to the first button, and <see cref="MessageBoxDefaultButton.None"/> leaves Enter
	/// without an answer.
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
	Task<MessageBoxOutcome> ShowAsync(
		object message,
		string? caption = null,
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1,
		CancellationToken cancellationToken = default
	);

	/// <summary>Shows a message box with the buttons of the host.</summary>
	/// <typeparam name="TOutcome">
	/// The outcome type of the host's buttons. A box that closes without a choice answers <see langword="default"/> when no
	/// button has the cancel role, so a host enum whose zero member is a real answer, such as <c>Save</c>, gives one button
	/// the cancel role.
	/// </typeparam>
	/// <param name="message">The message: text, which wraps, or a control of the engine.</param>
	/// <param name="caption">The title of the box, or <see langword="null"/> for none.</param>
	/// <param name="buttons">The buttons, left to right.</param>
	/// <param name="icon">The icon beside the message.</param>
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
	Task<TOutcome> ShowAsync<TOutcome>(
		object message,
		string? caption,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxIcon icon = MessageBoxIcon.None,
		CancellationToken cancellationToken = default
	)
		where TOutcome : struct;

	/// <summary>Shows a message box with a text field below its message and the OK and Cancel buttons.</summary>
	/// <param name="message">The message above the field: text, which wraps, or a control of the engine.</param>
	/// <param name="caption">The title of the box, or <see langword="null"/> for none.</param>
	/// <param name="icon">The icon beside the message.</param>
	/// <param name="prompt">
	/// The initial text, the hint and the check of the field,
	/// or <see langword="null"/> for <see cref="MessageBoxPromptOptions.Default"/>.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that closes the box when it is canceled, and then the task throws <see cref="OperationCanceledException"/>.
	/// </param>
	/// <returns>
	/// The outcome of the button the user chose, with the text of the field when that button is OK. The Cancel outcome
	/// has no text, and the user gets it with Escape, the Cancel button or the close button of the window.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="icon"/> is not a defined value.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the user answered, or is canceled already.
	/// </exception>
	Task<MessageBoxPromptResult> PromptAsync(
		object message,
		string? caption = null,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxPromptOptions? prompt = null,
		CancellationToken cancellationToken = default
	);
}
