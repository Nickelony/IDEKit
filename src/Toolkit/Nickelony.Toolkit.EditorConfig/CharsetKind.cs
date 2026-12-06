namespace Nickelony.Toolkit.EditorConfig;

/// <summary>
/// Identifies a charset that an <c>.editorconfig</c> file names, with the byte-order mark where the name states it.
/// </summary>
/// <remarks>
/// The members keep the names of the <c>charset</c> values of the EditorConfig specification. Only <see cref="Utf8"/>
/// and <see cref="Utf8Bom"/> state whether the file starts with a byte-order mark; the specification names only the
/// byte order of UTF-16, so see <see cref="Utf16BigEndian"/> and <see cref="Utf16LittleEndian"/> for what a writer
/// does.
/// The enum can grow as a later EditorConfig specification names another charset, which this version reads as no
/// charset, so a host that switches over it keeps a default branch.
/// </remarks>
public enum CharsetKind
{
	/// <summary>
	/// Latin-1, which is ISO 8859-1 (code page 28591) and not Windows-1252, and which has no byte-order mark.
	/// </summary>
	Latin1 = 0,

	/// <summary>UTF-8 without a byte-order mark.</summary>
	Utf8 = 1,

	/// <summary>UTF-8 with a byte-order mark.</summary>
	Utf8Bom = 2,

	/// <summary>UTF-16 in big-endian byte order.</summary>
	/// <remarks>
	/// The setting names the byte order and says nothing about a byte-order mark. A writer keeps the mark that the file
	/// already has, and writes the mark for a file it creates, because a UTF-16 file without one is hard for tools to
	/// recognize. A reader that honors the setting also lists the encoding as a no-BOM candidate of
	/// <c>TextFileCodec.Decode</c>, so that a file without the mark decodes.
	/// </remarks>
	Utf16BigEndian = 3,

	/// <summary>UTF-16 in little-endian byte order.</summary>
	/// <remarks>
	/// The setting names the byte order and says nothing about a byte-order mark. A writer keeps the mark that the file
	/// already has, and writes the mark for a file it creates, because a UTF-16 file without one is hard for tools to
	/// recognize. A reader that honors the setting also lists the encoding as a no-BOM candidate of
	/// <c>TextFileCodec.Decode</c>, so that a file without the mark decodes.
	/// </remarks>
	Utf16LittleEndian = 4,
}
