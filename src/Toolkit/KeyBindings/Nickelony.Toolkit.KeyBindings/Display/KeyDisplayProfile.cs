using System.Collections.Frozen;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Describes what varies by desktop platform in the text of a key stroke: the modifier labels,
/// their order and the key text.
/// </summary>
/// <remarks>
/// <para>
/// A host picks one preset - <see cref="Windows"/>, <see cref="Linux"/> or <see cref="MacOS"/> -
/// and passes it to a desktop display formatter. The presets carry no operating-system check, so the host decides
/// which platform it targets; <see cref="ForCurrentPlatform"/> picks the preset of the running system.
/// </para>
/// <para>
/// A default instance carries the canonical neutral labels (<c>Control</c>, <c>Meta</c>, <c>NumPad </c>),
/// and a preset is adjusted with the <c>with</c>-configuration idiom,
/// for example <c>KeyDisplayProfile.Windows with { MetaLabel = "Cmd" }</c>. Equality compares every member,
/// including the <see cref="ModifierOrder"/> sequence and the <see cref="KeyTextOverrides"/> entries;
/// the label delegates compare by reference.
/// </para>
/// <para>
/// A label, a separator and the numeric keypad prefix are never <see langword="null"/>, and an empty string
/// is accepted for each. A text override is never <see langword="null"/> either.
/// </para>
/// </remarks>
public sealed record KeyDisplayProfile
{
	/// <summary>
	/// The text overrides shared by the Windows and Linux presets: the US-layout punctuation glyphs and <c>Esc</c>.
	/// </summary>
	/// <remarks>
	/// A key that is not listed renders as its canonical <see cref="KeyCode"/> member name; the numeric keypad's digit
	/// and operator keys render with <see cref="NumPadPrefix"/>.
	/// </remarks>
	private static readonly FrozenDictionary<KeyCode, string> s_desktopKeyText = new Dictionary<KeyCode, string>
	{
		[KeyCode.Semicolon] = ";",
		[KeyCode.Equals] = "=",
		[KeyCode.Comma] = ",",
		[KeyCode.Minus] = "-",
		[KeyCode.Period] = ".",
		[KeyCode.Slash] = "/",
		[KeyCode.Grave] = "`",
		[KeyCode.LeftBracket] = "[",
		[KeyCode.RightBracket] = "]",
		[KeyCode.Backslash] = "\\",
		[KeyCode.Apostrophe] = "'",
		[KeyCode.Escape] = "Esc",
		[KeyCode.MouseLeft] = "Click",
		[KeyCode.MouseMiddle] = "Middle Click",
		[KeyCode.MouseRight] = "Right Click",
		[KeyCode.MouseBack] = "Back Button",
		[KeyCode.MouseForward] = "Forward Button",
		[KeyCode.MouseLeftDouble] = "Double Click",
	}.ToFrozenDictionary();

	/// <summary>
	/// The text of the Windows preset: the desktop overrides plus the double taps, which name the modifier
	/// as the preset labels it.
	/// </summary>
	private static readonly FrozenDictionary<KeyCode, string> s_windowsKeyText = new Dictionary<KeyCode, string>(s_desktopKeyText)
	{
		[KeyCode.ShiftDoubleTap] = "Double Shift",
		[KeyCode.ControlDoubleTap] = "Double Ctrl",
		[KeyCode.AltDoubleTap] = "Double Alt",
		[KeyCode.MetaDoubleTap] = "Double Win",
	}.ToFrozenDictionary();

	/// <summary>
	/// The text of the Linux preset: the Windows text with the operating-system key named as the preset labels it.
	/// </summary>
	private static readonly FrozenDictionary<KeyCode, string> s_linuxKeyText = new Dictionary<KeyCode, string>(s_windowsKeyText)
	{
		[KeyCode.MetaDoubleTap] = "Double Super",
	}.ToFrozenDictionary();

	/// <summary>
	/// The text overrides of the macOS preset: the desktop overrides plus the macOS keyboard words
	/// and the arrow glyphs.
	/// </summary>
	private static readonly FrozenDictionary<KeyCode, string> s_macOSKeyText = new Dictionary<KeyCode, string>(s_desktopKeyText)
	{
		[KeyCode.Enter] = "Return",
		[KeyCode.Backspace] = "Delete",
		[KeyCode.Delete] = "Forward Delete",
		[KeyCode.PageUp] = "Page Up",
		[KeyCode.PageDown] = "Page Down",
		[KeyCode.Left] = "←",
		[KeyCode.Up] = "↑",
		[KeyCode.Right] = "→",
		[KeyCode.Down] = "↓",
		[KeyCode.ShiftDoubleTap] = "⇧⇧",
		[KeyCode.ControlDoubleTap] = "⌃⌃",
		[KeyCode.AltDoubleTap] = "⌥⌥",
		[KeyCode.MetaDoubleTap] = "⌘⌘",
	}.ToFrozenDictionary();

	private string _controlLabel = "Control";
	private string _shiftLabel = "Shift";
	private string _altLabel = "Alt";
	private string _metaLabel = "Meta";

	private IReadOnlyList<KeyModifiers> _modifierOrder = KeyModifierRules.CanonicalOrder;

	private string _modifierSeparator = "+";
	private string _strokeSeparator = ", ";
	private string _numPadPrefix = "NumPad ";

	private KeyNameProfile _names = KeyNameProfile.Neutral;

	private IReadOnlyDictionary<KeyCode, string> _keyTextOverrides = FrozenDictionary<KeyCode, string>.Empty;

	/// <summary>The neutral profile: every label is the canonical name.</summary>
	public static KeyDisplayProfile Default { get; } = new();

	/// <summary>
	/// The preset of the operating system the process runs on: <see cref="MacOS"/>, <see cref="Windows"/>,
	/// or <see cref="Linux"/> for any other.
	/// </summary>
	public static KeyDisplayProfile ForCurrentPlatform =>
		OperatingSystem.IsMacOS() ? MacOS
		: OperatingSystem.IsWindows() ? Windows
		: Linux;

	/// <summary>The Windows preset: the labels are <c>Ctrl</c>, <c>Shift</c>, <c>Alt</c>, <c>Win</c>.</summary>
	public static KeyDisplayProfile Windows { get; } =
		new()
		{
			ControlLabel = "Ctrl",
			MetaLabel = "Win",
			NumPadPrefix = "Num ",
			KeyTextOverrides = s_windowsKeyText,
		};

	/// <summary>The Linux preset: the labels are <c>Ctrl</c>, <c>Shift</c>, <c>Alt</c>, <c>Super</c>.</summary>
	public static KeyDisplayProfile Linux { get; } =
		new()
		{
			ControlLabel = "Ctrl",
			MetaLabel = "Super",
			NumPadPrefix = "Num ",
			KeyTextOverrides = s_linuxKeyText,
		};

	/// <summary>
	/// The macOS preset, which renders Control <c>⌃</c>, Option <c>⌥</c> (the Alt key), Shift <c>⇧</c> and Command
	/// <c>⌘</c> (the Meta key) as glyphs in that order, with no separator between them.
	/// </summary>
	/// <remarks>
	/// The macOS keyboard labels its Backspace key <c>Delete</c>, so <see cref="KeyCode.Backspace"/> renders
	/// as <c>Delete</c> and <see cref="KeyCode.Delete"/> as <c>Forward Delete</c>.
	/// </remarks>
	public static KeyDisplayProfile MacOS { get; } =
		new()
		{
			ControlLabel = "⌃",
			ShiftLabel = "⇧",
			AltLabel = "⌥",
			MetaLabel = "⌘",
			NumPadPrefix = "Num ",
			ModifierOrder = [KeyModifiers.Control, KeyModifiers.Alt, KeyModifiers.Shift, KeyModifiers.Meta],
			ModifierSeparator = string.Empty,
			StrokeSeparator = " ",
			KeyTextOverrides = s_macOSKeyText,
		};

	/// <summary>The label the Control modifier renders as.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ControlLabel
	{
		get => _controlLabel;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_controlLabel = value;
		}
	}

	/// <summary>The label the Shift modifier renders as.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ShiftLabel
	{
		get => _shiftLabel;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_shiftLabel = value;
		}
	}

	/// <summary>The label the Alt modifier renders as.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string AltLabel
	{
		get => _altLabel;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_altLabel = value;
		}
	}

	/// <summary>The label the Meta modifier renders as.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MetaLabel
	{
		get => _metaLabel;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_metaLabel = value;
		}
	}

	/// <summary>The order the modifiers render in.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value holds an entry that is not exactly one defined modifier, repeats a modifier,
	/// or leaves a defined modifier out.
	/// </exception>
	/// <remarks>
	/// The sequence is copied on assignment, and it names every modifier once, so the formatter renders each pressed
	/// modifier once.
	/// </remarks>
	public IReadOnlyList<KeyModifiers> ModifierOrder
	{
		get => _modifierOrder;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_modifierOrder = ValidateModifierOrder(value);
		}
	}

	/// <summary>The text appended after each rendered modifier label.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ModifierSeparator
	{
		get => _modifierSeparator;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_modifierSeparator = value;
		}
	}

	/// <summary>The text placed between the strokes of a chord.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string StrokeSeparator
	{
		get => _strokeSeparator;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_strokeSeparator = value;
		}
	}

	/// <summary>The prefix the numeric keypad's digit and operator keys render with.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NumPadPrefix
	{
		get => _numPadPrefix;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_numPadPrefix = value;
		}
	}

	/// <summary>
	/// The words of a language that the profile writes for the modifiers and the named keys; defaults to
	/// <see cref="KeyNameProfile.Neutral"/>, which names nothing.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The formatter and <see cref="CreateParser"/> read this member, so the text a formatter writes is the text its
	/// parser reads back. A host sets it with the <c>with</c> idiom, for example
	/// <c>KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(culture) }</c>, and no ambient culture
	/// selects a language.
	/// </para>
	/// <para>
	/// The order that settles the text of a key is <see cref="GetKeyLabelOverride"/>, then the label of the
	/// <see cref="KeyLayout"/> cap of a punctuation key, then a <see cref="KeyTextOverrides"/> entry, then the
	/// <see cref="NumPadPrefix"/> of a keypad key, then the name, then the member name. The text of an entry gives way
	/// to the name when it is a neutral English word: the member name of the key (ignoring spaces and case),
	/// <c>Esc</c>, <c>Return</c>, <c>Del</c> or <c>Forward Delete</c>. A glyph, a punctuation character and a word
	/// that a host chose stay.
	/// </para>
	/// <para>
	/// The order for a modifier is <see cref="GetModifierLabelOverride"/>, then the label, which gives way to the name
	/// when it is <c>Control</c>, <c>Ctrl</c>, <c>Shift</c>, <c>Alt</c>, <c>Meta</c>, <c>Win</c> or <c>Super</c>.
	/// That word list is part of the contract, so adding a word changes the text of a host. A host that must keep a
	/// neutral word sets <see cref="GetModifierLabelOverride"/> or <see cref="GetKeyLabelOverride"/>, which always win.
	/// </para>
	/// <para>
	/// The built-in names are Windows words, so the Windows and Linux presets suit them, and the macOS preset keeps
	/// its glyphs. A minor release may add a language to <see cref="KeyNameProfile.ForCulture"/>.
	/// </para>
	/// </remarks>
	public KeyNameProfile Names
	{
		get => _names;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_names = value;
		}
	}

	/// <summary>The per-key text overrides.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value holds a <see langword="null"/> text.</exception>
	/// <remarks>
	/// <para>
	/// A key that is not listed renders as its canonical <see cref="KeyCode"/> member name, except for the numeric
	/// keypad's digit and operator keys, which a desktop display formatter renders with <see cref="NumPadPrefix"/>.
	/// </para>
	/// <para>
	/// The entries are copied on assignment, so a later change of the assigned dictionary does not change the profile.
	/// </para>
	/// </remarks>
	public IReadOnlyDictionary<KeyCode, string> KeyTextOverrides
	{
		get => _keyTextOverrides;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			foreach (KeyValuePair<KeyCode, string> pair in value)
			{
				if (pair.Value is null)
					throw new ArgumentException($"The text override of {pair.Key} must not be null.", nameof(value));
			}

			_keyTextOverrides = value.ToFrozenDictionary();
		}
	}

	/// <summary>
	/// Returns the text of a key, for a host that localizes the key names, or <see langword="null"/> to keep
	/// the built-in text.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The formatter asks the delegate each time it renders a key, before <see cref="KeyTextOverrides"/>, so a delegate
	/// that reads the current language follows a language switch without a new profile. A <see langword="null"/> answer
	/// leaves the key to the override map and then to its built-in text, and an empty string renders as an empty label.
	/// The default is <see langword="null"/>, which keeps the US-layout text.
	/// </para>
	/// <para>
	/// The binding service formats its display text when it publishes the bindings, so a language switch
	/// shows after the next publish, such as <c>IKeyBindingService.ReloadAsync</c>. A <see cref="KeyTextParser"/> reads
	/// the labels when it is created.
	/// </para>
	/// </remarks>
	public Func<KeyCode, string?>? GetKeyLabelOverride { get; init; }

	/// <summary>
	/// Returns the text of a modifier, for a host that localizes the modifier names, or <see langword="null"/> to keep
	/// the label.
	/// </summary>
	/// <remarks>
	/// The formatter
	/// asks the delegate each time it renders a modifier, before <see cref="ControlLabel"/>, <see cref="ShiftLabel"/>,
	/// <see cref="AltLabel"/> and <see cref="MetaLabel"/>, so it follows a language switch
	/// like <see cref="GetKeyLabelOverride"/> does. The default is <see langword="null"/>.
	/// </remarks>
	public Func<KeyModifiers, string?>? GetModifierLabelOverride { get; init; }

	/// <summary>Returns the text a single modifier renders as in this profile.</summary>
	/// <param name="modifier">The modifier to render; exactly one defined flag.</param>
	/// <returns>
	/// The answer of <see cref="GetModifierLabelOverride"/> when it has one, otherwise the name of <see cref="Names"/>
	/// when the label of the modifier is a neutral word (<c>Control</c>, <c>Ctrl</c>, <c>Shift</c>, <c>Alt</c>,
	/// <c>Meta</c>, <c>Win</c> or <c>Super</c>), otherwise the label of the modifier, or an empty string for a value
	/// that is no single defined modifier.
	/// </returns>
	/// <remarks>
	/// The formatter and the parser write and read this text, so the answer is the text of the modifier in a stroke.
	/// </remarks>
	public string GetModifierLabel(KeyModifiers modifier)
	{
		if (GetModifierLabelOverride?.Invoke(modifier) is { } localized)
			return localized;

		string label = GetBuiltInModifierLabel(modifier);

		return Names.ModifierNames.TryGetValue(modifier, out string? name) && KeyModifierRules.IsNeutralWord(modifier, label) ? name : label;
	}

	/// <summary>Returns the label of a modifier that the profile spells itself, whatever its override answers.</summary>
	/// <param name="modifier">The modifier to render; exactly one defined flag.</param>
	/// <returns>The label of the modifier, or an empty string for a value that is no single defined modifier.</returns>
	internal string GetBuiltInModifierLabel(KeyModifiers modifier)
	{
		return modifier switch
		{
			KeyModifiers.Control => ControlLabel,
			KeyModifiers.Shift => ShiftLabel,
			KeyModifiers.Alt => AltLabel,
			KeyModifiers.Meta => MetaLabel,
			_ => string.Empty,
		};
	}

	/// <summary>Creates the parser of the text this profile renders, together with the canonical names.</summary>
	/// <returns>The parser; every stroke the profile renders reads back as the same stroke.</returns>
	/// <exception cref="InvalidOperationException">
	/// Two keys, or two modifiers, render the same text without regard to case, so the text could not read
	/// back as both.
	/// </exception>
	/// <remarks>
	/// The parser reads the labels when it is created, so a profile whose labels follow a language needs a new parser
	/// after the language changes. A label of the profile wins over a canonical name of another key, such as the macOS
	/// <c>Delete</c> for the Backspace key. When <see cref="Names"/> names words, the parser reads them, the text the
	/// profile writes without them, and the canonical names.
	/// </remarks>
	public KeyTextParser CreateParser()
	{
		// A profile with names also reads the text it writes without them, so the English words keep reading.
		KeyTextParser neutral = BuildParser(new DesktopKeyDisplayTextFormatter(this with { Names = KeyNameProfile.Neutral }), KeyTextParser.Canonical);

		return Names.Equals(KeyNameProfile.Neutral) ? neutral : BuildParser(new DesktopKeyDisplayTextFormatter(this), neutral);
	}

	private KeyTextParser BuildParser(DesktopKeyDisplayTextFormatter formatter, KeyTextParser baseParser)
	{
		var modifierLabels = new Dictionary<string, KeyModifiers>(StringComparer.OrdinalIgnoreCase);

		foreach (KeyModifiers modifier in KeyModifierRules.CanonicalOrder)
		{
			if (formatter.GetModifierDisplayText(modifier) is { Length: > 0 } label && !modifierLabels.TryAdd(label, modifier))
				throw CreateRepeatedLabelException(label, modifierLabels[label], modifier);
		}

		var keyLabels = new Dictionary<string, KeyCode>(StringComparer.OrdinalIgnoreCase);

		foreach (KeyCode key in Enum.GetValues<KeyCode>())
		{
			if (
				formatter.GetDisplayText(new KeyStroke(key, KeyModifiers.None)) is { Length: > 0 } label
				&& !keyLabels.TryAdd(label, key)
				&& keyLabels[label] != key
			)
			{
				throw CreateRepeatedLabelException(label, keyLabels[label], key);
			}
		}

		return baseParser.WithLabels(modifierLabels, keyLabels, ModifierSeparator, StrokeSeparator);
	}

	private static InvalidOperationException CreateRepeatedLabelException<T>(string label, T first, T second)
		where T : struct, Enum
	{
		return new($"The profile renders the text '{label}' for both {first} and {second}, so a parser could not read it back as either.");
	}

	/// <summary>Determines whether two profiles describe the same platform.</summary>
	/// <param name="other">The profile to compare with.</param>
	/// <returns>
	/// <see langword="true"/> when every member is equal, including the <see cref="ModifierOrder"/> sequence
	/// and the <see cref="KeyTextOverrides"/> entries; otherwise, <see langword="false"/>.
	/// </returns>
	public bool Equals(KeyDisplayProfile? other)
	{
		if (other is null)
			return false;

		if (ReferenceEquals(this, other))
			return true;

		return ControlLabel == other.ControlLabel
			&& ShiftLabel == other.ShiftLabel
			&& AltLabel == other.AltLabel
			&& MetaLabel == other.MetaLabel
			&& ModifierSeparator == other.ModifierSeparator
			&& StrokeSeparator == other.StrokeSeparator
			&& NumPadPrefix == other.NumPadPrefix
			&& Names.Equals(other.Names)
			&& Equals(GetKeyLabelOverride, other.GetKeyLabelOverride)
			&& Equals(GetModifierLabelOverride, other.GetModifierLabelOverride)
			&& ValueSequencesEqual(ModifierOrder, other.ModifierOrder)
			&& ValueDictionariesEqual(KeyTextOverrides, other.KeyTextOverrides);
	}

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		var hash = new HashCode();

		hash.Add(ControlLabel);
		hash.Add(ShiftLabel);
		hash.Add(AltLabel);
		hash.Add(MetaLabel);
		hash.Add(ModifierSeparator);
		hash.Add(StrokeSeparator);
		hash.Add(NumPadPrefix);
		hash.Add(Names);
		hash.Add(GetKeyLabelOverride);
		hash.Add(GetModifierLabelOverride);

		foreach (KeyModifiers modifier in ModifierOrder)
			hash.Add(modifier);

		// The entries compare without regard to order, so their hash contribution must be order-independent
		// as well: two equal profiles must always produce the same code.
		int overridesHash = 0;

		foreach (KeyValuePair<KeyCode, string> pair in KeyTextOverrides)
			overridesHash ^= HashCode.Combine(pair.Key, pair.Value);

		hash.Add(overridesHash);

		return hash.ToHashCode();
	}

	/// <summary>Renders a one-line summary of this profile for logs.</summary>
	/// <returns>The summary of this profile.</returns>
	public override string ToString()
	{
		return $"KeyDisplayProfile {{ ControlLabel = {ControlLabel}, ShiftLabel = {ShiftLabel}, "
			+ $"AltLabel = {AltLabel}, MetaLabel = {MetaLabel}, ModifierOrder = [{string.Join(", ", ModifierOrder)}], "
			+ $"ModifierSeparator = {ModifierSeparator}, StrokeSeparator = {StrokeSeparator}, "
			+ $"NumPadPrefix = {NumPadPrefix}, KeyTextOverrides = {KeyTextOverrides.Count}, "
			+ $"Names = {Names.ModifierNames.Count} modifiers and {Names.KeyNames.Count} keys }}";
	}

	private static KeyModifiers[] ValidateModifierOrder(IReadOnlyList<KeyModifiers> value)
	{
		KeyModifiers[] order = [.. value];
		KeyModifiers seen = KeyModifiers.None;

		foreach (KeyModifiers modifier in order)
		{
			if (!KeyModifierRules.IsSingleDefinedModifier(modifier))
				throw new ArgumentException("Each entry of the modifier order must be exactly one defined modifier.", nameof(value));

			if ((seen & modifier) != 0)
				throw new ArgumentException($"The modifier order names {modifier} more than once.", nameof(value));

			seen |= modifier;
		}

		if (seen != KeyModifierRules.All)
			throw new ArgumentException("The modifier order must name every modifier.", nameof(value));

		return order;
	}

	private static bool ValueSequencesEqual(IReadOnlyList<KeyModifiers> left, IReadOnlyList<KeyModifiers> right)
	{
		if (ReferenceEquals(left, right))
			return true;

		if (left.Count != right.Count)
			return false;

		for (int i = 0; i < left.Count; i++)
		{
			if (left[i] != right[i])
				return false;
		}

		return true;
	}

	private static bool ValueDictionariesEqual(IReadOnlyDictionary<KeyCode, string> left, IReadOnlyDictionary<KeyCode, string> right)
	{
		if (ReferenceEquals(left, right))
			return true;

		if (left.Count != right.Count)
			return false;

		foreach (KeyValuePair<KeyCode, string> pair in left)
		{
			if (!right.TryGetValue(pair.Key, out string? value) || value != pair.Value)
				return false;
		}

		return true;
	}
}
