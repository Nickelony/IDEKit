#if AVALONIAMESSAGEBOX
using Avalonia.Controls;
using Avalonia.Input;
#else
using System.Windows.Controls;
using System.Windows.Input;
#endif // AVALONIAMESSAGEBOX

#if AVALONIAMESSAGEBOX

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIAMESSAGEBOX

/// <summary>
/// The layer that shows a message box inside the window of its owner: it dims the window behind the box, draws the caption and the frame
/// that a window gets from the platform, and keeps the keyboard focus inside the box.
/// </summary>
/// <remarks>
/// <para>
/// The default template names no part. The caption and the content are template-bound properties, so a template that omits either one shows the box
/// without it.
/// </para>
/// <para>
/// The overlay swallows the pointer over the owner, cycles Tab within the box, answers Escape as the cancel button does and Enter
/// as the focused button, or the default one, does, and reports itself to automation as a dialog named by <see cref="Caption"/>.
/// </para>
/// </remarks>
public sealed partial class MessageBoxOverlay
{
	/// <summary>Moves the keyboard focus to the default button of the box, or to its first button when none is the default.</summary>
	internal void FocusContent()
	{
		if (Content is not { } content)
			return;

		(content.DefaultButton ?? (content.Buttons.Count > 0 ? content.Buttons[0] : null))?.Focus();
	}

	/// <summary>Answers a key of the box, and reports whether the key was used.</summary>
	/// <param name="key">The key that was pressed.</param>
	/// <param name="focused">The element that has the keyboard focus.</param>
	/// <remarks>
	/// Escape answers by the cancel role, and Enter clicks the focused button, or the default one. Any other key is left to the focused element
	/// before the overlay reaches it, so a key never leaves the box for the owner window.
	/// </remarks>
	private bool HandleKey(Key key, object? focused)
	{
		if (Content is not { } content)
			return false;

		switch (key)
		{
			case Key.Escape:
				_ = content.TryCancel();
				return true;

			case Key.Enter:
				Button? target = content.Buttons.FirstOrDefault(button => ReferenceEquals(button, focused)) ?? content.DefaultButton;

				if (target is null)
					return false;

				MessageBoxContent.Click(target);

				return true;

			default:
				return false;
		}
	}
}
