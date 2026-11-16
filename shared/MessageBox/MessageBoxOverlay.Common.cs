#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using System.Windows.Controls;
using System.Windows.Input;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// The layer that shows a message box inside the window of its owner: it dims the window behind the box,
/// draws the caption and the frame that a window gets from the platform, and keeps the keyboard focus inside the box.
/// </summary>
/// <remarks>
/// <para>
/// The default template names no part. The caption and the content are template-bound properties, so a template
/// that omits either one shows the box without it.
/// </para>
/// <para>
/// The overlay swallows the pointer over the owner, cycles Tab within the box, answers Escape as the cancel button
/// does and Enter as the focused button, or the default one, does, and reports itself to automation as a dialog named
/// by <see cref="Caption"/>.
/// </para>
/// <para>
/// A key that no element of the box used stays in the box, except the keys that type text and move the focus:
/// an engine turns an unhandled key into text input and into navigation after the key event, so a handled key
/// would stop a text field and Tab.
/// </para>
/// </remarks>
public sealed partial class MessageBoxOverlay
{
	/// <summary>
	/// Moves the keyboard focus to the input of the box, or else to its default button, or to its first button
	/// when none is the default.
	/// </summary>
	internal void FocusContent()
	{
		if (Content is not { } content || content.FocusInput())
			return;

		(content.DefaultButton ?? (content.Buttons.Count > 0 ? content.Buttons[0] : null))?.Focus();
	}

	/// <summary>
	/// Reports whether a key that no element of the box used takes its normal course, which the keys that type text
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

	/// <summary>Answers a key of the box, and reports whether the key was used.</summary>
	/// <param name="key">The key that was pressed.</param>
	/// <param name="focused">The element that has the keyboard focus.</param>
	/// <remarks>
	/// Escape answers by the cancel role, and Enter clicks the focused button, or the default one while it is enabled,
	/// and a text box that accepts Return keeps its Enter. Any other key is left to the focused element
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
				if (focused is TextBox { AcceptsReturn: true })
					return false;

				Button? target = content.Buttons.FirstOrDefault(button => ReferenceEquals(button, focused)) ?? content.DefaultButton;

				if (target is null)
					return false;

				// The check runs again first, because a text box tells the box about a change after the change.
				if (ReferenceEquals(target, content.DefaultButton))
					content.Revalidate();

				if (target.IsEnabled)
					MessageBoxContent.Click(target);

				return true;

			default:
				return false;
		}
	}
}
