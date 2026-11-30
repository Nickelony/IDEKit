using System.Collections.Frozen;
using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Reads the text of a key stroke or a key chord that the user typed or that a display profile rendered.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Canonical"/> reads the canonical names: the <see cref="KeyCode"/> member names, the main-row digits,
/// and the modifier aliases <c>ctrl</c>, <c>cmd</c>, <c>command</c>, <c>super</c>, <c>win</c> and <c>windows</c>.
/// <see cref="KeyStroke.TryParse(string?, out KeyStroke)"/> and <see cref="KeyChord.TryParse(string?, out KeyChord)"/> read those names.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// <c>KeyDisplayProfile.CreateParser</c> adds the text a display profile renders,
/// such as <c>NumPad 0</c> or <c>Esc</c>, and over the macOS profile the glyph modifiers written
/// without a separator (<c>⇧⌘Z</c>), so a shortcut editor reads back the text it showed.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="WithNames"/> adds the words of a language or a keyboard layout, such as the German <c>Strg</c>
/// and <c>Entf</c>, to the names the parser reads. <see cref="KeyStroke.TryParse(string?, KeyNameProfile, out KeyStroke)"/>
/// and <see cref="KeyChord.TryParse(string?, KeyNameProfile, out KeyChord)"/> read the words of a language.
/// </description>
/// </item>
/// <item>
/// <description>
/// A parser is immutable. <see cref="WithModifierAlias"/>, <see cref="WithoutModifierAlias"/>,
/// <see cref="WithKeyAlias"/> and <see cref="WithoutKeyAlias"/> return copies with another alias set.
/// </description>
/// </item>
/// <item>
/// <description>
/// The rendered labels of the profile are aliases too, and a label wins over a canonical name when both spell
/// the same text, such as the macOS <c>Delete</c> for the Backspace key. Matching ignores case.
/// </description>
/// </item>
/// <item>
/// <description>
/// A stroke is modifiers joined by <c>+</c> (whitespace around it is ignored), by the separator of the profile,
/// or by nothing after a glyph, and then one key.
/// </description>
/// </item>
/// <item>
/// <description>
/// A chord is strokes separated by a space, a tab, a comma or the stroke separator of the profile, and a run
/// of separators is tolerated.
/// </description>
/// </item>
/// <item>
/// <description>
/// A key label may hold a space, so the parser tries each label that fits and keeps the reading that consumes
/// the whole text.
/// </description>
/// </item>
/// <item>
/// <description>
/// A key in brackets, such as <c>Ctrl+[W]</c>, is a stroke by position. Only a whole canonical
/// name of a key of the position set is read between the brackets, never a label of a display profile or an alias,
/// so <c>[Comma]</c> is a stroke by position and <c>[,]</c> is not.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class KeyTextParser
{
	private static readonly FrozenDictionary<string, KeyModifiers> s_canonicalModifiers = new Dictionary<string, KeyModifiers>(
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

	private readonly FrozenDictionary<string, KeyModifiers> _modifiers;
	private readonly FrozenDictionary<string, KeyCode> _keys;
	private readonly LabelEntry<KeyModifiers>[] _modifierLabels;
	private readonly LabelEntry<KeyCode>[] _keyLabels;

	private readonly string _modifierSeparator;
	private readonly string _strokeSeparator;

	private KeyTextParser(
		FrozenDictionary<string, KeyModifiers> modifiers,
		FrozenDictionary<string, KeyCode> keys,
		string modifierSeparator,
		string strokeSeparator
	)
	{
		_modifiers = modifiers;
		_keys = keys;
		_modifierSeparator = modifierSeparator;
		_strokeSeparator = strokeSeparator;

		// The longest label is tried first, so a label that holds a shorter one, such as "Num 0" and "Num", is read whole.
		_modifierLabels =
		[
			.. modifiers.Select(pair => new LabelEntry<KeyModifiers>(pair.Key, pair.Value)).OrderByDescending(label => label.Text.Length),
		];

		_keyLabels = [.. keys.Select(pair => new LabelEntry<KeyCode>(pair.Key, pair.Value)).OrderByDescending(label => label.Text.Length)];
	}

	/// <summary>
	/// The parser of the canonical names,
	/// which <see cref="KeyStroke.TryParse(string?, out KeyStroke)"/> and <see cref="KeyChord.TryParse(string?, out KeyChord)"/> use.
	/// </summary>
	public static KeyTextParser Canonical { get; } = CreateCanonical();

	private static readonly ConditionalWeakTable<KeyNameProfile, KeyTextParser> s_nameParsers = new();

	/// <summary>
	/// Returns the parser of the canonical names and the names of a profile, which
	/// <see cref="KeyStroke.TryParse(string?, KeyNameProfile, out KeyStroke)"/> and
	/// <see cref="KeyChord.TryParse(string?, KeyNameProfile, out KeyChord)"/> use.
	/// </summary>
	/// <remarks>
	/// The table keys a parser by the instance of the profile and drops it with the profile, so the shared profile of a
	/// language builds its parser once, and a profile that a host builds again on each call builds a parser each time
	/// and leaves nothing behind.
	/// </remarks>
	internal static KeyTextParser ForNames(KeyNameProfile names) => s_nameParsers.GetValue(names, static key => Canonical.WithNames(key));

	/// <summary>
	/// Returns a parser that reads the given labels and the names this parser reads, and joins text
	/// with the given separators.
	/// </summary>
	/// <remarks>
	/// A label replaces a name of the same text, so the label of a profile wins over a canonical name.
	/// </remarks>
	internal KeyTextParser WithLabels(
		IEnumerable<KeyValuePair<string, KeyModifiers>> modifierLabels,
		IEnumerable<KeyValuePair<string, KeyCode>> keyLabels,
		string modifierSeparator,
		string strokeSeparator
	)
	{
		var modifiers = new Dictionary<string, KeyModifiers>(_modifiers, StringComparer.OrdinalIgnoreCase);
		var keys = new Dictionary<string, KeyCode>(_keys, StringComparer.OrdinalIgnoreCase);

		foreach ((string label, KeyModifiers modifier) in modifierLabels)
			modifiers[label] = modifier;

		foreach ((string label, KeyCode key) in keyLabels)
			keys[label] = key;

		return new KeyTextParser(
			modifiers: modifiers.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
			keys: keys.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
			modifierSeparator,
			strokeSeparator
		);
	}

	private static KeyTextParser CreateCanonical()
	{
		var keys = new Dictionary<string, KeyCode>(StringComparer.OrdinalIgnoreCase);

		foreach (KeyCode key in Enum.GetValues<KeyCode>())
			keys[key.ToString()] = key;

		// The default formatter renders the main-row digits as their character, so the grammar accepts the form the user sees too.
		for (KeyCode digit = KeyCode.D0; digit <= KeyCode.D9; digit++)
			keys[((char)('0' + (digit - KeyCode.D0))).ToString()] = digit;

		return new KeyTextParser(
			modifiers: s_canonicalModifiers,
			keys: keys.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
			modifierSeparator: "+",
			strokeSeparator: ", "
		);
	}

	/// <summary>Returns a parser that also reads the names of a name profile, and the names this parser reads.</summary>
	/// <param name="names">
	/// The words of a language or a keyboard layout; a name replaces a name of the same text, so it wins over a
	/// canonical name.
	/// </param>
	/// <returns>The parser with the names; this parser when <paramref name="names"/> names nothing.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="names"/> is <see langword="null"/>.</exception>
	public KeyTextParser WithNames(KeyNameProfile names)
	{
		ArgumentNullException.ThrowIfNull(names);

		if (names.ModifierNames.Count == 0 && names.KeyNames.Count == 0)
			return this;

		return WithLabels(
			modifierLabels: names.ModifierNames.Select(pair => KeyValuePair.Create(pair.Value, pair.Key)),
			keyLabels: names.KeyNames.Select(pair => KeyValuePair.Create(pair.Value, pair.Key)),
			_modifierSeparator,
			_strokeSeparator
		);
	}

	/// <summary>Returns a parser that also reads a text as a modifier.</summary>
	/// <param name="alias">The text, such as <c>option</c>.</param>
	/// <param name="modifier">The modifier the text names; exactly one defined flag.</param>
	/// <returns>The parser with the alias; an existing alias of the same text is replaced.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="alias"/> is <see langword="null"/>, empty or whitespace-only,
	/// or <paramref name="modifier"/> is not exactly one defined modifier.
	/// </exception>
	public KeyTextParser WithModifierAlias(string alias, KeyModifiers modifier)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(alias);

		if (!KeyModifierRules.IsSingleDefinedModifier(modifier))
			throw new ArgumentException("The alias names exactly one defined modifier.", nameof(modifier));

		var modifiers = new Dictionary<string, KeyModifiers>(_modifiers, StringComparer.OrdinalIgnoreCase) { [alias] = modifier };

		return new KeyTextParser(
			modifiers: modifiers.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
			keys: _keys,
			modifierSeparator: _modifierSeparator,
			strokeSeparator: _strokeSeparator
		);
	}

	/// <summary>Returns a parser without the alias of a modifier.</summary>
	/// <param name="alias">
	/// The text to remove, such as <c>win</c>; a text the parser does not read changes nothing.
	/// </param>
	/// <returns>The parser without the alias.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="alias"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public KeyTextParser WithoutModifierAlias(string alias)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(alias);

		var modifiers = new Dictionary<string, KeyModifiers>(_modifiers, StringComparer.OrdinalIgnoreCase);

		return modifiers.Remove(alias)
			? new KeyTextParser(
				modifiers: modifiers.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
				keys: _keys,
				modifierSeparator: _modifierSeparator,
				strokeSeparator: _strokeSeparator
			)
			: this;
	}

	/// <summary>Returns a parser that also reads a text as a key.</summary>
	/// <param name="alias">The text, such as <c>Del</c>.</param>
	/// <param name="key">The key the text names; a defined member.</param>
	/// <returns>The parser with the alias; an existing alias of the same text is replaced.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="alias"/> is <see langword="null"/>, empty or whitespace-only,
	/// or <paramref name="key"/> is not a defined member.
	/// </exception>
	public KeyTextParser WithKeyAlias(string alias, KeyCode key)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(alias);

		if (!Enum.IsDefined(key))
			throw new ArgumentException("The alias names a defined key.", nameof(key));

		var keys = new Dictionary<string, KeyCode>(_keys, StringComparer.OrdinalIgnoreCase) { [alias] = key };

		return new KeyTextParser(
			modifiers: _modifiers,
			keys: keys.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
			modifierSeparator: _modifierSeparator,
			strokeSeparator: _strokeSeparator
		);
	}

	/// <summary>Returns a parser without the alias of a key.</summary>
	/// <param name="alias">The text to remove; a text the parser does not read changes nothing.</param>
	/// <returns>The parser without the alias.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="alias"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public KeyTextParser WithoutKeyAlias(string alias)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(alias);

		var keys = new Dictionary<string, KeyCode>(_keys, StringComparer.OrdinalIgnoreCase);

		return keys.Remove(alias)
			? new KeyTextParser(
				modifiers: _modifiers,
				keys: keys.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
				modifierSeparator: _modifierSeparator,
				strokeSeparator: _strokeSeparator
			)
			: this;
	}

	/// <summary>
	/// Tries to read a single stroke, such as <c>Ctrl+S</c>, <c>ctrl + s</c> or, over a profile, <c>⇧⌘Z</c>.
	/// </summary>
	/// <param name="text">The text to read.</param>
	/// <param name="keyStroke">
	/// The stroke when the method returns <see langword="true"/>; otherwise, the <see langword="default"/> stroke.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the text is a single valid stroke; otherwise, <see langword="false"/>.
	/// </returns>
	public bool TryParseStroke(string? text, out KeyStroke keyStroke)
	{
		keyStroke = default;

		if (string.IsNullOrWhiteSpace(text))
			return false;

		string trimmed = text.Trim();

		foreach ((int end, KeyStroke stroke) in MatchStrokes(trimmed, 0, KeyModifiers.None))
		{
			if (end == trimmed.Length)
			{
				keyStroke = stroke;
				return true;
			}
		}

		return false;
	}

	/// <summary>Tries to read a chord, such as <c>Ctrl+K Ctrl+S</c> or <c>ctrl+k, ctrl+s</c>.</summary>
	/// <param name="text">The text to read.</param>
	/// <param name="keyChord">
	/// The chord when the method returns <see langword="true"/>; otherwise, the <see langword="default"/> chord.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the text is a valid chord
	/// of at most <see cref="KeyChord.MaxStrokeCount"/> strokes; otherwise, <see langword="false"/>.
	/// </returns>
	public bool TryParseChord(string? text, out KeyChord keyChord)
	{
		keyChord = default;

		if (string.IsNullOrWhiteSpace(text))
			return false;

		var strokes = new List<KeyStroke>();

		// Leading separators are tolerated, but the text may also start with a key whose label is a separator, such as the comma of a profile.
		if (!MatchChord(text, 0, strokes) && !MatchChord(text, SkipStrokeSeparators(text, 0), strokes))
			return false;

		keyChord = new KeyChord([.. strokes]);
		return true;
	}

	private bool MatchChord(string text, int position, List<KeyStroke> strokes)
	{
		if (strokes.Count == KeyChord.MaxStrokeCount)
			return false;

		foreach ((int end, KeyStroke stroke) in MatchStrokes(text, position, KeyModifiers.None))
		{
			// A gesture is a chord of one stroke, so it neither follows a stroke nor is followed by one.
			if (strokes.Count > 0 && (stroke.IsGesture || strokes[0].IsGesture))
				continue;

			strokes.Add(stroke);

			if (end == text.Length || MatchRest(text, end, strokes))
				return true;

			strokes.RemoveAt(strokes.Count - 1);
		}

		return false;
	}

	// Reads what follows a stroke: a separator and another stroke, or only separators, which end the chord. Each prefix of the run of separators
	// is a candidate separator, so a key whose label is itself a separator, such as the comma of a profile, can start the next stroke.
	private bool MatchRest(string text, int end, List<KeyStroke> strokes)
	{
		int runEnd = SkipStrokeSeparators(text, end);

		// Strokes that need a separator cannot follow each other directly, whereas a profile that joins them with none lets the next one start here.
		if (runEnd == end && _strokeSeparator.Length > 0)
			return false;

		for (int next = runEnd > end ? end + 1 : end; next <= runEnd; next++)
		{
			if (next < text.Length && MatchChord(text, next, strokes))
				return true;
		}

		return runEnd > end && runEnd == text.Length;
	}

	// Yields every reading of the stroke that starts at the position, the most likely first, with the position after it.
	private IEnumerable<(int End, KeyStroke Stroke)> MatchStrokes(string text, int position, KeyModifiers modifiers)
	{
		foreach (LabelEntry<KeyModifiers> label in _modifierLabels)
		{
			if (!StartsWith(text, position, label.Text))
				continue;

			if (TrySkipModifierSeparator(text, position: position + label.Text.Length, label: label.Text, out int next))
			{
				foreach ((int End, KeyStroke Stroke) match in MatchStrokes(text, next, modifiers | label.Value))
					yield return match;
			}
		}

		if (TryMatchPosition(text, position, modifiers, end: out int positionEnd, stroke: out KeyStroke positionStroke))
			yield return (positionEnd, positionStroke);

		foreach (LabelEntry<KeyCode> label in _keyLabels)
		{
			if (StartsWith(text, position, label.Text) && KeyStroke.TryCreate(label.Value, modifiers, out KeyStroke stroke))
				yield return (position + label.Text.Length, stroke);
		}
	}

	// A stroke by position is a bracket, one whole canonical name of a key of the position set, and a bracket. Any other text that starts with a bracket
	// keeps its reading as the label of a key, so a profile that labels the left bracket key "[" still reads "Ctrl+[" and "[,]" as before.
	private static bool TryMatchPosition(string text, int position, KeyModifiers modifiers, out int end, out KeyStroke stroke)
	{
		end = position;
		stroke = default;

		if (position >= text.Length || text[position] != '[')
			return false;

		int close = text.IndexOf(']', position + 1);

		if (close < 0 || !KeyTextNames.TryGetPosition(text.Substring(position + 1, close - position - 1), out KeyCode key))
			return false;

		end = close + 1;

		return KeyStroke.TryCreate(key, modifiers, kind: KeyStrokeKind.Position, keyStroke: out stroke);
	}

	private bool TrySkipModifierSeparator(string text, int position, string label, out int next)
	{
		int cursor = position;

		while (cursor < text.Length && text[cursor] is ' ' or '\t')
			cursor++;

		if (cursor < text.Length && text[cursor] == '+')
		{
			next = cursor + 1;

			while (next < text.Length && text[next] is ' ' or '\t')
				next++;

			return true;
		}

		if (_modifierSeparator.Length > 0 && StartsWith(text, position, _modifierSeparator))
		{
			next = position + _modifierSeparator.Length;
			return true;
		}

		// A glyph such as ⌘ needs no separator, whereas a word such as Ctrl would run into the key.
		next = position;
		return !char.IsLetterOrDigit(label[^1]);
	}

	private int SkipStrokeSeparators(string text, int position)
	{
		int cursor = position;

		while (cursor < text.Length)
		{
			if (_strokeSeparator.Length > 0 && StartsWith(text, cursor, _strokeSeparator))
				cursor += _strokeSeparator.Length;
			else if (text[cursor] is ' ' or '\t' or ',')
				cursor++;
			else
				break;
		}

		return cursor;
	}

	private static bool StartsWith(string text, int position, string value)
	{
		return position + value.Length <= text.Length
			&& string.Compare(
				strA: text,
				indexA: position,
				strB: value,
				indexB: 0,
				length: value.Length,
				comparisonType: StringComparison.OrdinalIgnoreCase
			) == 0;
	}

	private readonly record struct LabelEntry<TValue>(string Text, TValue Value);
}
