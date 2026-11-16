namespace Nickelony.Toolkit.TextFiles;

/// <summary>Describes the encoding, byte-order mark, and line terminator style of a file.</summary>
/// <remarks>
/// A document store detects the style on read, and the caller supplies it on open defaults and replacements;
/// a text view supplies the style of the text it publishes. The default value is UTF-8 without a byte-order mark,
/// because the default <see cref="TextEncoding"/> is UTF-8, and its style is <see cref="LineTerminatorStyle.CrLf"/>,
/// the first member of the enum.
/// </remarks>
public readonly record struct TextFileFormat(TextEncoding Encoding, bool HasBom, LineTerminatorStyle LineTerminatorStyle)
{
	/// <summary>The name of the encoding as a status bar shows it.</summary>
	/// <remarks>
	/// UTF-8 behind a byte-order mark is "UTF-8 with BOM".
	/// Any other encoding is its <see cref="TextEncoding.DisplayName"/>, so a UTF-16 file reads "UTF-16 LE" or "UTF-16
	/// BE" with or without its mark.
	/// </remarks>
	public string EncodingDisplayName => HasBom && Encoding == TextEncoding.Utf8 ? "UTF-8 with BOM" : Encoding.DisplayName;

	/// <summary>Checks that the encoding can write the byte-order mark that the format asks for.</summary>
	/// <param name="paramName">
	/// The name that the exception reports for the argument or property through which the caller received the format.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <see cref="HasBom"/> is <see langword="true"/> for an encoding that has no byte-order mark.
	/// </exception>
	/// <remarks>
	/// A host that accepts a format from a setting or a request calls this where it receives the format, so a bad
	/// format fails there and not at the first write; the rule is that of <see cref="TextFileCodec.ValidateBom"/>.
	/// </remarks>
	public void EnsureEncodable(string paramName) => TextFileCodec.ValidateBom(Encoding, HasBom, paramName);
}
