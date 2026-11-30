using System.Collections.Frozen;
using System.Globalization;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// The words of one language for the modifiers and the named keys, such as the German <c>Strg</c> and <c>Entf</c>.
/// </summary>
/// <remarks>
/// <para>
/// A <c>KeyDisplayProfile</c> says how a platform writes a stroke, and a name profile says in which language
/// its words are spelled, so the two combine: <c>new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows,
/// culture)</c> renders <c>Strg+Entf</c> for a German culture, and the macOS glyphs stay glyphs.
/// </para>
/// <para>
/// A profile names only what its language spells differently from the neutral text, so a key or a modifier it lacks
/// keeps the text of the display profile. It names no letter, digit, function key, keypad key or gesture, and
/// the text of a key that the keyboard prints in English everywhere (<c>Tab</c>, <c>Esc</c>, <c>Pause</c>)
/// is left to the display profile.
/// </para>
/// <para>
/// The names are for display and for typed input. The override codec, <see cref="KeyStroke.ToString"/>
/// and every saved form write the canonical names, whatever the language.
/// </para>
/// </remarks>
public sealed class KeyNameProfile
{
	private static readonly FrozenDictionary<KeyModifiers, string> s_noModifierNames = FrozenDictionary<KeyModifiers, string>.Empty;
	private static readonly FrozenDictionary<KeyCode, string> s_noKeyNames = FrozenDictionary<KeyCode, string>.Empty;

	/// <summary>The profile that names nothing, so the display profile writes every word.</summary>
	/// <remarks>
	/// It is the profile of a culture the package has no names for, such as English, whose words the display
	/// presets already write.
	/// </remarks>
	public static KeyNameProfile Neutral { get; } = new(s_noModifierNames, s_noKeyNames);

	private static readonly FrozenDictionary<string, KeyNameProfile> s_languages = CreateLanguages();

	/// <summary>Creates a profile from the words a host or a keyboard layout supplies.</summary>
	/// <param name="modifierNames">
	/// The name of each modifier it spells; each key is exactly one defined modifier, and each name is neither empty
	/// nor whitespace-only.
	/// </param>
	/// <param name="keyNames">The name of each key it spells; each key is a defined member.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="modifierNames"/> or <paramref name="keyNames"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// A key is no single defined modifier or no defined member, a name is <see langword="null"/>, empty or
	/// whitespace-only, or two modifiers, or two keys, share a name without regard to case, so the name could not read
	/// back as both.
	/// </exception>
	/// <remarks>The dictionaries are copied, so a later change of an assigned dictionary does not change the profile.</remarks>
	public KeyNameProfile(IReadOnlyDictionary<KeyModifiers, string> modifierNames, IReadOnlyDictionary<KeyCode, string> keyNames)
	{
		ArgumentNullException.ThrowIfNull(modifierNames);
		ArgumentNullException.ThrowIfNull(keyNames);

		foreach ((KeyModifiers modifier, string name) in modifierNames)
		{
			if (!KeyModifierRules.IsSingleDefinedModifier(modifier))
				throw new ArgumentException("Each modifier of the names must be exactly one defined modifier.", nameof(modifierNames));

			ValidateName(name, nameof(modifierNames));
		}

		foreach ((KeyCode key, string name) in keyNames)
		{
			if (!Enum.IsDefined(key))
				throw new ArgumentException($"The key {(int)key} of the names is not a defined member.", nameof(keyNames));

			ValidateName(name, nameof(keyNames));
		}

		ValidateNamesDiffer(modifierNames.Values, nameof(modifierNames));
		ValidateNamesDiffer(keyNames.Values, nameof(keyNames));

		ModifierNames = modifierNames.ToFrozenDictionary();
		KeyNames = keyNames.ToFrozenDictionary();
	}

	/// <summary>The modifiers that the profile spells, with their names.</summary>
	public IReadOnlyDictionary<KeyModifiers, string> ModifierNames { get; }

	/// <summary>The keys that the profile spells, with their names.</summary>
	public IReadOnlyDictionary<KeyCode, string> KeyNames { get; }

	/// <summary>Returns the profile of the language of a culture.</summary>
	/// <param name="culture">
	/// The culture whose language selects the profile, so <c>de-AT</c> and <c>de-CH</c> select the German one.
	/// </param>
	/// <returns>
	/// The profile of the language of <paramref name="culture"/>, or <see cref="Neutral"/> when the package has
	/// no names for it, such as for English and for the invariant culture.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The package has names for German, French, Spanish, Italian and Polish. A profile is one shared instance
	/// for its language.
	/// </remarks>
	public static KeyNameProfile ForCulture(CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);

		return s_languages.GetValueOrDefault(culture.TwoLetterISOLanguageName, Neutral);
	}

	private static void ValidateName(string? name, string parameterName)
	{
		if (string.IsNullOrWhiteSpace(name))
			throw new ArgumentException("A name must not be null, empty or whitespace-only.", parameterName);
	}

	private static void ValidateNamesDiffer(IEnumerable<string> names, string parameterName)
	{
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach (string name in names)
		{
			if (!seen.Add(name))
				throw new ArgumentException($"The name '{name}' spells more than one entry, so it could not read back as each.", parameterName);
		}
	}

	private static FrozenDictionary<string, KeyNameProfile> CreateLanguages()
	{
		return new Dictionary<string, KeyNameProfile>
		{
			["de"] = new(
				new Dictionary<KeyModifiers, string>
				{
					[KeyModifiers.Control] = "Strg",
					[KeyModifiers.Shift] = "Umschalt",
					[KeyModifiers.Alt] = "Alt",
				},
				new Dictionary<KeyCode, string>
				{
					[KeyCode.Backspace] = "Rücktaste",
					[KeyCode.Enter] = "Eingabe",
					[KeyCode.Space] = "Leertaste",
					[KeyCode.PageUp] = "Bild auf",
					[KeyCode.PageDown] = "Bild ab",
					[KeyCode.End] = "Ende",
					[KeyCode.Home] = "Pos1",
					[KeyCode.Insert] = "Einfg",
					[KeyCode.Delete] = "Entf",
					[KeyCode.PrintScreen] = "Druck",
				}
			),
			["fr"] = new(
				new Dictionary<KeyModifiers, string>
				{
					[KeyModifiers.Control] = "Ctrl",
					[KeyModifiers.Shift] = "Maj",
					[KeyModifiers.Alt] = "Alt",
				},
				new Dictionary<KeyCode, string>
				{
					[KeyCode.Backspace] = "Retour arrière",
					[KeyCode.Enter] = "Entrée",
					[KeyCode.Space] = "Espace",
					[KeyCode.End] = "Fin",
					[KeyCode.Insert] = "Inser",
					[KeyCode.Delete] = "Suppr",
				}
			),
			["es"] = new(
				new Dictionary<KeyModifiers, string>
				{
					[KeyModifiers.Control] = "Ctrl",
					[KeyModifiers.Shift] = "Mayús",
					[KeyModifiers.Alt] = "Alt",
				},
				new Dictionary<KeyCode, string>
				{
					[KeyCode.Backspace] = "Retroceso",
					[KeyCode.PageUp] = "Re Pág",
					[KeyCode.PageDown] = "Av Pág",
					[KeyCode.End] = "Fin",
					[KeyCode.Home] = "Inicio",
					[KeyCode.Delete] = "Supr",
				}
			),
			["it"] = new(
				new Dictionary<KeyModifiers, string>
				{
					[KeyModifiers.Control] = "Ctrl",
					[KeyModifiers.Shift] = "Maiusc",
					[KeyModifiers.Alt] = "Alt",
				},
				new Dictionary<KeyCode, string>
				{
					[KeyCode.Enter] = "Invio",
					[KeyCode.End] = "Fine",
					[KeyCode.Insert] = "Ins",
					[KeyCode.Delete] = "Canc",
				}
			),
			["pl"] = new(
				new Dictionary<KeyModifiers, string>
				{
					[KeyModifiers.Control] = "Ctrl",
					[KeyModifiers.Shift] = "Shift",
					[KeyModifiers.Alt] = "Alt",
				},
				new Dictionary<KeyCode, string>
				{
					[KeyCode.Space] = "Spacja",
					[KeyCode.PageUp] = "Page Up",
					[KeyCode.PageDown] = "Page Down",
				}
			),
		}.ToFrozenDictionary();
	}
}
