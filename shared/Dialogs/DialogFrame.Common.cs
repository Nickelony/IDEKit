#if AVALONIA
namespace Nickelony.Toolkit.Dialogs.Avalonia;

#else
namespace Nickelony.Toolkit.Dialogs.Wpf;

#endif // AVALONIA

/// <summary>
/// The frame of the dialog of a view model: the content, which the located view fills, above a row of the accept and
/// cancel buttons.
/// </summary>
/// <remarks>
/// <para>
/// The default template names one part, <c>PART_Content</c>, the presenter of the content. The accept button carries the
/// default role and the cancel button the cancel role, so the modal answers Enter and Escape through them, and the
/// accept button is first in the row, as the buttons of a Windows dialog are. A button with no command is hidden, and the row
/// is hidden when both are.
/// </para>
/// <para>
/// The states are properties: WPF templates trigger on <see cref="IsBusy"/>, <see cref="HasAcceptButton"/> and
/// <see cref="HasCancelButton"/>, and Avalonia themes select the pseudo-classes <c>:busy</c>, <c>:has-accept-button</c> and
/// <c>:has-cancel-button</c>. The default template disables the content while the frame is busy, so only the cancel button
/// is live.
/// </para>
/// <para>
/// The look is a key of <see cref="DialogsResourceKeys"/> or a property of this control. The service sets the commands and the
/// texts from the view model of the dialog, so a host that shows a frame itself sets them.
/// </para>
/// </remarks>
public sealed partial class DialogFrame
{
	internal const string ContentPartName = "PART_Content";
}
