using Avalonia.Controls;
using Avalonia.Media;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Avalonia;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

public static partial class MessageBoxPresenter
{
	// Avalonia plays no sound, so the box shows with the modal options of the host as they are.
	private static ModalOptions CreateModalOptions(MessageBoxIcon icon, MessageBoxPresentationOptions options) => options.Modal;

	// An Avalonia dialog runs no loop on the thread of its caller, so a box never blocks and the flag has nothing to select.
	private static Task<TResult> ShowModalAsync<TResult>(
		TopLevel? owner,
		object box,
		ModalSession<TResult> session,
		string? caption,
		ModalOptions options,
		bool blocks
	) => ModalPresenter.ShowAsync(owner, box, session, caption, options);

	// Avalonia has no system icons, so only an override replaces the glyph.
	private static IImage? ResolveKindImage(MessageBoxContent content, MessageBoxIcon icon, MessageBoxPresentationOptions options) =>
		OverrideOf(icon, options);
}
