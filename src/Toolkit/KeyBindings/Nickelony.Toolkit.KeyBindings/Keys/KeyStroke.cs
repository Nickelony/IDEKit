using System.Text;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Represents one stroke: a <see cref="KeyCode"/> pressed while the <see cref="KeyModifiers"/> is held.</summary>
/// <remarks>
/// Instances created through the constructor always name a defined <see cref="KeyCode"/> member; the <see langword="default"/> value of this record
/// struct does not, so <see cref="IsInitialized"/> reports <see langword="false"/> for it.
/// </remarks>
public readonly record struct KeyStroke
{
	/// <param name="key">The primary key; must be a defined <see cref="KeyCode"/> member.</param>
	/// <param name="modifiers">The modifier flags pressed with the key; must not set undefined flags.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="key"/> is not a defined <see cref="KeyCode"/> member, <paramref name="modifiers"/> sets bits
	/// outside the defined <see cref="KeyModifiers"/> flags, or <paramref name="key"/> is the double tap of a modifier
	/// and <paramref name="modifiers"/> is not <see cref="KeyModifiers.None"/>.
	/// </exception>
	public KeyStroke(KeyCode key, KeyModifiers modifiers)
	{
		if (!Enum.IsDefined<KeyCode>(key))
			throw new ArgumentException("A key stroke must use a defined KeyCode member.", nameof(key));

		if (modifiers.HasUndefinedFlags())
			throw new ArgumentException("A key stroke must not use undefined modifier flags.", nameof(modifiers));

		// The double tap of a modifier is the modifier alone, so a stroke that held another one down is no double tap.
		if (KeyCodeRules.IsDoubleTap(key) && modifiers != KeyModifiers.None)
			throw new ArgumentException("The double tap of a modifier takes no modifiers.", nameof(modifiers));

		Key = key;
		Modifiers = modifiers;
	}

	public KeyCode Key { get; }

	public KeyModifiers Modifiers { get; }

	public bool IsInitialized => Key != default;

	/// <summary>Whether the stroke is a press of a mouse button or the double tap of a modifier, which is always a chord of one stroke.</summary>
	/// <remarks>
	/// <see cref="KeyChord"/> refuses a gesture beside another stroke, so a gesture never starts or continues a sequence.
	/// </remarks>
	public bool IsGesture => KeyCodeRules.IsGesture(Key);

	/// <summary>Creates a stroke when the key and the modifiers can form one.</summary>
	/// <param name="key">The primary input.</param>
	/// <param name="modifiers">The modifiers held with it.</param>
	/// <param name="keyStroke">The stroke when the method returns <see langword="true"/>; otherwise, the <see langword="default"/> stroke.</param>
	/// <returns><see langword="true"/> when the constructor would accept the arguments; otherwise, <see langword="false"/>.</returns>
	internal static bool TryCreate(KeyCode key, KeyModifiers modifiers, out KeyStroke keyStroke)
	{
		bool isValid =
			Enum.IsDefined<KeyCode>(key)
			&& !modifiers.HasUndefinedFlags()
			&& (!KeyCodeRules.IsDoubleTap(key) || modifiers == KeyModifiers.None);

		keyStroke = isValid ? new KeyStroke(key, modifiers) : default;

		return isValid;
	}

	/// <summary>Renders the stroke with the canonical names, such as <c>Control+Shift+S</c> or <c>Meta+Enter</c>.</summary>
	/// <returns>
	/// The text <see cref="TryParse(string?, out KeyStroke)"/> reads back, or an empty string for the <see langword="default"/> value.
	/// </returns>
	/// <remarks>
	/// The modifiers come in the order Control, Shift, Alt, Meta, and a main-row digit renders as its character. The text is for a log
	/// line or a debugger and equals what <c>KeyDisplayTextFormatter.Default</c> renders. It ignores the host's platform profile, so a window shows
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

		if (Key is >= KeyCode.D0 and <= KeyCode.D9)
			text.Append((char)('0' + (Key - KeyCode.D0)));
		else
			text.Append(Key);

		return text.ToString();
	}

	/// <summary>Tries to parse a single stroke from text a user typed, such as <c>Ctrl+S</c> or <c>ctrl + s</c>.</summary>
	/// <param name="text">The text to parse.</param>
	/// <param name="keyStroke">
	/// The parsed stroke when the method returns <see langword="true"/>; otherwise, the <see langword="default"/> stroke.
	/// </param>
	/// <returns><see langword="true"/> when the text is a single valid stroke; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// This is an input
	/// grammar for typed text, not the persisted override format, and a stroke round-trips through <c>KeyDisplayTextFormatter.Default</c>.
	/// The text a <c>DesktopKeyDisplayTextFormatter</c> renders over a profile, such as <c>NumPad 0</c>, <c>Esc</c> or <c>⇧⌘Z</c>,
	/// and a host's own aliases, are read by <see cref="KeyTextParser"/>, which this method is the canonical case of. The stroke grammar
	/// is in the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md">key bindings guide</see>.
	/// </remarks>
	public static bool TryParse(string? text, out KeyStroke keyStroke) => KeyTextParser.Canonical.TryParseStroke(text, out keyStroke);
}
