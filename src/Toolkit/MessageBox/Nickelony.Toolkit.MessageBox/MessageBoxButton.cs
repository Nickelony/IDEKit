using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.MessageBox;

/// <summary>One button of a message box and the outcome a click on it answers with.</summary>
/// <remarks>
/// A later member arrives as an optional init-only property beside the positional ones, so positional construction and
/// deconstruction keep compiling.
/// </remarks>
/// <typeparam name="TOutcome">
/// The outcome type of the box: <see cref="MessageBoxOutcome"/> for the preset buttons, or the host's own enum.
/// </typeparam>
/// <param name="Content">What the button shows, usually its text; an access key is marked with an underscore.</param>
/// <param name="Outcome">The answer of the box when this button is chosen.</param>
/// <param name="Roles">The keys the button answers.</param>
/// <param name="StyleKey">
/// The key of a theme style for this button, or <see langword="null"/> for the default look. A WPF window looks the key
/// up as a resource, and an Avalonia window adds each space-separated name of it as a style class.
/// </param>
public readonly record struct MessageBoxButton<TOutcome>(
	object Content,
	TOutcome Outcome,
	ModalButtonRoles Roles = ModalButtonRoles.None,
	string? StyleKey = null
)
	where TOutcome : struct;
