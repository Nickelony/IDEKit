using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Describes the encoding, byte-order mark, and line terminator style of a file.</summary>
/// <remarks>
/// The store detects the style on read, and the caller supplies it on open defaults and replacements; a text view supplies the style of the text
/// it publishes. The default value is UTF-8 without a byte-order mark, because the default <see cref="TextEncoding"/> is UTF-8.
/// </remarks>
public readonly record struct TextFileFormat(TextEncoding Encoding, bool HasBom, LineTerminatorStyle LineTerminatorStyle)
{
	/// <summary>The name of the encoding as a status bar shows it.</summary>
	/// <remarks>
	/// UTF-8 behind a byte-order mark is "UTF-8 with BOM". Any other encoding is its <see cref="TextEncoding.DisplayName"/>, so a UTF-16 file reads
	/// "UTF-16 LE" or "UTF-16 BE" with or without its mark.
	/// </remarks>
	public string EncodingDisplayName => HasBom && Encoding == TextEncoding.Utf8 ? "UTF-8 with BOM" : Encoding.DisplayName;

	// A byte-order mark can be written only for an encoding that has one. Every boundary that accepts a format calls this with the name of the
	// argument it accepted the format through, so the rule has one home and one message.
	internal void EnsureEncodable(string paramName)
	{
		if (HasBom && !Encoding.SupportsByteOrderMark)
			throw new ArgumentException($"{Encoding.DisplayName} does not support a BOM.", paramName);
	}
}
