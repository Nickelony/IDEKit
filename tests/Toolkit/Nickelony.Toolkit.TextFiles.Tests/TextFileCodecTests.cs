using System.Text;

namespace Nickelony.Toolkit.TextFiles.Tests;

[TestClass]
public sealed class TextFileCodecTests
{
	private static TextEncoding ShiftJis => TextEncoding.FromCodePage(932);

	private static TextEncoding Windows1250 => TextEncoding.FromCodePage(1250);

	// The Japanese word for Japanese (U+65E5 U+672C U+8A9E) in Shift-JIS, which no UTF-8 reader accepts, and the Czech letters U+0159 U+011B U+0161 in Windows-1250, whose first byte is invalid UTF-8 too.
	private static readonly byte[] s_shiftJisBytes = [0x93, 0xFA, 0x96, 0x7B, 0x8C, 0xEA];
	private static readonly byte[] s_windows1250Bytes = [0xF8, 0xEC, 0x9A];

	[TestMethod]
	public void TextFileCodec_LooksBinary_ZeroByteWithinTheFirst8000Bytes_IsBinary()
	{
		byte[] atTheEnd = new byte[8000];
		Array.Fill(atTheEnd, (byte)'a');
		atTheEnd[7999] = 0;

		byte[] pastTheProbe = new byte[8001];
		Array.Fill(pastTheProbe, (byte)'a');
		pastTheProbe[8000] = 0;

		Assert.IsTrue(TextFileCodec.LooksBinary([0x4D, 0x5A, 0x00, 0x03], [TextEncoding.Utf8]));
		Assert.IsTrue(TextFileCodec.LooksBinary(atTheEnd, [TextEncoding.Utf8]));
		Assert.IsFalse(TextFileCodec.LooksBinary(pastTheProbe, [TextEncoding.Utf8]));
		Assert.IsFalse(TextFileCodec.LooksBinary([0x61, 0x62, 0x63], [TextEncoding.Utf8]));
		Assert.IsFalse(TextFileCodec.LooksBinary([], [TextEncoding.Utf8]));
	}

	[TestMethod]
	public void TextFileCodec_LooksBinary_Utf16TextHoldsZeroBytesByDesign()
	{
		Assert.IsFalse(TextFileCodec.LooksBinary([0xFF, 0xFE, 0x41, 0x00], [TextEncoding.Utf8]));
		Assert.IsFalse(TextFileCodec.LooksBinary([0xFE, 0xFF, 0x00, 0x41], [TextEncoding.Utf8]));
		Assert.IsFalse(TextFileCodec.LooksBinary([0x41, 0x00, 0x42, 0x00], [TextEncoding.Utf8, TextEncoding.Utf16LittleEndian]));
		Assert.IsFalse(TextFileCodec.LooksBinary([0x00, 0x41, 0x00, 0x42], [TextEncoding.Utf16BigEndian]));
	}

	[TestMethod]
	public void TextFileCodec_LooksBinary_Utf32MarkLeavesTheRejectionToDecode()
	{
		byte[] utf32LittleEndian = [0xFF, 0xFE, 0x00, 0x00, 0x41, 0x00, 0x00, 0x00];
		byte[] utf32BigEndian = [0x00, 0x00, 0xFE, 0xFF, 0x00, 0x00, 0x00, 0x41];

		Assert.IsFalse(TextFileCodec.LooksBinary(utf32LittleEndian, [TextEncoding.Utf8]));
		Assert.IsFalse(TextFileCodec.LooksBinary(utf32BigEndian, [TextEncoding.Utf8]));
	}

	[TestMethod]
	public void TextFileCodec_LooksBinary_RejectsNullNoBomEncodings() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => TextFileCodec.LooksBinary([0x00], null!));

	[TestMethod]
	public void TextFileCodec_Encode_RejectsAByteOrderMarkForAnEncodingWithoutOne()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => TextFileCodec.Encode("content", TextEncoding.Windows1252, true));

		Assert.AreEqual("hasBom", exception.ParamName);

		Assert.ThrowsExactly<ArgumentException>(() => TextFileCodec.Encode("content", ShiftJis, true));
	}

	[TestMethod]
	public void TextFileCodec_Encode_TreatsTheDefaultEncodingAsUtf8() =>
		Assert.AreSequenceEqual("é"u8.ToArray(), TextFileCodec.Encode("\u00E9", default, false));

	[TestMethod]
	public void TextFileCodec_Encode_RejectsUndefinedWindows1252CodePoints()
	{
		// The five C1 code points that Windows-1252 leaves undefined are rejected on decode, so the
		// encoder rejects them as well; otherwise, a committed document could never be decoded again.
		EncoderFallbackException exception = Assert.ThrowsExactly<EncoderFallbackException>(() =>
			TextFileCodec.Encode("before\u0081after", TextEncoding.Windows1252, false)
		);

		Assert.Contains("U+0081", exception.Message);
	}

	[TestMethod]
	public void TextFileCodec_Encode_NamesTheIndexOfAnUndefinedCharacterInTheMessage()
	{
		EncoderFallbackException exception = Assert.ThrowsExactly<EncoderFallbackException>(() =>
			TextFileCodec.Encode("before\u0081after", TextEncoding.Windows1252, false)
		);

		Assert.Contains("at index 6", exception.Message);
	}

	[TestMethod]
	[DataRow("", -1)]
	[DataRow("plain text \u00E9\u20AC", -1)]
	[DataRow("a\uD83D\uDE00b", -1, DisplayName = "A valid surrogate pair in UTF-8")]
	public void TextFileCodec_IndexOfUnencodable_Utf8_AcceptsWhatItCanStore(string content, int expected) =>
		Assert.AreEqual(expected, TextFileCodec.IndexOfUnencodable(content, TextEncoding.Utf8));

	[TestMethod]
	public void TextFileCodec_IndexOfUnencodable_Utf8_FindsTheFirstUnpairedSurrogate()
	{
		// An unpaired surrogate cannot be an attribute argument, which the compiler stores as UTF-8, so the cases are built here.
		Assert.AreEqual(2, TextFileCodec.IndexOfUnencodable("ab\uD800c", TextEncoding.Utf8));
		Assert.AreEqual(2, TextFileCodec.IndexOfUnencodable("ab\uDC00c", TextEncoding.Utf8));
		Assert.AreEqual(3, TextFileCodec.IndexOfUnencodable("abc\uD800", TextEncoding.Utf8));
		Assert.AreEqual(1, TextFileCodec.IndexOfUnencodable("a\uD83D\uD83D\uDE00", TextEncoding.Utf8));
	}

	[TestMethod]
	[DataRow("caf\u00E9", -1, DisplayName = "Every character is in the code page")]
	[DataRow("caf\u00E9 \u2603", 5, DisplayName = "A character outside the code page")]
	[DataRow("ab\u0081c", 2, DisplayName = "An undefined character")]
	[DataRow("a\u2603b\u0081", 1, DisplayName = "A refused character before an undefined one")]
	[DataRow("a\u0081b\u2603", 1, DisplayName = "An undefined character before a refused one")]
	[DataRow("ab\uD83D\uDE00", 2, DisplayName = "A surrogate pair the code page cannot store reports its high surrogate")]
	public void TextFileCodec_IndexOfUnencodable_Windows1252_AppliesTheRulesOfEncode(string content, int expected) =>
		Assert.AreEqual(expected, TextFileCodec.IndexOfUnencodable(content, TextEncoding.Windows1252));

	[TestMethod]
	public void TextFileCodec_IndexOfUnencodable_OtherCodePages_FindTheCharacterOutsideThePage()
	{
		Assert.AreEqual(0, TextFileCodec.IndexOfUnencodable("\u0439", Windows1250));
		Assert.AreEqual(1, TextFileCodec.IndexOfUnencodable("a\u00E9", ShiftJis));
		Assert.AreEqual(-1, TextFileCodec.IndexOfUnencodable("\u65E5\u672C\u8A9E", ShiftJis));
		Assert.AreEqual(2, TextFileCodec.IndexOfUnencodable("ab\u0081", Windows1250));
		Assert.AreEqual(2, TextFileCodec.IndexOfUnencodable("ab\uDE00", TextEncoding.Windows1252));
	}

	[TestMethod]
	public void TextFileCodec_IndexOfUnencodable_TheDefaultEncodingIsUtf8() =>
		Assert.AreEqual(1, TextFileCodec.IndexOfUnencodable("a\uD800", default));

	[TestMethod]
	public void TextFileCodec_IndexOfUnencodable_IsNonNegativeExactlyWhenEncodeRefuses()
	{
		string[] samples = ["", "abc", "caf\u00E9", "a\u2603", "a\u0081", "a\uD800b", "\uD83D\uDE00", "\u65E5\u672C", "\u0439"];

		foreach (TextEncoding encoding in new[] { TextEncoding.Utf8, TextEncoding.Windows1252, Windows1250, ShiftJis })
		{
			foreach (string sample in samples)
				Assert.AreEqual(!CanEncode(sample, encoding), TextFileCodec.IndexOfUnencodable(sample, encoding) >= 0, $"{encoding.DisplayName}: {sample}");
		}
	}

	private static bool CanEncode(string content, TextEncoding encoding)
	{
		try
		{
			_ = TextFileCodec.Encode(content, encoding, false);
			return true;
		}
		catch (EncoderFallbackException)
		{
			return false;
		}
	}

	[TestMethod]
	public void TextFileCodec_Windows1252RoundTripsDefinedCodePoints()
	{
		string content = "caf\u00E9\r\n\u2013";

		byte[] bytes = TextFileCodec.Encode(content, TextEncoding.Windows1252, false);

		string decoded = TextFileCodec.Decode(
			bytes,
			noBomEncodings: [TextEncoding.Windows1252],
			encoding: out TextEncoding decodedEncoding,
			hasBom: out bool decodedHasBom
		);

		Assert.AreEqual(content, decoded);
		Assert.AreEqual(TextEncoding.Windows1252, decodedEncoding);
		Assert.IsFalse(decodedHasBom);
	}

	[TestMethod]
	public void TextFileCodec_DecodesBomlessUtf16AndEmptyContent()
	{
		string littleEndianContent = TextFileCodec.Decode(
			bytes: Encoding.Unicode.GetBytes("without mark"),
			noBomEncodings: [TextEncoding.Utf16LittleEndian],
			encoding: out TextEncoding littleEndianEncoding,
			hasBom: out bool littleEndianHasBom
		);

		string bigEndianContent = TextFileCodec.Decode(
			bytes: Encoding.BigEndianUnicode.GetBytes("without mark"),
			noBomEncodings: [TextEncoding.Utf16BigEndian],
			encoding: out TextEncoding bigEndianEncoding,
			hasBom: out bool bigEndianHasBom
		);

		// Without a byte-order mark the caller-supplied encoding decides how the bytes are read.
		Assert.AreEqual("without mark", littleEndianContent);
		Assert.AreEqual(TextEncoding.Utf16LittleEndian, littleEndianEncoding);
		Assert.IsFalse(littleEndianHasBom);
		Assert.AreEqual("without mark", bigEndianContent);
		Assert.AreEqual(TextEncoding.Utf16BigEndian, bigEndianEncoding);
		Assert.IsFalse(bigEndianHasBom);

		// Empty input decodes as empty text and encodes back to empty bytes.
		Assert.AreEqual(
			string.Empty,

			TextFileCodec.Decode(
				bytes: [],
				noBomEncodings: [TextEncoding.Utf8],
				encoding: out TextEncoding emptyEncoding,
				hasBom: out bool emptyHasBom
			)
		);

		Assert.IsEmpty(TextFileCodec.Encode(string.Empty, emptyEncoding, emptyHasBom));

		// A byte-order mark without content still decodes to empty text and reports the mark.
		byte[] bomOnly = TextFileCodec.Encode(string.Empty, TextEncoding.Utf8, true);

		Assert.HasCount(3, bomOnly);

		Assert.AreEqual(
			string.Empty,

			TextFileCodec.Decode(
				bytes: bomOnly,
				noBomEncodings: [TextEncoding.Windows1252],
				encoding: out TextEncoding bomOnlyEncoding,
				hasBom: out bool bomOnlyHasBom
			)
		);

		Assert.IsTrue(bomOnlyHasBom);
		Assert.AreEqual(TextEncoding.Utf8, bomOnlyEncoding);
	}

	[TestMethod]
	public void TextFileCodec_RejectsUtf32UndefinedByteSequencesAndOutOfRangeCharacters()
	{
		// UTF-32 input is rejected by both byte orders even though no text encoding models it.
		byte[] utf32LittleEndian = [0xFF, 0xFE, 0x00, 0x00, 0x41, 0x00, 0x00, 0x00];
		byte[] utf32BigEndian = [0x00, 0x00, 0xFE, 0xFF, 0x00, 0x00, 0x00, 0x41];

		Assert.ThrowsExactly<DecoderFallbackException>(() =>
			TextFileCodec.Decode(bytes: utf32LittleEndian, noBomEncodings: [TextEncoding.Utf8], encoding: out _, hasBom: out _)
		);

		Assert.ThrowsExactly<DecoderFallbackException>(() =>
			TextFileCodec.Decode(bytes: utf32BigEndian, noBomEncodings: [TextEncoding.Utf8], encoding: out _, hasBom: out _)
		);

		// The undefined Windows-1252 byte values are rejected instead of decoding as control characters.
		Assert.ThrowsExactly<DecoderFallbackException>(() =>
			TextFileCodec.Decode(bytes: [0x81], noBomEncodings: [TextEncoding.Windows1252], encoding: out _, hasBom: out _)
		);

		// Windows-1252 can only encode its own repertoire.
		Assert.ThrowsExactly<EncoderFallbackException>(() => TextFileCodec.Encode("\u2603", TextEncoding.Windows1252, false));
	}

	[TestMethod]
	public void TextFileCodec_Encode_RejectsUnpairedSurrogateWithStrictUtf8()
	{
		// The strict UTF-8 encoder rejects an unpaired surrogate instead of writing a replacement
		// character that the next decode would not round-trip.
		Assert.ThrowsExactly<EncoderFallbackException>(() => TextFileCodec.Encode("a\uD800b", TextEncoding.Utf8, false));
	}

	[TestMethod]
	public void TextFileCodec_DecodeBomOnlyUtf16_ReportsTheMarkAndEmptyText()
	{
		string content = TextFileCodec.Decode(bytes: [0xFF, 0xFE], noBomEncodings: [TextEncoding.Utf8], out TextEncoding encoding, out bool hasBom);

		Assert.AreEqual(string.Empty, content);
		Assert.AreEqual(TextEncoding.Utf16LittleEndian, encoding);
		Assert.IsTrue(hasBom);
	}

	[TestMethod]
	public void TextFileCodec_DecodeOddLengthUtf16Payload_IsRejected()
	{
		// The trailing half code unit has no valid decode under the strict fallback.
		Assert.ThrowsExactly<DecoderFallbackException>(() =>
			TextFileCodec.Decode(bytes: [0xFF, 0xFE, 0x41], noBomEncodings: [TextEncoding.Utf8], encoding: out _, hasBom: out _)
		);
	}

	[TestMethod]
	public void TextFileCodec_Encode_RejectsNullContent() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => TextFileCodec.Encode(null!, TextEncoding.Utf8, false));

	[TestMethod]
	public void TextFileCodec_Decode_ValidatesTheNoBomEncodingsEvenWhenAByteOrderMarkDecides()
	{
		byte[] utf8WithMark = [0xEF, 0xBB, 0xBF, 0x41];

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			TextFileCodec.Decode(bytes: utf8WithMark, noBomEncodings: null!, encoding: out _, hasBom: out _)
		);

		Assert.ThrowsExactly<ArgumentException>(() => TextFileCodec.Decode(bytes: utf8WithMark, noBomEncodings: [], encoding: out _, hasBom: out _));

		Assert.ThrowsExactly<ArgumentException>(() =>
			TextFileCodec.Decode(bytes: utf8WithMark, noBomEncodings: [TextEncoding.Utf8, TextEncoding.Utf8], encoding: out _, hasBom: out _)
		);
	}

	[TestMethod]
	public void TextFileCodec_Decode_ByteOrderMarkDecidesBeforeAnyCandidate()
	{
		byte[] utf8WithMark = [0xEF, 0xBB, 0xBF, 0x63, 0x61, 0x66, 0xC3, 0xA9];
		byte[] utf16WithMark = [0xFF, 0xFE, 0x41, 0x00];

		string utf8Text = TextFileCodec.Decode(
			bytes: utf8WithMark,
			noBomEncodings: [ShiftJis, Windows1250],
			encoding: out TextEncoding utf8Encoding,
			hasBom: out bool utf8HasBom
		);

		string utf16Text = TextFileCodec.Decode(
			bytes: utf16WithMark,
			noBomEncodings: [ShiftJis, Windows1250],
			encoding: out TextEncoding utf16Encoding,
			hasBom: out bool utf16HasBom
		);

		Assert.AreEqual("caf\u00E9", utf8Text);
		Assert.AreEqual(TextEncoding.Utf8, utf8Encoding);
		Assert.IsTrue(utf8HasBom);
		Assert.AreEqual("A", utf16Text);
		Assert.AreEqual(TextEncoding.Utf16LittleEndian, utf16Encoding);
		Assert.IsTrue(utf16HasBom);
	}

	[TestMethod]
	public void TextFileCodec_Decode_InvalidBytesAfterAByteOrderMarkFailWithoutTryingACandidate()
	{
		// Windows-1252 would accept 0xC3 0x28, so a candidate that was tried after the mark would hide the failure.
		byte[] invalidAfterMark = [0xEF, 0xBB, 0xBF, 0xC3, 0x28];

		Assert.ThrowsExactly<DecoderFallbackException>(() =>
			TextFileCodec.Decode(bytes: invalidAfterMark, noBomEncodings: [TextEncoding.Windows1252], encoding: out _, hasBom: out _)
		);
	}

	[TestMethod]
	public void TextFileCodec_Decode_FirstCandidateThatDecodesStrictlyWinsAndIsRecorded()
	{
		byte[] ascii = "plain"u8.ToArray();

		// Bytes that both encodings accept belong to the first one listed.
		TextFileCodec.Decode(
			bytes: ascii,
			noBomEncodings: [Windows1250, TextEncoding.Utf8],
			encoding: out TextEncoding firstIsWindows,
			hasBom: out bool firstIsWindowsHasBom
		);

		TextFileCodec.Decode(bytes: ascii, noBomEncodings: [TextEncoding.Utf8, Windows1250], encoding: out TextEncoding firstIsUtf8, hasBom: out _);

		Assert.AreEqual(Windows1250, firstIsWindows);
		Assert.AreEqual(TextEncoding.Utf8, firstIsUtf8);
		Assert.IsFalse(firstIsWindowsHasBom);
	}

	[TestMethod]
	public void TextFileCodec_Decode_InvalidUtf8FallsThroughToTheNextCandidate()
	{
		string windows = TextFileCodec.Decode(
			bytes: s_windows1250Bytes,
			noBomEncodings: [TextEncoding.Utf8, Windows1250],
			encoding: out TextEncoding windowsEncoding,
			hasBom: out _
		);

		string shiftJis = TextFileCodec.Decode(
			bytes: s_shiftJisBytes,
			noBomEncodings: [TextEncoding.Utf8, ShiftJis],
			encoding: out TextEncoding shiftJisEncoding,
			hasBom: out _
		);

		Assert.AreEqual("\u0159\u011B\u0161", windows);
		Assert.AreEqual(Windows1250, windowsEncoding);
		Assert.AreEqual("\u65E5\u672C\u8A9E", shiftJis);
		Assert.AreEqual(ShiftJis, shiftJisEncoding);
	}

	[TestMethod]
	public void TextFileCodec_Decode_ASingleByteCodePageRefusesItsUndefinedBytesSoTheNextCandidateDecodes()
	{
		// 0x81 is undefined in Windows-1250, whereas 0x81 0x40 is the ideographic space in Shift-JIS; the code page must not swallow the
		// byte it leaves undefined.
		byte[] bytes = [0x81, 0x40];

		string text = TextFileCodec.Decode(bytes, noBomEncodings: [Windows1250, ShiftJis], out TextEncoding encoding, hasBom: out _);

		Assert.AreEqual(ShiftJis, encoding);
		Assert.AreEqual("\u3000", text);
	}

	[TestMethod]
	public void TextFileCodec_Decode_EveryCandidateFailingIsOneDecoderFallbackFailureThatNamesThem()
	{
		// Invalid UTF-8, and an odd length that UTF-16 rejects too.
		byte[] bytes = [0xC3, 0x28, 0x41];

		DecoderFallbackException exception = Assert.ThrowsExactly<DecoderFallbackException>(() =>
			TextFileCodec.Decode(bytes, noBomEncodings: [TextEncoding.Utf8, TextEncoding.Utf16LittleEndian], encoding: out _, hasBom: out _)
		);

		Assert.Contains("UTF-8", exception.Message);
		Assert.Contains("UTF-16 LE", exception.Message);
		Assert.IsInstanceOfType<DecoderFallbackException>(exception.InnerException);
	}

	[TestMethod]
	public void TextFileCodec_RoundTripsEachPresetAndCodePageByteForByte()
	{
		(TextEncoding Encoding, string Text, byte[] Bytes)[] cases =
		[
			(TextEncoding.Utf8, "caf\u00E9 \u65E5", [0x63, 0x61, 0x66, 0xC3, 0xA9, 0x20, 0xE6, 0x97, 0xA5]),
			(TextEncoding.Utf16LittleEndian, "A\u00E9", [0x41, 0x00, 0xE9, 0x00]),
			(TextEncoding.Utf16BigEndian, "A\u00E9", [0x00, 0x41, 0x00, 0xE9]),
			(TextEncoding.Windows1252, "caf\u00E9", [0x63, 0x61, 0x66, 0xE9]),
			(Windows1250, "\u0159\u011B\u0161", s_windows1250Bytes),
			(ShiftJis, "\u65E5\u672C\u8A9E", s_shiftJisBytes),
		];

		foreach ((TextEncoding encoding, string text, byte[] bytes) in cases)
		{
			byte[] encoded = TextFileCodec.Encode(text, encoding, false);

			Assert.AreSequenceEqual(bytes, encoded);

			// A candidate list of that encoding alone decodes the bytes it wrote, and records the encoding.
			Assert.AreEqual(
				text,
				TextFileCodec.Decode(bytes: encoded, noBomEncodings: [encoding], encoding: out TextEncoding decoded, hasBom: out _),
				encoding.DisplayName
			);

			Assert.AreEqual(encoding, decoded, encoding.DisplayName);
		}
	}

	[TestMethod]
	public void TextFileCodec_Encode_RejectsACharacterThatTheCodePageCannotRepresent()
	{
		// The strict encoder refuses to write a replacement for a character outside the code page.
		Assert.ThrowsExactly<EncoderFallbackException>(() => TextFileCodec.Encode("\u00E9", ShiftJis, false));
		Assert.ThrowsExactly<EncoderFallbackException>(() => TextFileCodec.Encode("\u0439", Windows1250, false));
	}

	[TestMethod]
	public void TextFileCodec_Windows1250_RefusesItsUndefinedBytesAndCodePointsInBothDirections()
	{
		// The runtime decodes 0x81, 0x83, 0x88, 0x90 and 0x98 to the control character of the same value and encodes it back, so only the
		// codec's own check keeps a file with such a byte from decoding and a document with such a character from being written.
		foreach (byte undefined in new byte[] { 0x81, 0x83, 0x88, 0x90, 0x98 })
		{
			Assert.ThrowsExactly<DecoderFallbackException>(() =>
				TextFileCodec.Decode(bytes: [undefined], noBomEncodings: [Windows1250], encoding: out _, hasBom: out _)
			);

			Assert.ThrowsExactly<EncoderFallbackException>(() => TextFileCodec.Encode(((char)undefined).ToString(), Windows1250, false));
		}

		// 0x80 is the euro sign in Windows-1250, so it is defined.
		Assert.AreEqual("\u20AC", TextFileCodec.Decode(bytes: [0x80], noBomEncodings: [Windows1250], encoding: out _, hasBom: out _));
	}

	[TestMethod]
	public void TextFileCodec_ACodePageThatMapsTheControlRangeKeepsItsControlCharacters()
	{
		// ISO 8859-1 defines every byte, so the undefined-byte rule of the Windows code pages must not touch it.
		var latin1 = TextEncoding.FromCodePage(28591);

		Assert.AreEqual("\u0081", TextFileCodec.Decode(bytes: [0x81], noBomEncodings: [latin1], encoding: out _, hasBom: out _));

		Assert.AreSequenceEqual(new byte[] { 0x81 }, TextFileCodec.Encode("\u0081", latin1, false));
	}

	[TestMethod]
	[DataRow(874, (byte)0xDB, 0xF8C1)]
	[DataRow(1253, (byte)0xAA, 0xF8F9)]
	[DataRow(1255, (byte)0xD9, 0xF88D)]
	[DataRow(1257, (byte)0xA1, 0xF8FC)]
	public void TextFileCodec_WindowsSingleByteCodePages_RefuseTheBytesThatDecodeToPrivateUseInBothDirections(
		int codePage,
		byte privateUseByte,
		int privateUseCharacter
	)
	{
		// The runtime decodes these undefined bytes to a private-use character and encodes it back, so only the codec's own check refuses them.
		var encoding = TextEncoding.FromCodePage(codePage);

		Assert.ThrowsExactly<DecoderFallbackException>(() =>
			TextFileCodec.Decode(bytes: [privateUseByte], noBomEncodings: [encoding], encoding: out _, hasBom: out _)
		);

		Assert.ThrowsExactly<EncoderFallbackException>(() => TextFileCodec.Encode(((char)privateUseCharacter).ToString(), encoding, false));
	}

	[TestMethod]
	public void TextFileCodec_AMacCodePageKeepsTheRuntimesPrivateUseMapping()
	{
		// The undefined-byte rule covers the Windows single-byte code pages only: the Mac pages map 0xF0 to the Apple logo on purpose.
		var macRoman = TextEncoding.FromCodePage(10000);

		Assert.AreEqual("\uF8FF", TextFileCodec.Decode(bytes: [0xF0], noBomEncodings: [macRoman], encoding: out _, hasBom: out _));

		Assert.AreSequenceEqual(new byte[] { 0xF0 }, TextFileCodec.Encode("\uF8FF", macRoman, false));
	}

	[TestMethod]
	public void TextFileCodec_AnEncodingTheProcessCannotResolve_ThrowsInBothDirectionsAndNamesTheProvider()
	{
		// No provider serves this code page, whichever providers the test assembly registered.
		var unresolvable = new TextEncoding(4242);

		// The UTF-8 candidate decodes the first bytes, so the unresolvable candidate is never needed; the invalid bytes need it.
		Assert.AreEqual("A", TextFileCodec.Decode(bytes: [0x41], noBomEncodings: [TextEncoding.Utf8, unresolvable], encoding: out _, hasBom: out _));

		EncodingUnavailableException decode = Assert.ThrowsExactly<EncodingUnavailableException>(() =>
			TextFileCodec.Decode(bytes: [0xC3, 0x28], noBomEncodings: [TextEncoding.Utf8, unresolvable], encoding: out _, hasBom: out _)
		);

		EncodingUnavailableException encode = Assert.ThrowsExactly<EncodingUnavailableException>(() =>
			TextFileCodec.Encode("x", unresolvable, false)
		);

		Assert.Contains("CodePagesEncodingProvider", decode.Message);
		Assert.Contains("CodePagesEncodingProvider", encode.Message);
		Assert.AreEqual("Code page 4242", unresolvable.DisplayName);
	}

	[TestMethod]
	public void TextFileCodec_Decode_ReportsTheEncodingAndTheMarkOfEachKindOfFile()
	{
		// The same candidate list reads all four files: the marks decide three of them, and the code page decodes the one without a mark.
		TextEncoding[] noBomEncodings = [TextEncoding.Utf8, TextEncoding.Windows1252];

		byte[] ansi = [0x63, 0x61, 0x66, 0xE9, 0x0D, 0x0A];
		byte[] utf8 = TextFileCodec.Encode("one\r\ntwo", TextEncoding.Utf8, true);
		byte[] utf16LittleEndian = TextFileCodec.Encode("little", TextEncoding.Utf16LittleEndian, true);
		byte[] utf16BigEndian = TextFileCodec.Encode("big", TextEncoding.Utf16BigEndian, true);

		Assert.AreEqual(
			"caf\xE9\r\n",
			TextFileCodec.Decode(bytes: ansi, noBomEncodings: noBomEncodings, encoding: out TextEncoding ansiEncoding, hasBom: out bool ansiHasBom)
		);

		Assert.AreEqual(TextEncoding.Windows1252, ansiEncoding);
		Assert.IsFalse(ansiHasBom);

		Assert.AreEqual(
			"one\r\ntwo",
			TextFileCodec.Decode(bytes: utf8, noBomEncodings: noBomEncodings, encoding: out TextEncoding utf8Encoding, hasBom: out bool utf8HasBom)
		);

		Assert.AreEqual(TextEncoding.Utf8, utf8Encoding);
		Assert.IsTrue(utf8HasBom);

		Assert.AreEqual(
			"little",

			TextFileCodec.Decode(
				bytes: utf16LittleEndian,
				noBomEncodings: noBomEncodings,
				encoding: out TextEncoding littleEndianEncoding,
				hasBom: out bool littleEndianHasBom
			)
		);

		Assert.AreEqual(TextEncoding.Utf16LittleEndian, littleEndianEncoding);
		Assert.IsTrue(littleEndianHasBom);

		Assert.AreEqual(
			"big",

			TextFileCodec.Decode(
				bytes: utf16BigEndian,
				noBomEncodings: noBomEncodings,
				encoding: out TextEncoding bigEndianEncoding,
				hasBom: out bool bigEndianHasBom
			)
		);

		Assert.AreEqual(TextEncoding.Utf16BigEndian, bigEndianEncoding);
		Assert.IsTrue(bigEndianHasBom);
	}

	[TestMethod]
	public void TextFileCodec_AnAnsiFileOnDisk_ReadsThroughTheCodePageAndWritesBackByteForByte()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("strings.txt");

		// "caf", e acute, a space and an en dash, then a CRLF, in Windows-1252: the e acute byte makes the file invalid UTF-8.
		byte[] original = [0x63, 0x61, 0x66, 0xE9, 0x20, 0x96, 0x0D, 0x0A];

		File.WriteAllBytes(path, original);

		string text = TextFileCodec.Decode(
			bytes: File.ReadAllBytes(path),
			noBomEncodings: [TextEncoding.Utf8, TextEncoding.Windows1252],
			out TextEncoding encoding,
			out bool hasBom
		);

		Assert.AreEqual("caf\xE9 \x2013\r\n", text);
		Assert.AreEqual(TextEncoding.Windows1252, encoding);
		Assert.IsFalse(hasBom);

		File.WriteAllBytes(path, TextFileCodec.Encode(text + "more", encoding, hasBom));

		byte[] expected = [.. original, .. "more"u8.ToArray()];

		Assert.AreSequenceEqual(expected, File.ReadAllBytes(path));
	}

	[TestMethod]
	public void TextFileCodec_ValidateNoBomEncodings_AcceptsADistinctList() =>
		TextFileCodec.ValidateNoBomEncodings([TextEncoding.Utf8, Windows1250, ShiftJis], "noBomEncodings");

	[TestMethod]
	public void TextFileCodec_ValidateNoBomEncodings_RejectsANullEmptyOrRepeatingListAndNamesTheArgument()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => TextFileCodec.ValidateNoBomEncodings(null!, "noBomEncodings"));

		ArgumentException empty = Assert.ThrowsExactly<ArgumentException>(() => TextFileCodec.ValidateNoBomEncodings([], "noBomEncodings"));

		ArgumentException repeated = Assert.ThrowsExactly<ArgumentException>(() =>
			TextFileCodec.ValidateNoBomEncodings([TextEncoding.Utf8, Windows1250, TextEncoding.Utf8], "noBomEncodings")
		);

		Assert.AreEqual("noBomEncodings", empty.ParamName);
		Assert.AreEqual("noBomEncodings", repeated.ParamName);
		Assert.Contains("UTF-8", repeated.Message);
	}

	[TestMethod]
	public void TextFileCodec_ValidateNoBomEncodings_WithoutAName_ReportsTheTextOfTheArgument()
	{
		IReadOnlyList<TextEncoding> noEncodings = [];
		IReadOnlyList<TextEncoding> repeating = [TextEncoding.Utf8, TextEncoding.Utf8];
		IReadOnlyList<TextEncoding> missing = null!;

		Assert.AreEqual("noEncodings", Assert.ThrowsExactly<ArgumentException>(() => TextFileCodec.ValidateNoBomEncodings(noEncodings)).ParamName);
		Assert.AreEqual("repeating", Assert.ThrowsExactly<ArgumentException>(() => TextFileCodec.ValidateNoBomEncodings(repeating)).ParamName);
		Assert.AreEqual("missing", Assert.ThrowsExactly<ArgumentNullException>(() => TextFileCodec.ValidateNoBomEncodings(missing)).ParamName);
	}

	[TestMethod]
	public void TextFileCodec_ValidateBom_AcceptsAMarkOnlyForAnEncodingThatHasOne()
	{
		TextFileCodec.ValidateBom(TextEncoding.Utf8, true);
		TextFileCodec.ValidateBom(TextEncoding.Utf16BigEndian, true);
		TextFileCodec.ValidateBom(TextEncoding.Windows1252, false);

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => TextFileCodec.ValidateBom(ShiftJis, true, "format"));

		Assert.AreEqual("format", exception.ParamName);
		Assert.Contains("does not support a BOM", exception.Message);
	}

	[TestMethod]
	public void TextFileCodec_ValidateBom_WithoutAName_ReportsTheTextOfTheArgument()
	{
		bool withMark = true;

		Assert.AreEqual(
			"withMark",
			Assert.ThrowsExactly<ArgumentException>(() => TextFileCodec.ValidateBom(TextEncoding.Windows1252, withMark)).ParamName
		);
	}

	[TestMethod]
	public void TextFileCodec_Encode_OfAStatefulEncoding_WritesTheShortestFormOfTheTextThatWasRead()
	{
		// ISO-2022-JP switches character sets with escape sequences, so one text has several byte forms: ESC ( J before the letter and ESC ( B after
		// it, and a bare ESC ( B before it, decode to the same "A", and the encoder writes neither escape sequence for ASCII.
		var iso2022Jp = TextEncoding.FromCodePage(50220);

		byte[] withEscapes = [0x1B, 0x28, 0x4A, 0x41, 0x1B, 0x28, 0x42];
		byte[] asciiEscape = [0x1B, 0x28, 0x42, 0x41];

		string first = TextFileCodec.Decode(bytes: withEscapes, noBomEncodings: [iso2022Jp], encoding: out _, hasBom: out _);
		string second = TextFileCodec.Decode(bytes: asciiEscape, noBomEncodings: [iso2022Jp], encoding: out _, hasBom: out _);

		Assert.AreEqual("A", first);
		Assert.AreEqual("A", second);
		Assert.AreSequenceEqual("A"u8.ToArray(), TextFileCodec.Encode(first, iso2022Jp, false));
		Assert.AreSequenceEqual("A"u8.ToArray(), TextFileCodec.Encode(second, iso2022Jp, false));
	}
}
