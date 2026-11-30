namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Renders key strokes with the text conventions of a platform, such as <c>Ctrl+Shift+S</c>, <c>Win+S</c>, or the macOS
/// glyph text <c>⇧⌘Z</c>.
/// </summary>
/// <remarks>
/// <para>
/// The key labels follow the standard US layout and the modifiers follow
/// the <see cref="Profile"/> value, unless the profile carries a <see cref="KeyDisplayProfile.KeyLabelOverride"/>
/// or a <see cref="KeyDisplayProfile.ModifierLabelOverride"/> that localizes them. A punctuation key of a stroke
/// by character shows the label of its cap when the <see cref="KeyLayout"/> has one, so <c>Alt+Backslash</c> reads
/// <c>Alt+^</c> on a German layout, where the user presses the cap that says <c>^</c>.
/// <see cref="KeyDisplayTextFormatter.Default"/> stays platform-neutral; a host opts in by assigning a formatter
/// over a display profile to <c>KeyBindingServiceOptions.DisplayTextFormatter</c>.
/// </para>
/// <para>
/// The <see cref="KeyDisplayProfile.Names"/> of the profile give the words of a language, in the order that member
/// documents, and a profile with no names writes its own words. The formatter reads no ambient culture.
/// </para>
/// </remarks>
public sealed class DesktopKeyDisplayTextFormatter : KeyDisplayTextFormatter
{
	/// <summary>Creates a formatter that writes the text of a display profile.</summary>
	/// <param name="profile">
	/// The display profile whose text conventions the formatter renders, with the words of its
	/// <see cref="KeyDisplayProfile.Names"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="profile"/> is <see langword="null"/>.</exception>
	public DesktopKeyDisplayTextFormatter(KeyDisplayProfile profile)
	{
		ArgumentNullException.ThrowIfNull(profile);

		Profile = profile;
	}

	/// <summary>The display profile whose text conventions the formatter renders.</summary>
	public KeyDisplayProfile Profile { get; }

	/// <inheritdoc/>
	protected override IReadOnlyList<KeyModifiers> GetModifierOrder() => Profile.ModifierOrder;

	/// <inheritdoc/>
	protected override string GetModifierSeparator() => Profile.ModifierSeparator;

	/// <inheritdoc/>
	protected override string GetStrokeSeparator() => Profile.StrokeSeparator;

	/// <inheritdoc/>
	/// <remarks>
	/// A label of <see cref="KeyDisplayProfile.KeyLabelOverride"/> wins over the label of the layout, which wins over
	/// a text of the profile, which wins over the keypad prefix and the name. A text of the profile that is a neutral
	/// English word gives way to the name, as <see cref="KeyDisplayProfile.Names"/> says. A letter and a main-row digit
	/// show their key name under every layout, so only a punctuation key shows a label of the layout.
	/// </remarks>
	protected override string GetKeyText(KeyCode key, KeyLayout? layout)
	{
		if (Profile.KeyLabelOverride?.Invoke(key) is { } localized)
			return localized;

		if (KeyCodeRules.IsPunctuation(key) && layout?.GetLabel(key) is { } label)
			return label;

		string? name = Profile.Names.KeyNames.GetValueOrDefault(key);

		if (Profile.KeyTextOverrides.TryGetValue(key, out string? text))
			return name is not null && KeyModifierRules.IsNeutralKeyWord(key, text) ? name : text;

		// A numeric keypad key without its own override renders as the convention's NumPadPrefix plus its symbol,
		// so one prefix value relabels them all.
		if (GetNumPadSymbol(key) is { } symbol)
			return Profile.NumPadPrefix + symbol;

		return name ?? base.GetKeyText(key, layout);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The <see cref="KeyDisplayProfile.ModifierLabelOverride"/> wins. Otherwise, the name of
	/// <see cref="KeyDisplayProfile.Names"/> replaces a label that the profile spells as a neutral word (<c>Control</c>, <c>Ctrl</c>, <c>Shift</c>,
	/// <c>Alt</c>, <c>Meta</c>, <c>Win</c> or <c>Super</c>), and any other label stays, so a glyph such as the macOS
	/// <c>⌘</c> and a word that the host chose are kept.
	/// </remarks>
	protected override string GetModifierText(KeyModifiers modifier)
	{
		if (Profile.ModifierLabelOverride?.Invoke(modifier) is { } localized)
			return localized;

		string label = Profile.GetBuiltInModifierLabel(modifier);

		return Profile.Names.ModifierNames.TryGetValue(modifier, out string? name) && KeyModifierRules.IsNeutralWord(modifier, label) ? name : label;
	}

	/// <summary>Returns the text a single modifier renders as, for the parser that reads it back.</summary>
	/// <param name="modifier">The single modifier flag to render.</param>
	/// <returns>The modifier text, or an empty string for a value the formatter does not render.</returns>
	internal string GetModifierDisplayText(KeyModifiers modifier) => GetModifierText(modifier);

	/// <summary>
	/// Returns the symbol a numeric keypad key renders as after the convention's numeric keypad prefix.
	/// </summary>
	/// <param name="key">The key to render.</param>
	/// <returns>
	/// The numeric keypad symbol, or <see langword="null"/> when the key is not a numeric keypad key.
	/// </returns>
	private static string? GetNumPadSymbol(KeyCode key)
	{
		return key switch
		{
			KeyCode.NumPad0 => "0",
			KeyCode.NumPad1 => "1",
			KeyCode.NumPad2 => "2",
			KeyCode.NumPad3 => "3",
			KeyCode.NumPad4 => "4",
			KeyCode.NumPad5 => "5",
			KeyCode.NumPad6 => "6",
			KeyCode.NumPad7 => "7",
			KeyCode.NumPad8 => "8",
			KeyCode.NumPad9 => "9",
			KeyCode.Add => "+",
			KeyCode.Subtract => "-",
			KeyCode.Multiply => "*",
			KeyCode.Divide => "/",
			KeyCode.Decimal => ".",
			_ => null,
		};
	}
}
