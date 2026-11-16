using Avalonia.Input;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>Converts Avalonia pointer presses to <see cref="KeyStroke"/> values.</summary>
/// <remarks>
/// The stroke names the button that went down and the modifiers held with it, so <c>Control</c> and a left
/// press is <see cref="KeyCode.MouseLeft"/> with <see cref="KeyModifiers.Control"/>. The second press of a quick left
/// double click is <see cref="KeyCode.MouseLeftDouble"/> and a press with more clicks is none, while every other button
/// reports its own code whatever its click count. A press of a touch or a pen is no mouse press and converts
/// to <see langword="null"/>.
/// </remarks>
public static class PointerPressedEventArgsExtensions
{
	/// <summary>Creates a <see cref="KeyStroke"/> from an Avalonia pointer press.</summary>
	/// <param name="e">The pointer-pressed event whose button, click count and modifiers are read.</param>
	/// <returns>The key stroke, or <see langword="null"/> when the event does not describe a bindable press.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	public static KeyStroke? ToKeyStroke(this PointerPressedEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		if (e.Pointer.Type != PointerType.Mouse)
			return null;

		KeyCode? key = e.GetCurrentPoint(relativeTo: null).Properties.PointerUpdateKind switch
		{
			PointerUpdateKind.LeftButtonPressed => e.ClickCount switch
			{
				1 => KeyCode.MouseLeft,
				2 => KeyCode.MouseLeftDouble,
				_ => null,
			},

			PointerUpdateKind.MiddleButtonPressed => KeyCode.MouseMiddle,
			PointerUpdateKind.RightButtonPressed => KeyCode.MouseRight,
			PointerUpdateKind.XButton1Pressed => KeyCode.MouseBack,
			PointerUpdateKind.XButton2Pressed => KeyCode.MouseForward,
			_ => null,
		};

		return key is null ? null : new KeyStroke(key.Value, KeyCodeConversion.ToKeyModifiers(e.KeyModifiers));
	}
}
