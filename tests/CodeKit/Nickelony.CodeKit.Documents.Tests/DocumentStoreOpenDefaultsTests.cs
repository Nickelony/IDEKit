using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class DocumentStoreOpenDefaultsTests
{
	private static readonly byte[] s_windows1250Bytes = [0xF8, 0xEC, 0x9A];

	private static TextEncoding Windows1250 => TextEncoding.FromCodePage(1250);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void OpenDefaults_Null_ThrowsWhereTheValueIsSet() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentStoreOptions { OpenDefaults = null! });

	[TestMethod]
	public void DocumentIdentity_Null_ThrowsWhereTheValueIsSet() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentStoreOptions { DocumentIdentity = null! });

	[TestMethod]
	public void OpenDefaults_WithNothingSet_AreTheDefaultOpenOptions() =>
		Assert.AreSame(DocumentOpenOptions.Default, DocumentStoreOptions.Default.OpenDefaults);

	[TestMethod]
	public async Task Open_WithoutOptions_DecodesWithTheEncodingCandidatesOfTheStoreDefaults()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("strings.txt");

		File.WriteAllBytes(path, s_windows1250Bytes);

		var options = new DocumentStoreOptions
		{
			OpenDefaults = DocumentOpenOptions.Default with { NoBomEncodings = [TextEncoding.Utf8, Windows1250] },
		};

		await using var store = new DocumentStore(new LocalDocumentFileSystem(), options);

		DocumentOpenResult result = await store.OpenAsync(path, cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual("řěš", result.Snapshot!.Content);
		Assert.AreEqual(Windows1250, result.Snapshot.FileFormat.Encoding);
	}

	[TestMethod]
	public async Task Open_WithoutOptions_OpensAMissingPathInTheNewFileFormatOfTheStoreDefaults()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("new.txt");

		var newFileFormat = new TextFileFormat(TextEncoding.Utf8, HasBom: true, LineTerminatorStyle.CrLf);

		var options = new DocumentStoreOptions
		{
			OpenDefaults = DocumentOpenOptions.Default with { NewFileFormat = newFileFormat },
		};

		await using var store = new DocumentStore(new LocalDocumentFileSystem(), options);

		DocumentOpenResult result = await store.OpenAsync(path, cancellationToken: TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);
		Assert.AreEqual(newFileFormat, result.Snapshot!.FileFormat);
	}

	[TestMethod]
	public async Task Open_WithOptions_ReplacesTheStoreDefaultsAsAWhole()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("missing.txt");

		var options = new DocumentStoreOptions
		{
			OpenDefaults = DocumentOpenOptions.Default with { NewFileFormat = new(TextEncoding.Utf8, HasBom: true, LineTerminatorStyle.CrLf) },
		};

		await using var store = new DocumentStore(new LocalDocumentFileSystem(), options);

		DocumentOpenResult result = await store.OpenAsync(path, DocumentOpenOptions.Default, TestContext.CancellationToken);

		Assert.AreEqual(DocumentOpenOptions.Default.NewFileFormat, result.Snapshot!.FileFormat);
	}
}
