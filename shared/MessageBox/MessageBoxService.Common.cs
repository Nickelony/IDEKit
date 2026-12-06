using System.Diagnostics.CodeAnalysis;
#if AVALONIA
using MessageBoxOwner = Avalonia.Controls.TopLevel;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using MessageBoxOwner = System.Windows.Window;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows the message boxes of a view model through <see cref="MessageBoxPresenter"/>, over the window that an owner resolver
/// names, so the view model names no window.
/// </summary>
/// <remarks>
/// <para>
/// The service asks <see cref="IMessageBoxOwnerResolver{TOwner}"/> for the owner of each box, and a service with no resolver
/// shows its boxes over the active window, and without one the main window, as the presenter does for a call with no owner.
/// The presentation options of the constructor apply to every box, or <see cref="MessageBoxPresenter.DefaultOptions"/> when
/// the service has none.
/// </para>
/// <para>
/// The static presenter stays for a host that has the window at hand, and it takes the options, the input and the blocking
/// call that a service leaves out.
/// </para>
/// </remarks>
[SuppressMessage(
	"ApiDesign",
	"RS0026:Do not add multiple public overloads with optional parameters",
	Justification = "The preset overload takes a MessageBoxButtons and the generic one a list of buttons, so a call never binds to the wrong one."
)]
public sealed class MessageBoxService : IMessageBoxService
{
	private readonly IMessageBoxOwnerResolver<MessageBoxOwner>? _ownerResolver;
	private readonly MessageBoxPresentationOptions? _options;

	/// <summary>Creates a service over an owner resolver and the presentation options of its boxes.</summary>
	/// <param name="ownerResolver">
	/// Names the owner of each box, or <see langword="null"/> for the active window, and without one the main window.
	/// </param>
	/// <param name="options">
	/// The texts, images and presentation of every box, or <see langword="null"/> for
	/// <see cref="MessageBoxPresenter.DefaultOptions"/>, which the service reads for each box.
	/// </param>
	public MessageBoxService(IMessageBoxOwnerResolver<MessageBoxOwner>? ownerResolver = null, MessageBoxPresentationOptions? options = null)
	{
		_ownerResolver = ownerResolver;
		_options = options;
	}

	/// <inheritdoc/>
	public Task<MessageBoxOutcome> ShowAsync(
		object message,
		string? caption = null,
		MessageBoxButtons buttons = MessageBoxButtons.OK,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1,
		CancellationToken cancellationToken = default
	)
	{
		return MessageBoxPresenter.ShowAsync(
			_ownerResolver?.Resolve(),
			message,
			caption,
			buttons,
			icon,
			defaultButton,
			_options,
			input: null,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	public Task<TOutcome> ShowAsync<TOutcome>(
		object message,
		string? caption,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxIcon icon = MessageBoxIcon.None,
		CancellationToken cancellationToken = default
	)
		where TOutcome : struct
	{
		return MessageBoxPresenter.ShowAsync(_ownerResolver?.Resolve(), message, caption, buttons, icon, _options, input: null, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<MessageBoxPromptResult> PromptAsync(
		object message,
		string? caption = null,
		MessageBoxIcon icon = MessageBoxIcon.None,
		MessageBoxPromptOptions? prompt = null,
		CancellationToken cancellationToken = default
	)
	{
		return MessageBoxPresenter.PromptAsync(_ownerResolver?.Resolve(), message, caption, icon, prompt, _options, cancellationToken);
	}
}
