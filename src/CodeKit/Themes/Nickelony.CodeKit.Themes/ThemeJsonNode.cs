namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// One value of a theme file with the offset of its first byte, so a problem in the value reports its place.
/// </summary>
internal sealed class ThemeJsonNode
{
	private ThemeJsonNode(ThemeJsonKind kind, long offset, string? text, List<ThemeJsonEntry>? members, List<ThemeJsonNode>? items)
	{
		Kind = kind;
		Offset = offset;
		Text = text;
		Entries = members;
		Items = items;
	}

	internal ThemeJsonKind Kind { get; }

	/// <summary>The byte offset of the first character of the value in the UTF-8 text of the file.</summary>
	internal long Offset { get; }

	/// <summary>
	/// The text of a string value, or the written form of a number, <see langword="true"/>,
	/// <see langword="false"/> or <c>null</c>.
	/// </summary>
	internal string? Text { get; }

	/// <summary>
	/// The members of an object in file order, including a name that repeats;
	/// <see langword="null"/> for any other kind.
	/// </summary>
	internal List<ThemeJsonEntry>? Entries { get; }

	/// <summary>The items of an array; <see langword="null"/> for any other kind.</summary>
	internal List<ThemeJsonNode>? Items { get; }

	internal static ThemeJsonNode CreateObject(long offset, List<ThemeJsonEntry> members) =>
		new(kind: ThemeJsonKind.Object, offset, text: null, members, items: null);

	internal static ThemeJsonNode CreateArray(long offset, List<ThemeJsonNode> items) =>
		new(kind: ThemeJsonKind.Array, offset, text: null, members: null, items);

	internal static ThemeJsonNode CreateString(long offset, string text) => new(kind: ThemeJsonKind.String, offset, text, members: null, items: null);

	internal static ThemeJsonNode CreateLiteral(long offset, string text) => new(kind: ThemeJsonKind.Other, offset, text, members: null, items: null);

	/// <summary>
	/// Returns the value of the last member with the name, which is the one a JSON reader that keeps duplicates
	/// settles on.
	/// </summary>
	internal ThemeJsonEntry? FindEntry(string name)
	{
		if (Entries is null)
			return null;

		for (int index = Entries.Count - 1; index >= 0; index--)
		{
			if (string.Equals(Entries[index].Name, name, StringComparison.Ordinal))
				return Entries[index];
		}

		return null;
	}
}

/// <summary>
/// The kind of a <see cref="ThemeJsonNode"/>, which tells the reader whether a value has the shape the theme format
/// asks for.
/// </summary>
internal enum ThemeJsonKind
{
	Object,
	Array,
	String,
	Other,
}

/// <summary>One member of an object with the offset of its name.</summary>
internal sealed record ThemeJsonEntry(string Name, long NameOffset, ThemeJsonNode Value);
