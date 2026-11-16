using Avalonia.Input;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>Feeds the Avalonia key events of a "define keybinding" box to a <see cref="KeyChordRecorder"/>.</summary>
public static class KeyChordRecorderExtensions
{
	/// <summary>
	/// Records an Avalonia key-down event and marks it handled, so no key types into the box that captures shortcuts,
	/// unless the recorder passes the key on.
	/// </summary>
	/// <param name="recorder">The recorder that collects the strokes.</param>
	/// <param name="e">The key-down event of the capture box.</param>
	/// <param name="repeatGate">
	/// The gate that tells a new press from the repeat of a key still held, or <see langword="null"/> to record
	/// every event as a new press.
	/// </param>
	/// <returns>What the recorder did with the event.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="recorder"/> or <paramref name="e"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The press comes from <see cref="KeyEventArgsExtensions.ToKeyPress"/>
	/// and the held modifiers from the event. Avalonia reports no auto-repeat flag,
	/// so a repeat is a press that <paramref name="repeatGate"/> does not admit. A press that an input method processed
	/// belongs to the composition, so it is ignored. Every event is marked handled, a modifier-only press included,
	/// and <see cref="KeyChordRecorder.StrokeKind"/> decides which reading of the press the recorder keeps.
	/// The one exception is an event that the recorder returns as <see cref="KeyChordRecordOutcome.PassedOn"/>,
	/// which stays unhandled so Tab and Shift+Tab move the focus out of the box.
	/// </remarks>
	public static KeyChordRecordOutcome Record(this KeyChordRecorder recorder, KeyEventArgs e, KeyRepeatGate? repeatGate = null)
	{
		ArgumentNullException.ThrowIfNull(recorder);
		ArgumentNullException.ThrowIfNull(e);

		bool isRepeat = repeatGate is not null && !repeatGate.Admit(e);
		KeyPress? press = e.Key == Key.ImeProcessed ? null : e.ToKeyPress();

		KeyChordRecordOutcome outcome = recorder.Record(press, KeyCodeConversion.ToKeyModifiers(e.KeyModifiers), isRepeat);

		e.Handled = outcome != KeyChordRecordOutcome.PassedOn;

		return outcome;
	}
}
