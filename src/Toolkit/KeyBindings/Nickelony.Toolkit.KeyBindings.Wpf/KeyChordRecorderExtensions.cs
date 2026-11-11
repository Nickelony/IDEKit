using System.Windows.Input;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

/// <summary>Feeds the WPF key events of a "define keybinding" box to a <see cref="KeyChordRecorder"/>.</summary>
public static class KeyChordRecorderExtensions
{
	/// <summary>Records a WPF key-down event and marks it handled, so no key types into the box that captures shortcuts.</summary>
	/// <param name="recorder">The recorder that collects the strokes.</param>
	/// <param name="e">The key-down event of the capture box.</param>
	/// <returns>What the recorder did with the event.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="recorder"/> or <paramref name="e"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The stroke comes from <see cref="KeyEventArgsExtensions.ToKeyStroke"/> and the held modifiers from the keyboard device of the event,
	/// and <see cref="KeyEventArgs.IsRepeat"/> is the auto-repeat flag. Every event is marked handled, a modifier-only press included.
	/// </remarks>
	public static KeyChordRecordOutcome Record(this KeyChordRecorder recorder, KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(recorder);
		ArgumentNullException.ThrowIfNull(e);

		KeyChordRecordOutcome outcome = recorder.Record(e.ToKeyStroke(), KeyEventArgsExtensions.ReadModifiers(e.KeyboardDevice), e.IsRepeat);

		e.Handled = true;

		return outcome;
	}
}
