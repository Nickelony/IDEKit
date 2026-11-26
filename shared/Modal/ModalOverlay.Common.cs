#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;

namespace Nickelony.Toolkit.Modal.Avalonia;

#else
using System.Windows.Controls;
using System.Windows.Input;

namespace Nickelony.Toolkit.Modal.Wpf;

#endif // AVALONIA

/// <summary>
/// The layer that shows a modal inside its owner window: it dims the window, draws a caption and a frame
/// around the content, and keeps keyboard focus in the modal.
/// </summary>
/// <remarks>
/// <para>
/// The default template names no part. The caption and the content are template-bound properties, so a template
/// that omits either one shows the modal without it. The frame has no corner radius and no shadow, and a theme sets
/// the <c>CornerRadius</c> property or retemplates the overlay for either.
/// </para>
/// <para>
/// The overlay swallows the pointer over the owner, cycles Tab within the modal, answers Escape as the button with
/// the cancel role does and Enter as the focused button, or the one with the default role, does, and reports itself to
/// automation as a dialog named by <see cref="Caption"/>.
/// </para>
/// <para>
/// A key that no element of the modal used stays in the modal, except the keys that type text and move the focus:
/// an engine turns an unhandled key into text input and into navigation after the key event, so a handled key
/// would stop a text field and Tab.
/// </para>
/// </remarks>
public sealed partial class ModalOverlay
{
	/// <summary>
	/// Moves the keyboard focus to where the content starts it, or else to the button with the default role,
	/// or to the first control that takes the focus.
	/// </summary>
	internal void FocusContent() => ModalPresenter.FocusInitial(root: this, Content);

	/// <summary>
	/// Reports whether a key that no element of the modal used takes its normal course, which the keys that type text
	/// and move the focus do.
	/// </summary>
	/// <param name="key">The key that was pressed.</param>
	/// <param name="isChord">
	/// Whether Control, Alt or the Windows key is down, which makes the key a shortcut and no text.
	/// </param>
	private static bool LetsThrough(Key key, bool isChord)
	{
		if (isChord)
			return false;

		return key
			is Key.Tab
				or Key.Space
				or Key.Back
				or Key.Delete
				or Key.Insert
				or Key.Home
				or Key.End
				or Key.PageUp
				or Key.PageDown
				or Key.Left
				or Key.Right
				or Key.Up
				or Key.Down
				or Key.ImeProcessed
				or Key.DeadCharProcessed
				or (>= Key.D0 and <= Key.D9)
				or (>= Key.A and <= Key.Z)
				or (>= Key.NumPad0 and <= Key.NumPad9)
				or (>= Key.Multiply and <= Key.Divide)
				or Key.OemSemicolon
				or Key.OemPlus
				or Key.OemComma
				or Key.OemMinus
				or Key.OemPeriod
				or Key.OemQuestion
				or Key.OemTilde
				or Key.OemOpenBrackets
				or Key.OemPipe
				or Key.OemCloseBrackets
				or Key.OemQuotes
				or Key.Oem8
				or Key.OemBackslash;
	}

	/// <summary>Answers a key of the modal, and reports whether the key was used.</summary>
	/// <param name="key">The key that was pressed.</param>
	/// <param name="focused">The element that has the keyboard focus.</param>
	/// <remarks>
	/// Escape clicks the button with the cancel role, and Enter clicks the focused button, or the one with the default
	/// role while it is enabled, and a text box that accepts Return keeps its Enter. Any other key is left to the focused
	/// element before the overlay reaches it, so a key never leaves the modal for the owner window.
	/// </remarks>
	private bool HandleKey(Key key, object? focused)
	{
		switch (key)
		{
			case Key.Escape:
				if (ModalButtonBehavior.FindButton(this, ModalButtonRoles.Cancel) is { } cancel)
					ModalButtonBehavior.Click(cancel);

				return true;

			case Key.Enter:
				if (focused is TextBox { AcceptsReturn: true })
					return false;

				Button? target = focused is Button button && IsAncestorOfButton(button) ? button : null;

				// The check runs again first, because a text box tells the modal about a change after the change.
				if (target is null || ModalButtonBehavior.GetRoles(target).HasFlag(ModalButtonRoles.Default))
					(Content as IModalContent)?.OnAccepting();

				target ??= ModalButtonBehavior.FindButton(this, ModalButtonRoles.Default);

				if (target is null)
					return false;

				if (target.IsEnabled)
					ModalButtonBehavior.Click(target);

				return true;

			default:
				return false;
		}
	}
}
