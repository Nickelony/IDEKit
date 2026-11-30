using System.Collections.Frozen;
using System.Globalization;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// The words of one language for the modifiers and the named keys, such as the German <c>Strg</c> and <c>Entf</c>.
/// </summary>
/// <remarks>
/// <para>
/// A <c>KeyDisplayProfile</c> says how a platform writes a stroke, and a name profile says in which language
/// its words are spelled, so the two combine through the <c>Names</c> member of the display profile:
/// <c>KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(culture) }</c> renders <c>Strg+Entf</c>
/// for a German culture. The formatter and the parser read the same profile, so they agree.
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
/// <para>
/// The words of the built-in languages are Windows words, so they suit the Windows and Linux presets. A name wins
/// over the canonical member name and over a neutral English word of the display profile, which are the member name
/// of the key (ignoring spaces and case), <c>Esc</c>, <c>Return</c>, <c>Del</c> and <c>Forward Delete</c> for a key,
/// and <c>Control</c>, <c>Ctrl</c>, <c>Shift</c>, <c>Alt</c>, <c>Meta</c>, <c>Win</c> and <c>Super</c> for
/// a modifier. That word list is part of the contract, so adding a word changes the output of a host. The display
/// profile keeps everything else, as <c>KeyDisplayProfile.Names</c> says in full.
/// </para>
/// <para>
/// Two profiles are equal when both maps hold the same names, compared ordinally, so a host can compare two reads
/// of the keyboard layout to see whether the names changed.
/// </para>
/// </remarks>
public sealed class KeyNameProfile : IEquatable<KeyNameProfile>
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

	private readonly int _hashCode;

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

		_hashCode = ComputeHashCode(ModifierNames, KeyNames);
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
	/// <para>
	/// The package has names for German, French, Spanish, Italian and Polish. A profile is one shared instance
	/// for its language.
	/// </para>
	/// <para>
	/// A minor release may add a language, which changes the output of a host that passes a culture of that language.
	/// A host that wants fixed words builds its own profile.
	/// </para>
	/// </remarks>
	public static KeyNameProfile ForCulture(CultureInfo culture)
	{
		ArgumentNullException.ThrowIfNull(culture);

		return ForLanguage(culture.TwoLetterISOLanguageName);
	}

	/// <summary>Returns the profile of the language that a language tag names.</summary>
	/// <param name="languageTag">
	/// The tag of a language or a culture, such as <c>de</c>, <c>de-AT</c> or <c>pl_PL</c>; only the part before the
	/// first hyphen or underscore counts, and case does not.
	/// </param>
	/// <returns>
	/// The profile of the language, or <see cref="Neutral"/> when the package has no names for it or the tag is empty.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="languageTag"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host that localizes through a language tag, as <c>Nickelony.Toolkit.Localization</c> does, passes it here.
	/// It is the same lookup as <see cref="ForCulture"/>, which may learn languages in a minor release.
	/// </remarks>
	public static KeyNameProfile ForLanguage(string languageTag)
	{
		ArgumentNullException.ThrowIfNull(languageTag);

		int end = languageTag.AsSpan().IndexOfAny('-', '_');
		string language = end < 0 ? languageTag : languageTag[..end];

		return s_languages.GetValueOrDefault(language, Neutral);
	}

	/// <inheritdoc/>
	public bool Equals(KeyNameProfile? other)
	{
		if (other is null)
			return false;

		if (ReferenceEquals(this, other))
			return true;

		return _hashCode == other._hashCode && AreEqual(ModifierNames, other.ModifierNames) && AreEqual(KeyNames, other.KeyNames);
	}

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is KeyNameProfile other && Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode() => _hashCode;

	private static bool AreEqual<TKey>(IReadOnlyDictionary<TKey, string> left, IReadOnlyDictionary<TKey, string> right)
		where TKey : notnull
	{
		if (left.Count != right.Count)
			return false;

		foreach ((TKey key, string name) in left)
		{
			if (!right.TryGetValue(key, out string? other) || !string.Equals(name, other, StringComparison.Ordinal))
				return false;
		}

		return true;
	}

	// The entries compare without regard to order, so their hash contribution is order-independent as well.
	private static int ComputeHashCode(IReadOnlyDictionary<KeyModifiers, string> modifierNames, IReadOnlyDictionary<KeyCode, string> keyNames)
	{
		int hash = 0;

		foreach ((KeyModifiers modifier, string name) in modifierNames)
			hash ^= HashCode.Combine(modifier, name);

		foreach ((KeyCode key, string name) in keyNames)
			hash ^= HashCode.Combine(key, name);

		return hash;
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
		return new Dictionary<string, KeyNameProfile>(StringComparer.OrdinalIgnoreCase)
		{
			["de"] = new(
				new Dictionary<KeyModifiers, string>
				{
					[KeyModifiers.Control] = "Strg",
					[KeyModifiers.Shift] = "Umschalt",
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
					[KeyModifiers.Shift] = "Maj",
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
					[KeyModifiers.Shift] = "Mayús",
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
					[KeyModifiers.Shift] = "Maiusc",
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
				new Dictionary<KeyModifiers, string>(),
				new Dictionary<KeyCode, string>
				{
					[KeyCode.Space] = "Spacja",
					[KeyCode.PageUp] = "Page Up",
					[KeyCode.PageDown] = "Page Down",
				}
			),
		}.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
	}
}
