#if AVALONIA
using Nickelony.Toolkit.Modal.Avalonia;

namespace Nickelony.Toolkit.Dialogs.Avalonia;

#else
using Nickelony.Toolkit.Modal.Wpf;

namespace Nickelony.Toolkit.Dialogs.Wpf;

#endif // AVALONIA

/// <summary>Carries what the service applies to every dialog it shows: the settings of the modal and the texts of the frame.</summary>
/// <remarks>
/// <para>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression. Each option rejects
/// <see langword="null"/> when it is assigned.
/// </para>
/// <para>
/// The service sets the presentation, the modality, the resize settings, <see cref="ModalOptions.CanClose"/> and
/// <see cref="ModalOptions.Opened"/> of each dialog from the call and its view model, so <see cref="Modal"/> holds the other
/// settings, such as the startup location, the taskbar button and the style of the window.
/// </para>
/// <para>
/// A call that passes no <see cref="DialogOptions"/> shows its dialog with <see cref="Dialog"/>, and a call that passes options
/// uses them whole, so <see cref="Dialog"/> never mixes with the options of a call.
/// </para>
/// </remarks>
public sealed record DialogServiceOptions
{
	private ModalOptions _modal = ModalOptions.Default;
	private DialogOptions _dialog = DialogOptions.Default;
	private DialogLabels _labels = DialogLabels.Default;

	/// <summary>The options with the default of every option.</summary>
	public static DialogServiceOptions Default { get; } = new();

	/// <summary>
	/// The settings of the modal that every dialog starts from; defaults to <see cref="ModalOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public ModalOptions Modal
	{
		get => _modal;
		init => _modal = value ?? throw new ArgumentNullException(nameof(Modal));
	}

	/// <summary>
	/// The options of a dialog whose call passes none, such as the presentation that a host shows every dialog in; defaults to
	/// <see cref="DialogOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public DialogOptions Dialog
	{
		get => _dialog;
		init => _dialog = value ?? throw new ArgumentNullException(nameof(Dialog));
	}

	/// <summary>
	/// The texts of the accept and cancel buttons of the dialog frame, which a view model overrides for its own dialog;
	/// defaults to <see cref="DialogLabels.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public DialogLabels Labels
	{
		get => _labels;
		init => _labels = value ?? throw new ArgumentNullException(nameof(Labels));
	}
}
