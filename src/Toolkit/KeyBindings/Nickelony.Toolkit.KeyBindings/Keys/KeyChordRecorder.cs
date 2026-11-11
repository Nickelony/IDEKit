namespace Nickelony.Toolkit.KeyBindings;

/// <summary>How the recorder treated one key event: it recorded a stroke, ignored the event, or discarded the draft.</summary>
public enum KeyChordRecordOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>
	/// The event changed no draft: an auto-repeat, a modifier-only press, an IME event, a key that cannot be bound, or a full draft.
	/// </summary>
	Ignored = 1,

	/// <summary>The stroke of the event was added to the draft.</summary>
	Recorded = 2,

	/// <summary>Escape without a modifier discarded the draft, which leaves the host to close its capture.</summary>
	Canceled = 3,
}

/// <summary>Collects the strokes a user presses to define a shortcut, the way a "define keybinding" box does.</summary>
/// <remarks>
/// <para>
/// A host feeds it one key-down event at a time. It ignores auto-repeat, a press of a modifier alone and a key that cannot be bound, it treats Escape
/// pressed alone as a cancel, and it keeps the strokes in a draft chord until the host reads <see cref="Draft"/> and calls <see cref="Reset"/>.
/// <see cref="HeldModifiers"/> follows the modifiers held after the latest event, so the host can show the live text of the draft followed
/// by the modifiers held for the next stroke.
/// </para>
/// <para>
/// The recorder is not thread-safe: the host feeds it from its input thread.
/// </para>
/// </remarks>
public sealed class KeyChordRecorder
{
	/// <summary>The chord recorded so far, or the <see langword="default"/> chord while nothing is recorded.</summary>
	public KeyChord Draft { get; private set; }

	/// <summary>The modifiers held after the latest event.</summary>
	public KeyModifiers HeldModifiers { get; private set; }

	/// <summary>Feeds the recorder one key-down event.</summary>
	/// <param name="stroke">
	/// The stroke of the event, or <see langword="null"/> for a press of a modifier alone, an IME event or a key that cannot be bound.
	/// </param>
	/// <param name="heldModifiers">The modifiers held with the event.</param>
	/// <param name="isRepeat">Whether the event is an auto-repeat of a key still held.</param>
	/// <returns>What the recorder did with the event.</returns>
	/// <remarks>
	/// A draft that already holds <see cref="KeyChord.MaxStrokeCount"/> strokes ignores further strokes, and the host reads it and resets.
	/// </remarks>
	public KeyChordRecordOutcome Record(KeyStroke? stroke, KeyModifiers heldModifiers, bool isRepeat = false)
	{
		HeldModifiers = heldModifiers;

		if (isRepeat || stroke is not { } value || !value.IsInitialized)
			return KeyChordRecordOutcome.Ignored;

		if (value.Key == KeyCode.Escape && value.Modifiers == KeyModifiers.None)
		{
			Reset();
			return KeyChordRecordOutcome.Canceled;
		}

		if (Draft.StrokeCount >= KeyChord.MaxStrokeCount)
			return KeyChordRecordOutcome.Ignored;

		KeyStroke[] strokes = new KeyStroke[Draft.StrokeCount + 1];

		Draft.Strokes.CopyTo(strokes);
		strokes[^1] = value;

		Draft = new KeyChord(strokes);

		return KeyChordRecordOutcome.Recorded;
	}

	/// <summary>Discards the draft and the held modifiers, so the next event starts a new chord.</summary>
	public void Reset()
	{
		Draft = default;
		HeldModifiers = KeyModifiers.None;
	}
}
