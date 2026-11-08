using System.Collections.Frozen;
using System.Text;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Represents one stroke: a <see cref="KeyCode"/> pressed while the <see cref="KeyModifiers"/> is held.</summary>
/// <remarks>
/// Instances created through the constructor always name a defined <see cref="KeyCode"/> member; the <see langword="default"/> value of this record
/// struct does not, so <see cref="IsInitialized"/> reports <see langword="false"/> for it.
/// </remarks>
public readonly record struct KeyStroke
{
	/// <summary>The modifier names the typed-text grammar accepts.</summary>
	/// <remarks>
	/// Aliases are accepted for typed input only and are never emitted.
	/// </remarks>
	private static readonly FrozenDictionary<string, KeyModifiers> s_modifierNames = new Dictionary<string, KeyModifiers>(
		StringComparer.OrdinalIgnoreCase
	)
	{
		["alt"] = KeyModifiers.Alt,
		["ctrl"] = KeyModifiers.Control,
		["control"] = KeyModifiers.Control,
		["shift"] = KeyModifiers.Shift,
		["cmd"] = KeyModifiers.Meta,
		["command"] = KeyModifiers.Meta,
		["meta"] = KeyModifiers.Meta,
		["super"] = KeyModifiers.Meta,
		["win"] = KeyModifiers.Meta,
		["windows"] = KeyModifiers.Meta,
	}.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

	/// <summary>The order <see cref="ToString"/> renders the modifiers in.</summary>
	private static readonly KeyModifiers[] s_renderedModifiers = [KeyModifiers.Control, KeyModifiers.Shift, KeyModifiers.Alt, KeyModifiers.Meta];

	/// <summary>
	/// The key names the typed-text grammar accepts: every <see cref="KeyCode"/> member name plus the main-row digit characters the default
	/// formatter renders.
	/// </summary>
	private static readonly FrozenDictionary<string, KeyCode> s_keyNames = CreateKeyNames();

	private static FrozenDictionary<string, KeyCode> CreateKeyNames()
	{
		var names = new Dictionary<string, KeyCode>(StringComparer.OrdinalIgnoreCase);

		foreach (KeyCode keyCode in Enum.GetValues<KeyCode>())
			names[Enum.GetName(keyCode)!] = keyCode;

		// The default formatter renders the main-row digits as their character, so the grammar accepts
		// the form the user sees in addition to the member name.
		names["0"] = KeyCode.D0;
		names["1"] = KeyCode.D1;
		names["2"] = KeyCode.D2;
		names["3"] = KeyCode.D3;
		names["4"] = KeyCode.D4;
		names["5"] = KeyCode.D5;
		names["6"] = KeyCode.D6;
		names["7"] = KeyCode.D7;
		names["8"] = KeyCode.D8;
		names["9"] = KeyCode.D9;

		return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
	}

	/// <param name="key">The primary key; must be a defined <see cref="KeyCode"/> member.</param>
	/// <param name="modifiers">The modifier flags pressed with the key; must not set undefined flags.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="key"/> is not a defined <see cref="KeyCode"/> member, or <paramref name="modifiers"/> sets bits outside the defined
	/// <see cref="KeyModifiers"/> flags.
	/// </exception>
	public KeyStroke(KeyCode key, KeyModifiers modifiers)
	{
		if (!Enum.IsDefined<KeyCode>(key))
			throw new ArgumentException("A key stroke must use a defined KeyCode member.", nameof(key));

		if (modifiers.HasUndefinedFlags())
			throw new ArgumentException("A key stroke must not use undefined modifier flags.", nameof(modifiers));

		Key = key;
		Modifiers = modifiers;
	}

	public KeyCode Key { get; }

	public KeyModifiers Modifiers { get; }

	public bool IsInitialized => Key != default;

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

		foreach (KeyModifiers modifier in s_renderedModifiers)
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
	/// This is an input grammar for typed text, not the persisted override format,
	/// and a stroke round-trips through <c>KeyDisplayTextFormatter.Default</c>. A <c>DesktopKeyDisplayTextFormatter</c>,
	/// over any profile, renders keypad keys as text such as <c>NumPad 0</c> or <c>Num 0</c>,
	/// and a platform profile renders <c>Esc</c> and <c>/</c>; the parser reads none of them. The stroke grammar
	/// is in the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md">key bindings guide</see>.
	/// </remarks>
	public static bool TryParse(string? text, out KeyStroke keyStroke)
	{
		keyStroke = default;

		if (string.IsNullOrWhiteSpace(text))
			return false;

		string[] parts = text.Split('+', StringSplitOptions.TrimEntries);

		KeyModifiers modifiers = KeyModifiers.None;
		KeyCode key = default;
		bool hasKey = false;

		foreach (string part in parts)
		{
			if (s_modifierNames.TryGetValue(part, out KeyModifiers modifier))
			{
				// A modifier that follows the key is not a stroke; modifiers must precede the key.
				if (hasKey)
					return false;

				modifiers |= modifier;
				continue;
			}

			// Only the final element may be the key, so a stroke never names two keys.
			if (hasKey || !s_keyNames.TryGetValue(part, out key))
				return false;

			hasKey = true;
		}

		if (!hasKey)
			return false;

		keyStroke = new KeyStroke(key, modifiers);
		return true;
	}
}
