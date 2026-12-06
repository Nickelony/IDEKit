namespace Nickelony.Lsp.Provider;

/// <summary>Maps the trigger characters that a server names on the wire onto the single characters that an editor can match.</summary>
/// <remarks>
/// A server names a trigger character as a string, and the editor compares the one character that was typed.
/// Only an entry of length one can match a typed character, so it is the only kind of entry that this conversion keeps.
/// </remarks>
internal static class TriggerCharacterConversion
{
	/// <summary>Reports whether a list of wire entries names the typed character.</summary>
	internal static bool Lists(IReadOnlyList<string> entries, char typed) => entries.Any(entry => entry is { Length: 1 } && entry[0] == typed);

	/// <summary>Keeps the entries of length one as characters, in list order.</summary>
	internal static IReadOnlyList<char> ToCharacters(IReadOnlyList<string> entries)
		=> [.. entries.Where(static entry => entry is { Length: 1 }).Select(static entry => entry[0])];
}
