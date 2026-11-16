namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Renders key strokes with the text conventions of a platform, such as <c>Ctrl+Shift+S</c>, <c>Win+S</c>, or the macOS
/// glyph text <c>⇧⌘Z</c>.
/// </summary>
/// <remarks>
/// The key labels follow the standard US layout and the modifiers follow
/// the <see cref="Profile"/> value, unless the profile carries a <see cref="KeyDisplayProfile.KeyLabelOverride"/>
/// or a <see cref="KeyDisplayProfile.ModifierLabelOverride"/> that localizes them. A punctuation key of a stroke
/// by character shows the label of its cap when the <see cref="KeyLayout"/> has one, so <c>Alt+Backslash</c> reads
/// <c>Alt+^</c> on a German layout, where the user presses the cap that says <c>^</c>.
/// <see cref="KeyDisplayTextFormatter.Default"/> stays platform-neutral; a host opts in by assigning a formatter
/// over a display profile to <c>KeyBindingServiceOptions.DisplayTextFormatter</c>.
/// </remarks>
public sealed class DesktopKeyDisplayTextFormatter : KeyDisplayTextFormatter
{
	/// <param name="profile">The display profile whose text conventions the formatter renders.</param>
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
	/// A label of <see cref="KeyDisplayProfile.KeyLabelOverride"/> wins over the label of the layout,
	/// which wins over the text of the profile. A letter and a main-row digit show their key name under every layout,
	/// so only a punctuation key shows a label of the layout.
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
		return GetNumPadSymbol(key) is { } symbol ? Profile.NumPadPrefix + symbol : base.GetKeyText(key, layout);
	}

	/// <inheritdoc/>
	protected override string GetModifierText(KeyModifiers modifier) => Profile.GetModifierLabel(modifier);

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
