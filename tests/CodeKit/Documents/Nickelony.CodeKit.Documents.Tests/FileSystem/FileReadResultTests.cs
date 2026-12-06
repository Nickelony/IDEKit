using System.Text;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class FileReadResultTests
{
	private static readonly FileStamp s_stamp = new(Exists: true, Length: 3, LastWriteTimeUtc: DateTime.UnixEpoch, ContentHash: "hash");

	[TestMethod]
	public void Directory_CarriesTheDirectoryStampAndNotTheMissingFileStamp()
	{
		FileReadResult directory = FileReadResult.Directory;

		Assert.IsTrue(directory.IsDirectory);
		Assert.IsTrue(directory.OnDiskStamp.IsDirectory);
		Assert.IsFalse(directory.OnDiskStamp.Exists);
		Assert.AreEqual(FileStamp.Directory, directory.OnDiskStamp);
		Assert.AreNotEqual(FileStamp.Missing, directory.OnDiskStamp);
		Assert.IsFalse(FileReadResult.Missing.IsDirectory);
	}

	[TestMethod]
	public void FromBytes_TakesTheBytesFirstAndTheStampLast_LikeFromContent()
	{
		var bytes = FileReadResult.FromBytes("A"u8.ToArray(), s_stamp);
		var decoded = FileReadResult.FromContent("A", default, s_stamp);

		Assert.AreEqual(s_stamp, bytes.OnDiskStamp);
		Assert.AreEqual(s_stamp, decoded.OnDiskStamp);
		Assert.AreSequenceEqual("A"u8.ToArray(), bytes.RawBytes!.Value.ToArray());
		Assert.IsNull(decoded.RawBytes);
	}

	[TestMethod]
	public void ResolveContent_NullCandidates_ThrowsForEveryKindOfRead()
	{
		var bytes = FileReadResult.FromBytes("A"u8.ToArray(), s_stamp);
		var decoded = FileReadResult.FromContent("A", default, s_stamp);

		Assert.ThrowsExactly<ArgumentNullException>(() => bytes.ResolveContent(default, null!, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => decoded.ResolveContent(default, null!, out _));
	}

	[TestMethod]
	public void ResolveContent_ARawBytesReadDecodesWithTheCandidatesAndAnInvalidListIsAnArgumentError()
	{
		var bytes = FileReadResult.FromBytes(new byte[] { 0xE9 }, s_stamp);

		string content = bytes.ResolveContent(default, [TextEncoding.Utf8, TextEncoding.Windows1252], out TextFileFormat format);

		Assert.AreEqual("\u00E9", content);
		Assert.AreEqual(TextEncoding.Windows1252, format.Encoding);
		Assert.ThrowsExactly<ArgumentException>(() => bytes.ResolveContent(default, [], out _));
	}

	[TestMethod]
	public void ResolveContent_ADecodedReadIgnoresTheCandidatesAndReportsItsOwnFormat()
	{
		var format = new TextFileFormat(TextEncoding.Utf16LittleEndian, true, LineTerminatorStyle.CrLf);
		var decoded = FileReadResult.FromContent("A", format, s_stamp);

		string content = decoded.ResolveContent(default, [], out TextFileFormat resolved);

		Assert.AreEqual("A", content);
		Assert.AreEqual(format, resolved);
	}

	[TestMethod]
	public async Task ResolveContent_OfRawBytes_DecodesByteOrderMarksAndFallbackEncodingAndRecordsLineTerminators()
	{
		using var temp = new TemporaryFolder();

		string directory = temp.Path;
		string classicScriptPath = Path.Combine(directory, "strings.txt");

		File.WriteAllBytes(classicScriptPath, [0x63, 0x61, 0x66, 0xE9, 0x0D, 0x0A]);
		string utf8Path = Path.Combine(directory, "utf8.txt");

		File.WriteAllBytes(utf8Path, TextFileCodec.Encode("one\r\ntwo", TextEncoding.Utf8, true));

		string utf16LittleEndianPath = Path.Combine(directory, "utf16-le.txt");

		File.WriteAllBytes(utf16LittleEndianPath, TextFileCodec.Encode("little", TextEncoding.Utf16LittleEndian, true));

		string utf16BigEndianPath = Path.Combine(directory, "utf16-be.txt");

		File.WriteAllBytes(utf16BigEndianPath, TextFileCodec.Encode("big", TextEncoding.Utf16BigEndian, true));

		var fileSystem = new LocalDocumentFileSystem();

		FileReadResult classicScriptBytes = await fileSystem.ReadAsync(classicScriptPath, CancellationToken.None);
		FileReadResult utf8Bytes = await fileSystem.ReadAsync(utf8Path, CancellationToken.None);
		FileReadResult utf16LittleEndianBytes = await fileSystem.ReadAsync(utf16LittleEndianPath, CancellationToken.None);
		FileReadResult utf16BigEndianBytes = await fileSystem.ReadAsync(utf16BigEndianPath, CancellationToken.None);

		string classicScriptContent = classicScriptBytes.ResolveContent(default, [TextEncoding.Windows1252], out TextFileFormat classicScriptFormat);

		string utf8Content = utf8Bytes.ResolveContent(default, [TextEncoding.Windows1252], out TextFileFormat utf8FormatWithBom);

		string utf16LittleEndianContent = utf16LittleEndianBytes.ResolveContent(
			default,
			[TextEncoding.Windows1252],
			out TextFileFormat utf16LittleEndianFormat
		);

		string utf16BigEndianContent = utf16BigEndianBytes.ResolveContent(
			default,
			[TextEncoding.Windows1252],
			out TextFileFormat utf16BigEndianFormat
		);

		Assert.AreEqual("café\r\n", classicScriptContent);
		Assert.AreEqual(TextEncoding.Windows1252, classicScriptFormat.Encoding);
		Assert.IsFalse(classicScriptFormat.HasBom);
		Assert.AreEqual(LineTerminatorStyle.CrLf, classicScriptFormat.LineTerminatorStyle);
		Assert.AreEqual("one\r\ntwo", utf8Content);
		Assert.AreEqual(TextEncoding.Utf8, utf8FormatWithBom.Encoding);
		Assert.IsTrue(utf8FormatWithBom.HasBom);
		Assert.AreEqual(LineTerminatorStyle.CrLf, utf8FormatWithBom.LineTerminatorStyle);
		Assert.AreEqual("little", utf16LittleEndianContent);
		Assert.AreEqual(TextEncoding.Utf16LittleEndian, utf16LittleEndianFormat.Encoding);
		Assert.IsTrue(utf16LittleEndianFormat.HasBom);
		Assert.AreEqual("big", utf16BigEndianContent);
		Assert.AreEqual(TextEncoding.Utf16BigEndian, utf16BigEndianFormat.Encoding);
		Assert.IsTrue(utf16BigEndianFormat.HasBom);
		Assert.IsTrue(classicScriptBytes.OnDiskStamp.Exists);
		Assert.IsFalse(string.IsNullOrEmpty(classicScriptBytes.OnDiskStamp.ContentHash));
	}

	[TestMethod]
	[DataRow("one", LineTerminatorStyle.None, DisplayName = "None")]
	[DataRow("one\ntwo", LineTerminatorStyle.Lf, DisplayName = "Lf")]
	[DataRow("one\r\ntwo", LineTerminatorStyle.CrLf, DisplayName = "CrLf")]
	[DataRow("one\rtwo", LineTerminatorStyle.Cr, DisplayName = "Cr")]
	[DataRow("one\r\ntwo\nthree\r", LineTerminatorStyle.Mixed, DisplayName = "Mixed")]
	public void ResolveContent_OfRawBytes_RecordsTheLineTerminatorStyleOfTheDecodedText(string content, LineTerminatorStyle expected)
	{
		string decoded = FileReadResult
			.FromBytes(Encoding.UTF8.GetBytes(content), s_stamp)
			.ResolveContent(default, [TextEncoding.Utf8], out TextFileFormat format);

		Assert.AreEqual(content, decoded);
		Assert.AreEqual(expected, format.LineTerminatorStyle);
	}
}
