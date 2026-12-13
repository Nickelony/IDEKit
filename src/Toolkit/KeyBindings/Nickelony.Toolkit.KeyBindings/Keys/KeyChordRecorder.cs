namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// How the recorder treated one key event: it recorded a stroke, ignored the event, discarded the draft,
/// or left the key to the host.
/// </summary>
/// <remarks>
/// The enum can grow as the recorder learns another way to treat a key event, so a host that switches over it keeps a
/// default branch.
/// </remarks>
public enum KeyChordRecordOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>
	/// The event changed no draft: an auto-repeat, a modifier-only press, an IME event, a key that cannot be bound,
	/// or a full draft.
	/// </summary>
	Ignored = 1,

	/// <summary>The stroke of the event was added to the draft.</summary>
	Recorded = 2,

	/// <summary>Escape without a modifier discarded the draft, which leaves the host to close its capture.</summary>
	Canceled = 3,

	/// <summary>
	/// Tab or Shift+Tab while <see cref="KeyChordRecorder.RecordPlainTab"/> is <see langword="false"/>:
	/// the event changed no draft, and the host leaves it unhandled so the focus moves out of the capture box.
	/// </summary>
	PassedOn = 4,
}

/// <summary>Collects the strokes a user presses to define a shortcut, the way a "define keybinding" box does.</summary>
/// <remarks>
/// <para>
/// A host feeds it one key-down event at a time, and the recorder keeps the strokes in a draft chord until the host
/// reads <see cref="Draft"/> and calls <see cref="Reset"/>.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>It ignores auto-repeat, a press of a modifier alone and a key that cannot be bound.</description>
/// </item>
/// <item><description>It treats Escape pressed alone as a cancel.</description></item>
/// <item><description><see cref="StrokeKind"/> says which reading of each press it records.</description></item>
/// <item>
/// <description>
/// <see cref="HeldModifiers"/> follows the modifiers held after the latest event, so the host can show the live text
/// of the draft followed by the modifiers held for the next stroke.
/// </description>
/// </item>
/// <item>
/// <description>
/// Tab and Shift+Tab are not recorded unless <see cref="RecordPlainTab"/> is set. The recorder returns
/// <see cref="KeyChordRecordOutcome.PassedOn"/> for them, so the focus can leave the box by keyboard.
/// </description>
/// </item>
/// <item><description>Tab with Control, Alt or Meta is recorded, so Ctrl+Tab stays bindable.</description></item>
/// <item><description>The recorder is not thread-safe: the host feeds it from its input thread.</description></item>
/// </list>
/// </remarks>
public sealed class KeyChordRecorder
{
	private KeyStrokeKind _strokeKind;

	/// <summary>The chord recorded so far, or the <see langword="default"/> chord while nothing is recorded.</summary>
	public KeyChord Draft { get; private set; }

	/// <summary>The modifiers held after the latest event.</summary>
	public KeyModifiers HeldModifiers { get; private set; }

	/// <summary>
	/// Whether the recorder records the reading of a press by character or the reading by position;
	/// the default is <see cref="KeyStrokeKind.Character"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not a member of <see cref="KeyStrokeKind"/>.
	/// </exception>
	/// <remarks>
	/// A shortcut editor sets it from a toggle such as "bind to the key position". A press whose key has no position,
	/// such as <c>F5</c>, records its stroke by character while the kind is <see cref="KeyStrokeKind.Position"/>,
	/// because no stroke by position could name it, and a press with no key, such as an IME-processed press,
	/// is ignored while the kind is <see cref="KeyStrokeKind.Character"/>.
	/// </remarks>
	public KeyStrokeKind StrokeKind
	{
		get => _strokeKind;
		set =>
			_strokeKind = Enum.IsDefined(value)
				? value
				: throw new ArgumentOutOfRangeException(nameof(StrokeKind), value, "The stroke kind is not defined.");
	}

	/// <summary>
	/// Whether the recorder records Tab and Shift+Tab as strokes; defaults to <see langword="false"/>, so they move
	/// the focus out of the capture box.
	/// </summary>
	/// <remarks>
	/// A host that binds plain Tab sets it, and the box then holds the focus against both keys. Tab with Control,
	/// Alt or Meta is recorded either way.
	/// </remarks>
	public bool RecordPlainTab { get; set; }

	/// <summary>Feeds the recorder one key-down event.</summary>
	/// <param name="press">
	/// The key press of the event, or <see langword="null"/> for a press of a modifier alone, an IME event or a key
	/// that cannot be bound. A <see cref="KeyStroke"/> converts to a press.
	/// </param>
	/// <param name="heldModifiers">The modifiers held with the event.</param>
	/// <param name="isRepeat">Whether the event is an auto-repeat of a key still held.</param>
	/// <returns>What the recorder did with the event.</returns>
	/// <remarks>
	/// A draft that already holds <see cref="KeyChord.MaxStrokes"/> strokes ignores further strokes, and the host
	/// reads it and resets. A host that gets <see cref="KeyChordRecordOutcome.PassedOn"/> leaves the event unhandled.
	/// </remarks>
	public KeyChordRecordOutcome Record(KeyPress? press, KeyModifiers heldModifiers, bool isRepeat = false)
	{
		HeldModifiers = heldModifiers;

		if (press is not { IsInitialized: true } || SelectStroke(press.Value) is not { } value)
			return KeyChordRecordOutcome.Ignored;

		if (!RecordPlainTab && value.Key == KeyCode.Tab && (value.Modifiers & ~KeyModifiers.Shift) == KeyModifiers.None)
			return KeyChordRecordOutcome.PassedOn;

		if (isRepeat)
			return KeyChordRecordOutcome.Ignored;

		if (value.Key == KeyCode.Escape && value.Modifiers == KeyModifiers.None)
		{
			Reset();
			return KeyChordRecordOutcome.Canceled;
		}

		if (Draft.StrokeCount >= KeyChord.MaxStrokes)
			return KeyChordRecordOutcome.Ignored;

		var strokes = new KeyStroke[Draft.StrokeCount + 1];

		Draft.Strokes.CopyTo(strokes);
		strokes[^1] = value;

		Draft = new KeyChord(strokes);

		return KeyChordRecordOutcome.Recorded;
	}

	private KeyStroke? SelectStroke(KeyPress press)
	{
		// A press of a key with no place has one reading, so the kind that the user asked for falls back to it.
		return StrokeKind == KeyStrokeKind.Position ? press.PositionStroke ?? press.CharacterStroke : press.CharacterStroke;
	}

	/// <summary>Discards the draft and the held modifiers, so the next event starts a new chord.</summary>
	public void Reset()
	{
		Draft = default;
		HeldModifiers = KeyModifiers.None;
	}
}
