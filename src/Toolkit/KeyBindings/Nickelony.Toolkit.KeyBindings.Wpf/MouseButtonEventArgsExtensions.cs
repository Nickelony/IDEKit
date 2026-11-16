using System.Windows.Input;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

/// <summary>Converts WPF mouse button events to <see cref="KeyStroke"/> values.</summary>
/// <remarks>
/// The stroke names the button that went down and the modifiers held with it, so <c>Control</c> and a left
/// press is <see cref="KeyCode.MouseLeft"/> with <see cref="KeyModifiers.Control"/>. The second press of a quick left
/// double click is <see cref="KeyCode.MouseLeftDouble"/> and a press with more clicks is none, while every other button
/// reports its own code whatever its click count. A press that comes from a stylus or a touch is no mouse press
/// and converts to <see langword="null"/>.
/// </remarks>
public static class MouseButtonEventArgsExtensions
{
	/// <summary>
	/// Creates a <see cref="KeyStroke"/> from a WPF mouse button event, reading the modifiers
	/// from <see cref="Keyboard.Modifiers"/>.
	/// </summary>
	/// <param name="e">The mouse button event whose button and click count are read.</param>
	/// <returns>The key stroke, or <see langword="null"/> when the event does not describe a bindable press.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	public static KeyStroke? ToKeyStroke(this MouseButtonEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		if (e.StylusDevice is not null)
			return null;

		KeyCode? key = e.ChangedButton switch
		{
			MouseButton.Left => e.ClickCount switch
			{
				1 => KeyCode.MouseLeft,
				2 => KeyCode.MouseLeftDouble,
				_ => null,
			},

			MouseButton.Middle => KeyCode.MouseMiddle,
			MouseButton.Right => KeyCode.MouseRight,
			MouseButton.XButton1 => KeyCode.MouseBack,
			MouseButton.XButton2 => KeyCode.MouseForward,
			_ => null,
		};

		return key is null ? null : new KeyStroke(key.Value, KeyCodeConversion.ToKeyModifiers(Keyboard.Modifiers));
	}
}
