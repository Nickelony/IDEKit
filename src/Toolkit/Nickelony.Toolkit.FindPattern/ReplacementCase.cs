namespace Nickelony.Toolkit.FindPattern;

/// <summary>Gives a replacement the case shape of the text it replaces, as a find box does for its preserve-case switch.</summary>
/// <remarks>
/// The find bar of an editor and the replacement planning of a folder search both apply this rule,
/// so one replacement produces the same text in an editor and in a file.
/// </remarks>
public static class ReplacementCase
{
	/// <summary>
	/// Returns the replacement in the case shape of the matched text: upper case over an upper-case match, lower case over
	/// a lower-case match, and a capital first letter over a match that starts with a capital and mixes the cases after it.
	/// </summary>
	/// <param name="matchedText">The text the replacement replaces.</param>
	/// <param name="replacement">The replacement text.</param>
	/// <returns>
	/// The replacement unchanged when it is empty, when the matched text holds no letter, or when the matched text
	/// mixes the cases and starts with a lower-case letter; otherwise the replacement in the shape described above.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="matchedText"/> or <paramref name="replacement"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>The conversion uses the invariant culture, so the result does not depend on the current culture.</remarks>
	public static string Apply(string matchedText, string replacement)
	{
		ArgumentNullException.ThrowIfNull(matchedText);
		ArgumentNullException.ThrowIfNull(replacement);

		if (replacement.Length == 0 || !matchedText.Any(char.IsLetter))
			return replacement;

		if (string.Equals(matchedText, matchedText.ToUpperInvariant(), StringComparison.Ordinal))
			return replacement.ToUpperInvariant();

		if (string.Equals(matchedText, matchedText.ToLowerInvariant(), StringComparison.Ordinal))
			return replacement.ToLowerInvariant();

		return char.IsUpper(matchedText[0]) ? char.ToUpperInvariant(replacement[0]) + replacement[1..] : replacement;
	}
}
