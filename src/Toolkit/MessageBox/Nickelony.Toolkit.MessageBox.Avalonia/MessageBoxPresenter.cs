using Avalonia.Media;
using Nickelony.Toolkit.Modal.Avalonia;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

internal static partial class MessageBoxPresenter
{
	// Avalonia plays no sound, so the box shows with the modal options of the host as they are.
	private static ModalOptions CreateModalOptions(MessageBoxIcon icon, MessageBoxWindowOptions options) => options.Modal;

	// Avalonia has no system icons, so only an override replaces the glyph.
	private static IImage? ResolveKindImage(MessageBoxContent content, MessageBoxIcon icon, MessageBoxWindowOptions options) =>
		OverrideOf(icon, options);
}
