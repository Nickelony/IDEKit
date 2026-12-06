using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

namespace Nickelony.Toolkit.TextFiles;

/// <summary>
/// Decodes and encodes the bytes of a text file strictly, and reports the byte-order mark that the file had.
/// </summary>
/// <remarks>
/// <para>
/// Both directions are strict: an invalid sequence fails the decode, and a character the encoding cannot represent
/// fails the encode, so for UTF-8, UTF-16 and the Windows code pages a file that was read writes back byte for byte.
/// A UTF-32 byte-order mark is rejected, so a UTF-32 file is a decode failure. A stateful encoding such as ISO-2022-JP
/// has several byte sequences for one text, so it writes back the shortest form of the text that was read,
/// which can differ from the bytes that were read.
/// </para>
/// <para>
/// The three expected failures are a <see cref="DecoderFallbackException"/>, an <see cref="EncoderFallbackException"/>
/// and an <see cref="EncodingUnavailableException"/>, which these members throw as <see cref="Encoding"/> does with an
/// exception fallback, so a caller that reads or writes user files catches all three, or takes the result-returning
/// path of <c>Nickelony.CodeKit.Documents</c>, where <c>FileReadResult</c> and <c>DocumentOperationFailure</c> report
/// them.
/// </para>
/// </remarks>
public static class TextFileCodec
{
	private const int MaxBinaryProbeBytes = 8000;

	private static readonly byte[] s_utf16LittleEndianBom = [0xFF, 0xFE];
	private static readonly byte[] s_utf16BigEndianBom = [0xFE, 0xFF];
	private static readonly byte[] s_utf32LittleEndianBom = [0xFF, 0xFE, 0x00, 0x00];
	private static readonly byte[] s_utf32BigEndianBom = [0x00, 0x00, 0xFE, 0xFF];

	// The encodings whose byte-order mark decides the decode.
	private static readonly TextEncoding[] s_markedEncodings = [TextEncoding.Utf8, TextEncoding.Utf16LittleEndian, TextEncoding.Utf16BigEndian];

	/// <summary>
	/// Decodes bytes and reports the encoding that decoded them and whether they started with a byte-order mark.
	/// </summary>
	/// <param name="bytes">The encoded bytes to decode.</param>
	/// <param name="noBomEncodings">
	/// The candidate encodings, in order of preference, for bytes that carry no recognized byte-order mark.
	/// </param>
	/// <param name="encoding">Receives the encoding that decoded the bytes.</param>
	/// <param name="hasBom">Receives <see langword="true"/> when the bytes started with a byte-order mark.</param>
	/// <returns>The decoded text, without the byte-order mark.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="noBomEncodings"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="noBomEncodings"/> is empty or lists an encoding twice.
	/// </exception>
	/// <exception cref="DecoderFallbackException">
	/// The bytes contain a UTF-32 mark, a sequence that is invalid for the encoding that the mark names, or a sequence
	/// that is invalid for every candidate.
	/// </exception>
	/// <exception cref="EncodingUnavailableException">
	/// A candidate, or the encoding that a mark names, cannot be resolved
	/// by the process, typically because no code-page provider is registered; the message names the provider.
	/// Registering the provider recovers, because nothing is cached for the failure.
	/// </exception>
	/// <remarks>
	/// A recognized UTF-8 or UTF-16 byte-order mark decides the encoding, whatever the no-BOM encodings are, and an
	/// invalid sequence after the mark fails the decode instead of trying a candidate.
	/// The UTF-32 check runs first, so a UTF-16 little-endian mark followed by a NUL character is rejected
	/// as UTF-32 instead of decoding that character. Bytes without a mark decode with the first candidate whose strict
	/// decoder accepts them, and <paramref name="encoding"/> is that candidate. A UTF-8 candidate before a code
	/// page falls through for a file that is not valid UTF-8, whereas a single-byte code page ends the search
	/// unless the bytes hold a byte it leaves undefined (see <see cref="TextEncoding"/>).
	/// </remarks>
	public static string Decode(ReadOnlySpan<byte> bytes, IReadOnlyList<TextEncoding> noBomEncodings, out TextEncoding encoding, out bool hasBom)
	{
		ArgumentNullException.ThrowIfNull(noBomEncodings);

		ValidateNoBomEncodings(noBomEncodings);

		if (bytes.StartsWith(s_utf32LittleEndianBom) || bytes.StartsWith(s_utf32BigEndianBom))
			throw new DecoderFallbackException("UTF-32 input is not supported.");

		foreach (TextEncoding marked in s_markedEncodings)
		{
			if (marked.Bom is not { } mark || !bytes.StartsWith(mark))
				continue;

			string markedText = DecodeStrict(marked, bytes[mark.Length..]);

			encoding = marked;
			hasBom = true;

			return markedText;
		}

		DecoderFallbackException? lastFailure = null;

		for (int index = 0; index < noBomEncodings.Count; index++)
		{
			TextEncoding candidate = noBomEncodings[index];

			try
			{
				string text = DecodeStrict(candidate, bytes);

				encoding = candidate;
				hasBom = false;

				return text;
			}
			catch (DecoderFallbackException exception)
			{
				lastFailure = exception;
			}
		}

		string names = string.Join(", ", noBomEncodings.Select(candidate => candidate.DisplayName));
		throw new DecoderFallbackException($"The bytes are not valid in any candidate encoding ({names}).", lastFailure);
	}

	/// <summary>
	/// Reports whether bytes belong to a binary file, which no text encoding decodes, instead of a text file.
	/// </summary>
	/// <param name="bytes">The bytes of the file.</param>
	/// <param name="noBomEncodings">
	/// The candidate encodings that the host decodes a file without a byte-order mark with.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when one of the first 8,000 bytes is zero and nothing marks the file as UTF-16 or UTF-32.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="noBomEncodings"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// UTF-16 text holds zero bytes by design, so a file that starts with a UTF-16 mark, or with the mark of a UTF-32
	/// file that <see cref="Decode"/> rejects with a message of its own, is never binary, and neither is any file
	/// when a candidate is UTF-16. A file whose first 8,000 bytes hold no zero byte can still be binary,
	/// because the probe reads no further.
	/// </remarks>
	public static bool LooksBinary(ReadOnlySpan<byte> bytes, IReadOnlyList<TextEncoding> noBomEncodings)
	{
		ArgumentNullException.ThrowIfNull(noBomEncodings);

		ReadOnlySpan<byte> probe = bytes[..Math.Min(bytes.Length, MaxBinaryProbeBytes)];

		if (!probe.Contains((byte)0))
			return false;

		// The UTF-32 little-endian mark starts with the UTF-16 little-endian one.
		if (bytes.StartsWith(s_utf16LittleEndianBom) || bytes.StartsWith(s_utf16BigEndianBom) || bytes.StartsWith(s_utf32BigEndianBom))
			return false;

		foreach (TextEncoding candidate in noBomEncodings)
		{
			if (candidate == TextEncoding.Utf16LittleEndian || candidate == TextEncoding.Utf16BigEndian)
				return false;
		}

		return true;
	}

	/// <summary>Encodes text using the specified encoding and byte-order-mark setting.</summary>
	/// <param name="content">The text to encode.</param>
	/// <param name="encoding">The encoding of the output.</param>
	/// <param name="hasBom">
	/// <see langword="true"/> to start the output with the byte-order mark of <paramref name="encoding"/>.
	/// </param>
	/// <returns>The encoded bytes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="hasBom"/> is <see langword="true"/> for an encoding that has no byte-order mark.
	/// </exception>
	/// <exception cref="EncoderFallbackException">
	/// The content contains a character that the encoding cannot represent, such as an unpaired surrogate,
	/// a character outside a code page, or a character that a Windows single-byte code page leaves undefined
	/// (see <see cref="TextEncoding"/>). <see cref="EncoderFallbackException.Index"/> is set only for the refusals
	/// of the runtime; the refusal for an undefined character names its index in the message and leaves the property
	/// at zero. <see cref="IndexOfUnencodable"/> finds the first refused character, which can precede the one that
	/// the message names.
	/// </exception>
	/// <exception cref="EncodingUnavailableException">
	/// The encoding cannot be resolved by the process, typically because no code-page provider is registered;
	/// the message names the provider.
	/// </exception>
	/// <remarks>
	/// The content is encoded as supplied, and line terminators are not normalized. Only UTF-8 and UTF-16
	/// have a byte-order mark (<see cref="TextEncoding.SupportsBom"/>). The characters that a Windows single-byte code
	/// page leaves undefined are rejected because their byte values are rejected again when the file is decoded.
	/// </remarks>
	public static byte[] Encode(string content, TextEncoding encoding, bool hasBom)
	{
		ArgumentNullException.ThrowIfNull(content);

		ValidateBom(encoding, hasBom);

		int undefinedIndex = encoding.IndexOfUndefinedCharacter(content);

		if (undefinedIndex >= 0)
		{
			throw new EncoderFallbackException(
				$"The content contains the control character U+{(int)content[undefinedIndex]:X4} at index {undefinedIndex}, which {encoding.DisplayName} cannot round-trip."
			);
		}

		Encoding encoder = encoding.Strict;
		byte[]? preamble = hasBom ? encoding.Bom : null;

		if (preamble is null)
			return encoder.GetBytes(content);

		// The body is encoded directly into the result buffer after the preamble, so the bytes are
		// copied once instead of encoding into a temporary array and copying it again.
		byte[] result = new byte[preamble.Length + encoder.GetByteCount(content)];

		Buffer.BlockCopy(src: preamble, srcOffset: 0, dst: result, dstOffset: 0, count: preamble.Length);
		encoder.GetBytes(s: content, charIndex: 0, charCount: content.Length, bytes: result, byteIndex: preamble.Length);

		return result;
	}

	/// <summary>Finds the first character that <see cref="Encode"/> would refuse to write in an encoding.</summary>
	/// <param name="content">The text to check.</param>
	/// <param name="encoding">The encoding of the output.</param>
	/// <returns>
	/// The index of the first character that <see cref="Encode"/> refuses, or <c>-1</c> when it accepts the whole
	/// text. A surrogate pair that the encoding cannot store reports the index of its high surrogate, and an unpaired
	/// surrogate reports its own index.
	/// </returns>
	/// <exception cref="EncodingUnavailableException">
	/// The encoding cannot be resolved by the process, typically because no code-page provider is registered;
	/// the message names the provider.
	/// </exception>
	/// <remarks>
	/// The rules are those of <see cref="Encode"/>: the characters that a Windows single-byte code page leaves
	/// undefined (see <see cref="TextEncoding"/>), then the strict encoder of the encoding. A host turns the index
	/// into a line and a column with its own line map, to tell the user which character blocks a save.
	/// </remarks>
	public static int IndexOfUnencodable(ReadOnlySpan<char> content, TextEncoding encoding)
	{
		int undefinedIndex = encoding.IndexOfUndefinedCharacter(content);

		// The undefined character is a single character that is no surrogate, so the text before it ends on a whole character.
		ReadOnlySpan<char> before = undefinedIndex >= 0 ? content[..undefinedIndex] : content;
		int refusedIndex = IndexOfRefusedByStrictEncoder(before, encoding.Strict);

		return refusedIndex >= 0 ? refusedIndex : undefinedIndex;
	}

	/// <summary>Checks that a file in an encoding can start with a byte-order mark when it is asked to.</summary>
	/// <param name="encoding">The encoding of the file.</param>
	/// <param name="hasBom"><see langword="true"/> when the file starts with a byte-order mark.</param>
	/// <param name="hasBomExpression">
	/// The name that the exception reports for the argument or property that holds the setting, which the compiler
	/// fills in with the text of the <paramref name="hasBom"/> argument; a host that checks a property passes
	/// the property name.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="hasBom"/> is <see langword="true"/> for an encoding that has no byte-order mark.
	/// </exception>
	/// <remarks>
	/// <see cref="Encode"/> applies this rule, so a host that accepts a format from a setting calls
	/// this where it receives the format, and a bad format fails there and not at the first write.
	/// </remarks>
	public static void ValidateBom(TextEncoding encoding, bool hasBom, [CallerArgumentExpression(nameof(hasBom))] string? hasBomExpression = null)
	{
		if (hasBom && !encoding.SupportsBom)
			throw new ArgumentException($"{encoding.DisplayName} does not support a BOM.", hasBomExpression ?? nameof(hasBom));
	}

	/// <summary>
	/// Checks that a candidate list can drive <see cref="Decode"/>: it holds at least one encoding and lists
	/// none twice.
	/// </summary>
	/// <param name="noBomEncodings">The candidate encodings to check.</param>
	/// <param name="noBomEncodingsExpression">
	/// The name that the exception reports for the argument or property that holds the list, which the compiler
	/// fills in with the text of the <paramref name="noBomEncodings"/> argument; a host that checks a property passes
	/// the property name.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="noBomEncodings"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="noBomEncodings"/> is empty or lists an encoding twice.
	/// </exception>
	/// <remarks>
	/// A host that accepts a candidate list from a setting calls this where it receives the list, so a bad list fails
	/// there and not at the first decode.
	/// </remarks>
	public static void ValidateNoBomEncodings(
		IReadOnlyList<TextEncoding> noBomEncodings,
		[CallerArgumentExpression(nameof(noBomEncodings))] string? noBomEncodingsExpression = null
	)
	{
		string paramName = noBomEncodingsExpression ?? nameof(noBomEncodings);

		ArgumentNullException.ThrowIfNull(noBomEncodings, paramName);

		if (noBomEncodings.Count == 0)
			throw new ArgumentException("At least one candidate encoding is required.", paramName);

		for (int index = 1; index < noBomEncodings.Count; index++)
		{
			for (int earlier = 0; earlier < index; earlier++)
			{
				if (noBomEncodings[index] == noBomEncodings[earlier])
					throw new ArgumentException($"The candidate encoding {noBomEncodings[index].DisplayName} is listed twice.", paramName);
			}
		}
	}

	private static int IndexOfRefusedByStrictEncoder(ReadOnlySpan<char> content, Encoding strict)
	{
		try
		{
			_ = strict.GetByteCount(content);
			return -1;
		}
		catch (EncoderFallbackException)
		{
			// The runtime does not give a position that is reliable for a span, so the characters are tried one by one.
		}

		int index = 0;

		while (index < content.Length)
		{
			// A high surrogate with no low surrogate after it, or a low surrogate alone, is no whole character.
			if (Rune.DecodeFromUtf16(content[index..], out _, out int consumed) != OperationStatus.Done)
				return index;

			try
			{
				_ = strict.GetByteCount(content.Slice(index, consumed));
			}
			catch (EncoderFallbackException)
			{
				return index;
			}

			index += consumed;
		}

		// No single character explains the refusal, so it is reported at the start.
		return 0;
	}

	private static string DecodeStrict(TextEncoding encoding, ReadOnlySpan<byte> content)
	{
		int undefinedIndex = encoding.IndexOfUndefinedByte(content);

		if (undefinedIndex >= 0)
			throw new DecoderFallbackException($"Undefined {encoding.DisplayName} byte 0x{content[undefinedIndex]:X2}.");

		return encoding.Strict.GetString(content);
	}
}
