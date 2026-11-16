using System.Collections.Frozen;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// The canonical text of a key and of a key by position, which <see cref="KeyStroke.ToString"/> writes
/// and the parser reads.
/// </summary>
internal static class KeyTextNames
{
	private static readonly FrozenDictionary<string, KeyCode> s_positionsByName = CreatePositionNames();

	/// <summary>
	/// Returns the canonical text of the key of a stroke: its member name, a main-row digit as its character,
	/// and a position in brackets.
	/// </summary>
	internal static string GetCanonicalKeyText(KeyStroke stroke)
	{
		string name = GetCanonicalKeyName(stroke.Key);
		return stroke.Kind == KeyStrokeKind.Position ? $"[{name}]" : name;
	}

	/// <summary>Returns the canonical name of a key: its member name, or the character of a main-row digit.</summary>
	internal static string GetCanonicalKeyName(KeyCode key) =>
		key is >= KeyCode.D0 and <= KeyCode.D9 ? ((char)('0' + (key - KeyCode.D0))).ToString() : key.ToString();

	/// <summary>
	/// Reads the name inside the brackets of a stroke by position: a member name of the position set, or the character
	/// of a main-row digit.
	/// </summary>
	/// <param name="name">
	/// The text between the brackets; only a canonical name counts, never a label of a display profile or an alias.
	/// </param>
	/// <param name="position">
	/// The key of the position set when the method returns <see langword="true"/>; otherwise, the first member.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the name is a canonical name of a key
	/// of the position set; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool TryGetPosition(string name, out KeyCode position) => s_positionsByName.TryGetValue(name, out position);

	private static FrozenDictionary<string, KeyCode> CreatePositionNames()
	{
		var names = new Dictionary<string, KeyCode>(StringComparer.OrdinalIgnoreCase);

		foreach (KeyCode key in Enum.GetValues<KeyCode>())
		{
			if (!KeyCodeRules.IsPosition(key))
				continue;

			names[key.ToString()] = key;
			names[GetCanonicalKeyName(key)] = key;
		}

		return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
	}
}
