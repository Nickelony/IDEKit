using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>
/// Contains the content or the raw bytes captured while reading a path, together with the metadata of that read.
/// </summary>
/// <remarks>
/// <see cref="ResolveContent"/> is the way the store decodes a read, and a decorator that needs the text of a read calls
/// it too: it returns the text and the format to adopt, so a caller does not read <see cref="Content"/> and miss
/// <see cref="RawBytes"/>, and its exceptions mirror <see cref="TextFileCodec.Decode"/>. A missing file has no on-disk
/// format to adopt, so the caller supplies the fallback format for that case.
/// </remarks>
public sealed class FileReadResult
{
	private FileReadResult(string content, TextFileFormat fileFormat, FileStamp onDiskStamp, ReadOnlyMemory<byte>? rawBytes, bool isDirectory)
	{
		Content = content;
		FileFormat = fileFormat;
		OnDiskStamp = onDiskStamp;
		RawBytes = rawBytes;
		IsDirectory = isDirectory;
	}

	/// <summary>
	/// The result of a read of a path that does not exist: empty content, a default format,
	/// and <see cref="FileStamp.Missing"/>.
	/// </summary>
	public static FileReadResult Missing { get; } =
		new(content: string.Empty, fileFormat: default, onDiskStamp: FileStamp.Missing, rawBytes: null, isDirectory: false);

	/// <summary>The result of a read of a path that exists as a folder instead of a file.</summary>
	/// <remarks>
	/// The result carries <see cref="FileStamp.Directory"/> and sets <see cref="IsDirectory"/>, so a caller rejects the
	/// path instead of treating it as a missing file.
	/// </remarks>
	public static FileReadResult Directory { get; } =
		new(content: string.Empty, fileFormat: default, onDiskStamp: FileStamp.Directory, rawBytes: null, isDirectory: true);

	/// <summary>Creates the result of a read that produced raw bytes.</summary>
	/// <param name="rawBytes">The bytes that the read captured.</param>
	/// <param name="onDiskStamp">The stamp captured while reading.</param>
	/// <remarks>
	/// <see cref="LocalDocumentFileSystem"/> uses this state for an existing file so the document store can apply
	/// its selected no-BOM encoding. Callers resolve the text through <see cref="ResolveContent"/>.
	/// </remarks>
	public static FileReadResult FromBytes(ReadOnlyMemory<byte> rawBytes, FileStamp onDiskStamp) =>
		new(content: string.Empty, fileFormat: default, onDiskStamp, rawBytes, isDirectory: false);

	/// <summary>Creates the result of a read that already decoded the file content.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
	public static FileReadResult FromContent(string content, TextFileFormat fileFormat, FileStamp onDiskStamp)
	{
		ArgumentNullException.ThrowIfNull(content);
		return new(content, fileFormat, onDiskStamp, rawBytes: null, isDirectory: false);
	}

	/// <summary>
	/// The decoded content, or an empty string when the content was not decoded (a raw-bytes, missing,
	/// or folder result).
	/// </summary>
	/// <remarks>
	/// A caller obtains the text through <see cref="ResolveContent"/> so it does not miss <see cref="RawBytes"/>.
	/// </remarks>
	public string Content { get; }

	/// <summary>The format captured while reading, or the default format when the read produced raw bytes.</summary>
	public TextFileFormat FileFormat { get; }

	/// <summary>
	/// The stamp captured while reading; <see cref="FileStamp.Missing"/> when the path does not exist.
	/// </summary>
	public FileStamp OnDiskStamp { get; }

	/// <summary>The raw bytes when the implementation provides them; otherwise, <see langword="null"/>.</summary>
	public ReadOnlyMemory<byte>? RawBytes { get; }

	/// <summary>Whether the path is a folder rather than a file.</summary>
	public bool IsDirectory { get; }

	/// <summary>Resolves the text and the format to adopt for this read.</summary>
	/// <param name="fallbackFileFormat">The format to adopt for a decoded read of a missing file.</param>
	/// <param name="noBomEncodings">
	/// The candidate encodings, in order of preference, for raw bytes that carry no byte-order mark.
	/// </param>
	/// <param name="fileFormat">Receives the format to adopt for the document.</param>
	/// <returns>The text to adopt for the document.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="noBomEncodings"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="noBomEncodings"/> is empty or lists an encoding twice, and the read holds raw bytes.
	/// </exception>
	/// <exception cref="System.Text.DecoderFallbackException">
	/// Raw bytes do not decode, as <see cref="TextFileCodec.Decode"/> describes.
	/// </exception>
	/// <exception cref="EncodingUnavailableException">
	/// Raw bytes need an encoding that the process cannot resolve, as <see cref="TextFileCodec.Decode"/> describes.
	/// </exception>
	/// <remarks>
	/// A decoded read returns <see cref="Content"/> and reports <see cref="FileFormat"/>
	/// when the file exists, or <paramref name="fallbackFileFormat"/> when it does not (a missing file has no on-disk
	/// format to adopt), and it ignores <paramref name="noBomEncodings"/>. A raw-bytes read decodes the bytes
	/// with <paramref name="noBomEncodings"/> and reports the encoding and byte-order mark that decoding found,
	/// with the line terminator style of the decoded text.
	/// </remarks>
	public string ResolveContent(TextFileFormat fallbackFileFormat, IReadOnlyList<TextEncoding> noBomEncodings, out TextFileFormat fileFormat)
	{
		ArgumentNullException.ThrowIfNull(noBomEncodings);

		if (RawBytes is not { } rawBytes)
		{
			fileFormat = OnDiskStamp.Exists ? FileFormat : fallbackFileFormat;
			return Content;
		}

		string content = TextFileCodec.Decode(bytes: rawBytes.Span, noBomEncodings, out TextEncoding encoding, out bool hasBom);

		fileFormat = new TextFileFormat(encoding, hasBom, LineTerminatorDetector.Detect(content));
		return content;
	}
}
