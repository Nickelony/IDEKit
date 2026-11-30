namespace Nickelony.Toolkit.EditorConfig;

/// <summary>
/// Identifies a charset that an <c>.editorconfig</c> file names, with the byte-order mark that the file starts with.
/// </summary>
public enum CharsetKind
{
	/// <summary>Latin-1 (ISO 8859-1), which has no byte-order mark.</summary>
	Latin1 = 0,

	/// <summary>UTF-8 without a byte-order mark.</summary>
	Utf8 = 1,

	/// <summary>UTF-8 with a byte-order mark.</summary>
	Utf8Bom = 2,

	/// <summary>UTF-16 in big-endian byte order.</summary>
	Utf16BigEndian = 3,

	/// <summary>UTF-16 in little-endian byte order.</summary>
	Utf16LittleEndian = 4,
}
