using System.Text;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Represents one stroke: a <see cref="KeyCode"/> pressed while the <see cref="KeyModifiers"/> is held.
/// </summary>
/// <remarks>
/// <para>
/// Instances created through the constructor always name a defined <see cref="KeyCode"/> member;
/// the <see langword="default"/> value of this record struct does not, so <see cref="IsInitialized"/> reports
/// <see langword="false"/> for it.
/// </para>
/// <para>
/// A stroke names its key by character, which follows the active layout, or by position, which keeps its place
/// on every layout (<see cref="Kind"/>). Equality compares the kind too, so <c>Control+W</c> and <c>Control+[W]</c>
/// are two strokes. Whether they name one key is a question about a layout, which the conflict rules of the key binding
/// service answer.
/// </para>
/// </remarks>
public readonly record struct KeyStroke
{
	/// <summary>Creates a stroke that names its key by character.</summary>
	/// <param name="key">The primary key; must be a defined <see cref="KeyCode"/> member.</param>
	/// <param name="modifiers">The modifier flags pressed with the key; must not set undefined flags.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="key"/> is not a defined <see cref="KeyCode"/> member, <paramref name="modifiers"/> sets bits
	/// outside the defined <see cref="KeyModifiers"/> flags, or <paramref name="key"/> is the double tap of a modifier
	/// and <paramref name="modifiers"/> is not <see cref="KeyModifiers.None"/>.
	/// </exception>
	public KeyStroke(KeyCode key, KeyModifiers modifiers)
		: this(key, modifiers, KeyStrokeKind.Character) { }

	/// <summary>Creates a stroke that names its key by character or by position.</summary>
	/// <param name="key">
	/// The primary key; must be a defined <see cref="KeyCode"/> member, and a key of the position set
	/// for a position stroke.
	/// </param>
	/// <param name="modifiers">The modifier flags pressed with the key; must not set undefined flags.</param>
	/// <param name="kind">Whether the stroke names the key by character or by position.</param>
	/// <exception cref="ArgumentException">
	/// The stroke is invalid, because one of these holds:
	/// <list type="bullet">
	/// <item><description><paramref name="key"/> is not a defined <see cref="KeyCode"/> member.</description></item>
	/// <item>
	/// <description>
	/// <paramref name="modifiers"/> sets bits outside the defined <see cref="KeyModifiers"/> flags.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <paramref name="key"/> is the double tap of a modifier and <paramref name="modifiers"/>
	/// is not <see cref="KeyModifiers.None"/>.
	/// </description>
	/// </item>
	/// <item><description><paramref name="kind"/> is not a defined member.</description></item>
	/// <item>
	/// <description>
	/// <paramref name="kind"/> is <see cref="KeyStrokeKind.Position"/> and <paramref name="key"/> has no position.
	/// </description>
	/// </item>
	/// </list>
	/// </exception>
	/// <remarks>
	/// A function key, an arrow, Enter, a keypad key, a media key and a gesture are the same key on every layout,
	/// so a position would be a second spelling of one binding, and the constructor refuses it.
	/// </remarks>
	public KeyStroke(KeyCode key, KeyModifiers modifiers, KeyStrokeKind kind)
	{
		if (!Enum.IsDefined<KeyCode>(key))
			throw new ArgumentException("A key stroke must use a defined KeyCode member.", nameof(key));

		if (modifiers.HasUndefinedFlags())
			throw new ArgumentException("A key stroke must not use undefined modifier flags.", nameof(modifiers));

		// The double tap of a modifier is the modifier alone, so a stroke that held another one down is no double tap.
		if (KeyCodeRules.IsDoubleTap(key) && modifiers != KeyModifiers.None)
			throw new ArgumentException("The double tap of a modifier takes no modifiers.", nameof(modifiers));

		if (!Enum.IsDefined(kind))
			throw new ArgumentException("A key stroke must use a defined KeyStrokeKind member.", nameof(kind));

		if (kind == KeyStrokeKind.Position && !KeyCodeRules.IsPosition(key))
			throw new ArgumentException("A key stroke by position must name a key of the position set.", nameof(key));

		Key = key;
		Modifiers = modifiers;
		Kind = kind;
	}

	/// <summary>The primary key of the stroke; the default value when the stroke names no key.</summary>
	public KeyCode Key { get; }

	/// <summary>
	/// The modifier keys held with <see cref="Key"/>; <see cref="KeyModifiers.None"/> for a bare key.
	/// </summary>
	public KeyModifiers Modifiers { get; }

	/// <summary>
	/// Whether the stroke names its key by character or by position;
	/// <see cref="KeyStrokeKind.Character"/> for the <see langword="default"/> value.
	/// </summary>
	public KeyStrokeKind Kind { get; }

	/// <summary>Whether the stroke names a key, which the default value does not.</summary>
	public bool IsInitialized => Key != default;

	/// <summary>
	/// Whether the stroke is a press of a mouse button or the double tap of a modifier, which is always a chord
	/// of one stroke.
	/// </summary>
	/// <remarks>
	/// <see cref="KeyChord"/> refuses a gesture beside another stroke, so a gesture never starts or continues
	/// a sequence.
	/// </remarks>
	public bool IsGesture => KeyCodeRules.IsGesture(Key);

	/// <summary>Creates a stroke when the key, the modifiers and the kind can form one.</summary>
	/// <param name="key">The primary input.</param>
	/// <param name="modifiers">The modifiers held with it.</param>
	/// <param name="kind">Whether the stroke names the key by character or by position.</param>
	/// <param name="keyStroke">
	/// The stroke when the method returns <see langword="true"/>; otherwise, the <see langword="default"/> stroke.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the constructor would accept the arguments; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool TryCreate(KeyCode key, KeyModifiers modifiers, KeyStrokeKind kind, out KeyStroke keyStroke)
	{
		bool isValid =
			Enum.IsDefined<KeyCode>(key)
			&& !modifiers.HasUndefinedFlags()
			&& (!KeyCodeRules.IsDoubleTap(key) || modifiers == KeyModifiers.None)
			&& Enum.IsDefined(kind)
			&& (kind == KeyStrokeKind.Character || KeyCodeRules.IsPosition(key));

		keyStroke = isValid ? new KeyStroke(key, modifiers, kind) : default;

		return isValid;
	}

	/// <summary>Creates a stroke by character when the key and the modifiers can form one.</summary>
	/// <param name="key">The primary input.</param>
	/// <param name="modifiers">The modifiers held with it.</param>
	/// <param name="keyStroke">
	/// The stroke when the method returns <see langword="true"/>; otherwise, the <see langword="default"/> stroke.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the constructor would accept the arguments; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool TryCreate(KeyCode key, KeyModifiers modifiers, out KeyStroke keyStroke) =>
		TryCreate(key, modifiers, kind: KeyStrokeKind.Character, out keyStroke);

	/// <summary>
	/// Renders the stroke with the canonical names,
	/// such as <c>Control+Shift+S</c>, <c>Meta+Enter</c> or, by position, <c>Control+[W]</c>.
	/// </summary>
	/// <returns>
	/// The text <see cref="TryParse(string?, out KeyStroke)"/> reads back, or an empty string
	/// for the <see langword="default"/> value.
	/// </returns>
	/// <remarks>
	/// The modifiers come in the order Control, Shift, Alt, Meta, and a main-row digit renders as its character.
	/// A stroke by position wraps its key in brackets, as <c>[1]</c> and <c>Alt+[LeftBracket]</c> do, so the text
	/// tells it from a stroke by character. The text is for a log line or a debugger and equals
	/// what <c>KeyDisplayTextFormatter.Default</c> renders. It ignores the host's platform profile, so a window shows
	/// a stroke through the host's own formatter.
	/// </remarks>
	public override string ToString()
	{
		if (!IsInitialized)
			return string.Empty;

		var text = new StringBuilder();

		foreach (KeyModifiers modifier in KeyModifierRules.CanonicalOrder)
		{
			if ((Modifiers & modifier) != KeyModifiers.None)
				text.Append(modifier).Append('+');
		}

		text.Append(KeyTextNames.GetCanonicalKeyText(this));

		return text.ToString();
	}

	/// <summary>
	/// Tries to parse a single stroke from text a user typed,
	/// such as <c>Ctrl+S</c>, <c>ctrl + s</c> or, by position, <c>Ctrl+[W]</c>.
	/// </summary>
	/// <param name="text">The text to parse.</param>
	/// <param name="keyStroke">
	/// The parsed stroke
	/// when the method returns <see langword="true"/>; otherwise, the <see langword="default"/> stroke.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the text is a single valid stroke; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// This is an input grammar for typed text, not the persisted override format, and a stroke
	/// round-trips through <c>KeyDisplayTextFormatter.Default</c>. The text a <c>DesktopKeyDisplayTextFormatter</c>
	/// renders over a profile, such as <c>NumPad 0</c>, <c>Esc</c> or <c>⇧⌘Z</c>, and a host's own aliases,
	/// are read by <see cref="KeyTextParser"/>, which this method is the canonical case of. The stroke grammar is in
	/// the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md">key bindings guide</see>.
	/// </remarks>
	public static bool TryParse(string? text, out KeyStroke keyStroke) => KeyTextParser.Canonical.TryParseStroke(text, out keyStroke);

	/// <summary>
	/// Tries to parse a single stroke from text a user typed in the words of a language,
	/// such as <c>Strg+Umschalt+S</c> for the German names.
	/// </summary>
	/// <param name="text">The text to parse.</param>
	/// <param name="names">
	/// The names of the modifiers and keys that the text may use, in addition to the canonical names, such as
	/// <c>KeyNameProfile.ForCulture(culture)</c>; the neutral profile reads the canonical names only.
	/// </param>
	/// <param name="keyStroke">
	/// The parsed stroke when the method returns <see langword="true"/>; otherwise, the <see langword="default"/> stroke.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the text is a single valid stroke; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="names"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The stroke is the same value whichever words wrote it, because the persisted override format and
	/// <see cref="ToString"/> keep the canonical names. This reads typed input, which is the canonical grammar plus
	/// the words of the names; the text that a display profile writes, such as <c>NumPad 0</c> or <c>Esc</c>, is read
	/// by <c>KeyDisplayProfile.CreateParser</c>.
	/// </remarks>
	public static bool TryParse(string? text, KeyNameProfile names, out KeyStroke keyStroke)
	{
		ArgumentNullException.ThrowIfNull(names);

		return KeyTextParser.ForNames(names).TryParseStroke(text, out keyStroke);
	}
}
