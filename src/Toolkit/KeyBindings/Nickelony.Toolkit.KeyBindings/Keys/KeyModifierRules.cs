using System.Numerics;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// The rules over <see cref="KeyModifiers"/> that the stroke, the display profiles and the primary-modifier
/// profile share.
/// </summary>
internal static class KeyModifierRules
{
	/// <summary>Every defined modifier flag.</summary>
	internal const KeyModifiers All = KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta;

	/// <summary>
	/// The canonical order in which the text of a stroke lists its modifiers; it names every defined modifier once.
	/// </summary>
	internal static IReadOnlyList<KeyModifiers> CanonicalOrder { get; } =
	[KeyModifiers.Control, KeyModifiers.Shift, KeyModifiers.Alt, KeyModifiers.Meta];

	/// <summary>Determines whether a value is exactly one defined modifier flag.</summary>
	/// <param name="modifier">The value to test.</param>
	/// <returns>
	/// <see langword="true"/> when <paramref name="modifier"/>
	/// is one of the defined flags; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool IsSingleDefinedModifier(KeyModifiers modifier) =>
		modifier != KeyModifiers.None && !modifier.HasUndefinedFlags() && BitOperations.IsPow2((uint)modifier);

	/// <summary>
	/// Determines whether a label is one of the neutral English words that the display presets write for a modifier.
	/// </summary>
	/// <param name="modifier">The modifier the label names; exactly one defined flag.</param>
	/// <param name="label">The label to test.</param>
	/// <returns>
	/// <see langword="true"/> when the label is such a word, whatever its case; otherwise, <see langword="false"/>,
	/// as for a glyph, a word of another language or a word that a host chose.
	/// </returns>
	internal static bool IsNeutralWord(KeyModifiers modifier, string label)
	{
		return modifier switch
		{
			KeyModifiers.Control => IsWord(label, "Control") || IsWord(label, "Ctrl"),
			KeyModifiers.Shift => IsWord(label, "Shift"),
			KeyModifiers.Alt => IsWord(label, "Alt"),
			KeyModifiers.Meta => IsWord(label, "Meta") || IsWord(label, "Win") || IsWord(label, "Super"),
			_ => false,
		};
	}

	private static bool IsWord(string label, string word) => string.Equals(label, word, StringComparison.OrdinalIgnoreCase);
}
