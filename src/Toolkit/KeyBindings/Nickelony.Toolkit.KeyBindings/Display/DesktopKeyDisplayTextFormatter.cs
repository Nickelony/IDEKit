using System.Globalization;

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
/// A formatter that is given a culture or a <see cref="KeyNameProfile"/> writes the words of that language,
/// where the display profile does not set them itself, as <see cref="GetKeyText"/> and <see cref="GetModifierText"/>
/// say. Without either argument it writes the words of the display profile.
/// </para>
/// </remarks>
public sealed class DesktopKeyDisplayTextFormatter : KeyDisplayTextFormatter
{
	/// <summary>Creates a formatter that writes the words of the display profile.</summary>
	/// <param name="profile">The display profile whose text conventions the formatter renders.</param>
	/// <exception cref="ArgumentNullException"><paramref name="profile"/> is <see langword="null"/>.</exception>
	public DesktopKeyDisplayTextFormatter(KeyDisplayProfile profile)
		: this(profile, KeyNameProfile.Neutral) { }

	/// <summary>Creates a formatter that writes the words of the language of a culture.</summary>
	/// <param name="profile">The display profile whose text conventions the formatter renders.</param>
	/// <param name="culture">
	/// The culture whose language selects the <see cref="KeyNameProfile"/>; a culture the package has no names for
	/// leaves the words of <paramref name="profile"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="profile"/> or <paramref name="culture"/> is <see langword="null"/>.
	/// </exception>
	public DesktopKeyDisplayTextFormatter(KeyDisplayProfile profile, CultureInfo culture)
		: this(profile, KeyNameProfile.ForCulture(culture ?? throw new ArgumentNullException(nameof(culture)))) { }

	/// <summary>Creates a formatter that writes the words of a name profile.</summary>
	/// <param name="profile">The display profile whose text conventions the formatter renders.</param>
	/// <param name="names">
	/// The words to write for the modifiers and the named keys, such as the names that the keyboard layout gives
	/// them.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="profile"/> or <paramref name="names"/> is <see langword="null"/>.
	/// </exception>
	public DesktopKeyDisplayTextFormatter(KeyDisplayProfile profile, KeyNameProfile names)
	{
		ArgumentNullException.ThrowIfNull(profile);
		ArgumentNullException.ThrowIfNull(names);

		Profile = profile;
		Names = names;
	}

	/// <summary>The display profile whose text conventions the formatter renders.</summary>
	public KeyDisplayProfile Profile { get; }

	/// <summary>The words of a language that the formatter writes for the modifiers and the named keys.</summary>
	public KeyNameProfile Names { get; }

	/// <inheritdoc/>
	protected override IReadOnlyList<KeyModifiers> GetModifierOrder() => Profile.ModifierOrder;

	/// <inheritdoc/>
	protected override string GetModifierSeparator() => Profile.ModifierSeparator;

	/// <inheritdoc/>
	protected override string GetStrokeSeparator() => Profile.StrokeSeparator;

	/// <inheritdoc/>
	/// <remarks>
	/// A label of <see cref="KeyDisplayProfile.KeyLabelOverride"/> wins over the label of the layout,
	/// which wins over the text of the profile, which wins over the name of <see cref="Names"/>. A letter and
	/// a main-row digit show their key name under every layout, so only a punctuation key shows a label of the layout.
	/// </remarks>
	protected override string GetKeyText(KeyCode key, KeyLayout? layout)
	{
		if (Profile.KeyLabelOverride?.Invoke(key) is { } localized)
			return localized;

		if (KeyCodeRules.IsPunctuation(key) && layout?.GetLabel(key) is { } label)
			return label;

		if (Profile.KeyTextOverrides.TryGetValue(key, out string? text))
			return text;

		// A numeric keypad key without its own override renders as the convention's NumPadPrefix plus its symbol,
		// so one prefix value relabels them all.
		if (GetNumPadSymbol(key) is { } symbol)
			return Profile.NumPadPrefix + symbol;

		return Names.KeyNames.TryGetValue(key, out string? name) ? name : base.GetKeyText(key, layout);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The <see cref="KeyDisplayProfile.ModifierLabelOverride"/> wins. Otherwise, the name of <see cref="Names"/>
	/// replaces a label that the profile spells as a neutral word (<c>Control</c>, <c>Ctrl</c>, <c>Shift</c>,
	/// <c>Alt</c>, <c>Meta</c>, <c>Win</c> or <c>Super</c>), and any other label stays, so a glyph such as the macOS
	/// <c>⌘</c> and a word that the host chose are kept.
	/// </remarks>
	protected override string GetModifierText(KeyModifiers modifier)
	{
		if (Profile.ModifierLabelOverride?.Invoke(modifier) is { } localized)
			return localized;

		string label = Profile.GetBuiltInModifierLabel(modifier);

		return Names.ModifierNames.TryGetValue(modifier, out string? name) && KeyModifierRules.IsNeutralWord(modifier, label) ? name : label;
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
