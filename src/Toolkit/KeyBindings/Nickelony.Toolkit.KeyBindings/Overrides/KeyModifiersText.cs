using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Writes the modifiers of a persisted stroke as the names of their flags and reads them back, strictly.
/// </summary>
/// <remarks>
/// The text is the names of the <see cref="KeyModifiers"/> flags in the canonical order, joined by <c>, </c>, such as
/// <c>Control, Shift</c>, and empty for none. Reading accepts those names in any order, ignoring the spaces around a
/// name, and no other word. A text of decimal digits is the flag number that a document of the version before the
/// names stores, and it reads as that flag combination.
/// </remarks>
internal static class KeyModifiersText
{
	private const string Separator = ", ";

	/// <summary>Writes the defined flags of a modifier combination as their names.</summary>
	/// <param name="modifiers">The combination to write; a bit that is not a defined flag is not written.</param>
	/// <returns>The names in the canonical order, or an empty string for none.</returns>
	internal static string Format(KeyModifiers modifiers)
	{
		var names = new List<string>(KeyModifierRules.CanonicalOrder.Count);

		foreach (KeyModifiers modifier in KeyModifierRules.CanonicalOrder)
		{
			if ((modifiers & modifier) != KeyModifiers.None)
				names.Add(modifier.ToString());
		}

		return string.Join(Separator, names);
	}

	/// <summary>Reads the text of a persisted stroke as a modifier combination.</summary>
	/// <param name="text">The persisted text; <see langword="null"/>, empty or blank is no modifier.</param>
	/// <param name="modifiers">The combination, when the text is valid; otherwise, <see cref="KeyModifiers.None"/>.</param>
	/// <returns>
	/// <see langword="true"/> when every part of the text is the name of a flag or the text is a valid flag number;
	/// otherwise, <see langword="false"/>, as for an unknown word, an empty part or a number with a bit that is no
	/// flag.
	/// </returns>
	internal static bool TryParse(string? text, out KeyModifiers modifiers)
	{
		modifiers = KeyModifiers.None;

		if (string.IsNullOrWhiteSpace(text))
			return true;

		string trimmed = text.Trim();

		if (IsDecimalNumber(trimmed))
			return TryParseNumber(trimmed, out modifiers);

		KeyModifiers parsed = KeyModifiers.None;

		foreach (string part in trimmed.Split(','))
		{
			if (!TryParseName(part.Trim(), out KeyModifiers flag))
				return false;

			parsed |= flag;
		}

		modifiers = parsed;

		return true;
	}

	/// <summary>Rewrites the flag number of a document of the version before the names as the names.</summary>
	/// <param name="text">The persisted text.</param>
	/// <returns>
	/// The names of the flag number, or <paramref name="text"/> unchanged when it is no valid flag number, so a stroke
	/// that did not read stays as stored.
	/// </returns>
	[return: NotNullIfNotNull(nameof(text))]
	internal static string? Normalize(string? text)
	{
		if (text is null)
			return null;

		string trimmed = text.Trim();

		return IsDecimalNumber(trimmed) && TryParseNumber(trimmed, out KeyModifiers modifiers) ? Format(modifiers) : text;
	}

	private static bool IsDecimalNumber(string text) => text.Length > 0 && text.All(char.IsAsciiDigit);

	private static bool TryParseNumber(string text, out KeyModifiers modifiers)
	{
		modifiers = KeyModifiers.None;

		if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
			return false;

		if (((KeyModifiers)number).HasUndefinedFlags())
			return false;

		modifiers = (KeyModifiers)number;

		return true;
	}

	private static bool TryParseName(string name, out KeyModifiers modifier)
	{
		foreach (KeyModifiers candidate in KeyModifierRules.CanonicalOrder)
		{
			if (string.Equals(candidate.ToString(), name, StringComparison.Ordinal))
			{
				modifier = candidate;
				return true;
			}
		}

		modifier = KeyModifiers.None;

		return false;
	}
}
