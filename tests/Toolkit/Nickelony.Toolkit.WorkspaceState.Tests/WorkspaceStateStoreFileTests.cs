using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>
/// Covers reading and writing a named state file whole: the bytes, the typed form, a missing file, a damaged file
/// and a failed publish.
/// </summary>
[TestClass]
public sealed class WorkspaceStateStoreFileTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static WorkspaceStateStore Create(TemporaryFolder temp) =>
		WorkspaceStateStore.CreateInWorkspace(temp.Path, ".state", LocalPathComparisonPolicy.ForCurrentPlatform);

	private static string PathOf(WorkspaceStateStore store, string fileName) => Path.Combine(store.StateFolderPath, fileName);

	[TestMethod]
	public async Task ReadAsync_OfAMissingFile_IsMissingWhetherOrNotTheFolderExists()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateReadResult<ReadOnlyMemory<byte>> result = await store.ReadAsync("tabs.json", Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Missing, result.Outcome);
		Assert.IsNull(result.Exception);

		Directory.CreateDirectory(store.StateFolderPath);

		Assert.AreEqual(WorkspaceStateReadOutcome.Missing, (await store.ReadAsync("tabs.json", Token)).Outcome);
	}

	[TestMethod]
	public async Task WriteAsync_CreatesTheFolderAndTheFile_AndReadAsyncReturnsTheBytes()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateWriteResult written = await store.WriteAsync("tabs.bin", new byte[] { 1, 2, 3 }, Token);
		WorkspaceStateReadResult<ReadOnlyMemory<byte>> read = await store.ReadAsync("tabs.bin", Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, written.Outcome);
		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		Assert.AreSequenceEqual(new byte[] { 1, 2, 3 }, read.Value.ToArray());
		Assert.IsEmpty(Directory.GetFiles(store.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	public async Task WriteAsync_OverAnExistingFile_ReplacesItWhole()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		await store.WriteAsync("tabs.txt", "a long first content"u8.ToArray(), Token);
		await store.WriteAsync("tabs.txt", "short"u8.ToArray(), Token);

		Assert.AreEqual("short", await File.ReadAllTextAsync(PathOf(store, "tabs.txt"), Token));
	}

	[TestMethod]
	public async Task ReadAsync_OfAnEmptyFile_ReadsNoBytes()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		await store.WriteAsync("empty.bin", ReadOnlyMemory<byte>.Empty, Token);
		WorkspaceStateReadResult<ReadOnlyMemory<byte>> read = await store.ReadAsync("empty.bin", Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		Assert.IsTrue(read.Value.IsEmpty);
	}

	[TestMethod]
	public async Task WriteAsync_WhereTheStateFolderIsAFile_FailsWithTheException()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);
		await File.WriteAllTextAsync(store.StateFolderPath, "in the way", Token);

		WorkspaceStateWriteResult result = await store.WriteAsync("tabs.bin", new byte[] { 1 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, result.Outcome);
		Assert.IsNotNull(result.Exception);
		Assert.AreEqual("in the way", await File.ReadAllTextAsync(store.StateFolderPath, Token));
	}

	[TestMethod]
	public async Task WriteAsync_WhereThePublishRaisesAnErrorOfUnknownEffect_ReportsItAsUnknown()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore plain = Create(temp);
		await plain.WriteAsync("tabs.txt", "old"u8.ToArray(), Token);

		var failing = new AtomicFilePrimitives { ReplaceFile = static (_, _, _) => throw new IOException("the replace failed") };

		var store = new WorkspaceStateStore(
			normalizedRootFolderPath: plain.RootFolderPath,
			normalizedStateFolderPath: plain.StateFolderPath,
			pathComparison: plain.PathComparison,
			primitives: failing
		);

		WorkspaceStateWriteResult result = await store.WriteAsync("tabs.txt", "new"u8.ToArray(), Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.AreEqual("the replace failed", result.Exception?.Message);
		Assert.AreEqual("old", await File.ReadAllTextAsync(PathOf(plain, "tabs.txt"), Token));
		Assert.IsEmpty(Directory.GetFiles(plain.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	public async Task ReadAsync_OfAFileOverTheSizeBound_IsFailedWithAnIOExceptionAndLeavesTheFile()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		string path = PathOf(store, "tabs.json");

		StateFileTestHelpers.CreateOversized(path);

		WorkspaceStateReadResult<ReadOnlyMemory<byte>> bytes = await store.ReadAsync("tabs.json", Token);

		WorkspaceStateReadResult<FakeEntriesDocument> document = await store.ReadAsync(
			"tabs.json",
			typeInfo: TestEntriesSerialization.Default.FakeEntriesDocument,
			Token
		);

		Assert.AreEqual(WorkspaceStateReadOutcome.Failed, bytes.Outcome);
		Assert.IsInstanceOfType<IOException>(bytes.Exception);
		Assert.AreEqual(WorkspaceStateReadOutcome.Failed, document.Outcome);
		Assert.IsInstanceOfType<IOException>(document.Exception);
		Assert.AreEqual(StateFileTestHelpers.OversizedByteCount, new FileInfo(path).Length);
	}

	[TestMethod]
	public async Task AnOperationWithACanceledToken_IsCanceledAndTouchesNothing()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);
		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		Assert.AreEqual(WorkspaceStateReadOutcome.Canceled, (await store.ReadAsync("tabs.bin", canceled.Token)).Outcome);
		Assert.AreEqual(WorkspaceStateWriteOutcome.Canceled, (await store.WriteAsync("tabs.bin", new byte[] { 1 }, canceled.Token)).Outcome);

		Assert.AreEqual(
			WorkspaceStateReadOutcome.Canceled,
			(await store.ReadAsync("tabs.json", TestEntriesSerialization.Default.FakeEntriesDocument, canceled.Token)).Outcome
		);

		Assert.AreEqual(
			WorkspaceStateWriteOutcome.Canceled,

			(
				await store.WriteAsync(
					fileName: "tabs.json",
					document: new FakeEntriesDocument(),
					typeInfo: TestEntriesSerialization.Default.FakeEntriesDocument,
					cancellationToken: canceled.Token
				)
			).Outcome
		);

		Assert.IsFalse(Directory.Exists(store.StateFolderPath));
	}

	[TestMethod]
	public async Task TheTypedForms_RoundTripADocument()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = Create(temp);
		var document = FakeEntriesDocument.With(FakeEntriesDocument.With(null, "a/b.map", 3), "c.map", 7);

		WorkspaceStateWriteResult written = await store.WriteAsync(
			fileName: "entries.json",
			document,
			typeInfo: TestEntriesSerialization.Default.FakeEntriesDocument,
			cancellationToken: Token
		);

		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync(
			"entries.json",
			typeInfo: TestEntriesSerialization.Default.FakeEntriesDocument,
			Token
		);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, written.Outcome);
		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		Assert.AreEqual(3, read.Value?.Entries["a/b.map"]);
		Assert.AreEqual(7, read.Value?.Entries["c.map"]);
		Assert.Contains("\"Entries\"", await File.ReadAllTextAsync(PathOf(store, "entries.json"), Token));
	}

	[TestMethod]
	public async Task ReadAsync_OfAMissingFile_IsMissingInTheTypedFormToo()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync(
			"entries.json",
			typeInfo: TestEntriesSerialization.Default.FakeEntriesDocument,
			Token
		);

		Assert.AreEqual(WorkspaceStateReadOutcome.Missing, read.Outcome);
		Assert.IsNull(read.Value);
	}

	[TestMethod]
	[DataRow("{ this is not json")]
	[DataRow("")]
	[DataRow("null")]
	[DataRow("[1, 2, 3]")]
	[DataRow("{\"Entries\": 5}")]
	public async Task ReadAsync_OfAFileThatDoesNotDecode_IsUndecodableAndLeavesTheFileAsItWas(string content)
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);
		Directory.CreateDirectory(store.StateFolderPath);
		await File.WriteAllTextAsync(PathOf(store, "entries.json"), content, Token);

		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync(
			"entries.json",
			typeInfo: TestEntriesSerialization.Default.FakeEntriesDocument,
			Token
		);

		Assert.AreEqual(WorkspaceStateReadOutcome.Undecodable, read.Outcome);
		Assert.IsNull(read.Value);
		Assert.IsInstanceOfType<JsonException>(read.Exception);
		Assert.AreEqual(content, await File.ReadAllTextAsync(PathOf(store, "entries.json"), Token));
	}

	[TestMethod]
	public async Task WriteAsync_OverADamagedFile_ReplacesItWithoutReadingAndTheNextReadSucceeds()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		JsonTypeInfo<FakeEntriesDocument> typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

		Directory.CreateDirectory(store.StateFolderPath);
		await File.WriteAllTextAsync(PathOf(store, "entries.json"), "{ this is not json", Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Undecodable, (await store.ReadAsync("entries.json", typeInfo, Token)).Outcome);

		var document = FakeEntriesDocument.With(current: null, "a", 1);

		WorkspaceStateWriteResult written = await store.WriteAsync(fileName: "entries.json", document, typeInfo, cancellationToken: Token);
		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync("entries.json", typeInfo, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, written.Outcome);
		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		Assert.AreEqual(1, read.Value?.Entries["a"]);
	}

	[TestMethod]
	public async Task WriteAsync_OverAnOversizedFile_ReplacesIt()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		string path = PathOf(store, "tabs.bin");

		StateFileTestHelpers.CreateOversized(path);

		WorkspaceStateWriteResult written = await store.WriteAsync("tabs.bin", new byte[] { 1, 2, 3 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, written.Outcome);
		Assert.AreEqual(3, new FileInfo(path).Length);
	}

	[TestMethod]
	[DataRow("console")]
	[DataRow("com10")]
	[DataRow("com")]
	[DataRow("lpt")]
	[DataRow("auxiliary.json")]
	[DataRow("nul2.json")]
	public async Task WriteAsync_OfANameThatOnlyStartsLikeADeviceName_IsAccepted(string fileName)
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateWriteResult written = await store.WriteAsync(fileName, new byte[] { 1 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, written.Outcome);
	}

	[TestMethod]
	public async Task ReadAsync_OfAFileThatStartsWithAUtf8ByteOrderMark_DecodesItAndAWriteLeavesNoMark()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = Create(temp);
		JsonTypeInfo<FakeEntriesDocument> typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

		Directory.CreateDirectory(store.StateFolderPath);

		await File.WriteAllBytesAsync(PathOf(store, "entries.json"), [0xEF, 0xBB, 0xBF, .. "{\"Entries\":{\"a\":1}}"u8.ToArray()], Token);

		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync("entries.json", typeInfo, cancellationToken: Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		Assert.AreEqual(1, read.Value?.Entries["a"]);

		WorkspaceStateWriteResult updated = await store.UpdateAsync(
			fileName: "entries.json",
			typeInfo,
			update: current => FakeEntriesDocument.With(current, "b", 2),
			cancellationToken: Token
		);

		byte[] bytes = await File.ReadAllBytesAsync(PathOf(store, "entries.json"), Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, updated.Outcome);
		Assert.AreEqual((byte)'{', bytes[0]);
		Assert.Contains("\"a\":1", Encoding.UTF8.GetString(bytes));
	}

	[TestMethod]
	public async Task ReadAsync_OfAFileThatIsADirectory_IsFailed()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);
		Directory.CreateDirectory(PathOf(store, "tabs.json"));

		WorkspaceStateReadResult<ReadOnlyMemory<byte>> read = await store.ReadAsync("tabs.json", Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Failed, read.Outcome);
		Assert.IsNotNull(read.Exception);
	}

	[TestMethod]
	public async Task ReadAsync_WhileAnotherHandleHoldsTheFileOpenForWriting_StillReadsIt()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);
		await store.WriteAsync("tabs.txt", Encoding.UTF8.GetBytes("content"), Token);

		await using var holder = new FileStream(
			path: PathOf(store, "tabs.txt"),
			mode: FileMode.Open,
			access: FileAccess.ReadWrite,
			share: FileShare.ReadWrite | FileShare.Delete
		);

		WorkspaceStateReadResult<ReadOnlyMemory<byte>> read = await store.ReadAsync("tabs.txt", Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		Assert.AreEqual("content", Encoding.UTF8.GetString(read.Value.Span));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("..")]
	[DataRow("a/b.json")]
	[DataRow("a\\b.json")]
	[DataRow("a:b.json")]
	[DataRow("con")]
	[DataRow("CON")]
	[DataRow("Prn.json")]
	[DataRow("aux.tar.gz")]
	[DataRow("NUL")]
	[DataRow("com0")]
	[DataRow("COM1")]
	[DataRow("lpt9.log")]
	[DataRow("con .txt")]
	[DataRow("CONIN$")]
	[DataRow("conout$.log")]
	[DataRow("COM\u00B9")]
	[DataRow("lpt\u00B2.txt")]
	public async Task AMember_WithAFileNameThatIsNoSingleName_Throws(string fileName)
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = Create(temp);
		JsonTypeInfo<FakeEntriesDocument> typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.ReadAsync(fileName, Token));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.ReadAsync(fileName, typeInfo, Token));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.WriteAsync(fileName, new byte[] { 1 }, Token));

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			store.WriteAsync(fileName, document: new FakeEntriesDocument(), typeInfo, cancellationToken: Token)
		);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			store.UpdateAsync(fileName, typeInfo, update: current => current, cancellationToken: Token)
		);
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheStateFolderIsALink_FailsAndWritesNothingBehindTheLink()
	{
		using var temp = new TemporaryFolder();

		string elsewhere = Directory.CreateDirectory(Path.Combine(temp.Path, "elsewhere")).FullName;
		WorkspaceStateStore store = Create(temp);

		StateFileTestHelpers.CreateFolderLinkOrSkip(store.StateFolderPath, elsewhere);

		try
		{
			WorkspaceStateWriteResult written = await store.WriteAsync("tabs.bin", new byte[] { 1, 2, 3 }, Token);

			Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, written.Outcome);
			Assert.IsInstanceOfType<IOException>(written.Exception);
			Assert.IsEmpty(Directory.GetFileSystemEntries(elsewhere));
		}
		finally
		{
			// The link goes before the folder, so a recursive delete never has to cross it.
			TestLinks.Remove(store.StateFolderPath);
		}
	}

	[TestMethod]
	public async Task UpdateAsync_WhenTheStateFolderIsALink_FailsAndWritesNothingBehindTheLink()
	{
		using var temp = new TemporaryFolder();

		string elsewhere = Directory.CreateDirectory(Path.Combine(temp.Path, "elsewhere")).FullName;
		WorkspaceStateStore store = Create(temp);

		StateFileTestHelpers.CreateFolderLinkOrSkip(store.StateFolderPath, elsewhere);

		try
		{
			WorkspaceStateWriteResult written = await store.UpdateAsync(
				fileName: "notes.json",
				typeInfo: TestEntriesSerialization.Default.FakeEntriesDocument,
				update: current => current ?? new FakeEntriesDocument(),
				cancellationToken: Token
			);

			Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, written.Outcome);
			Assert.IsInstanceOfType<IOException>(written.Exception);
			Assert.IsEmpty(Directory.GetFileSystemEntries(elsewhere));
		}
		finally
		{
			// The link goes before the folder, so a recursive delete never has to cross it.
			TestLinks.Remove(store.StateFolderPath);
		}
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheStateFileIsALink_FailsAndLeavesTheTargetAlone()
	{
		using var temp = new TemporaryFolder();

		string target = Path.Combine(temp.Path, "target.txt");
		WorkspaceStateStore store = Create(temp);

		await File.WriteAllTextAsync(target, "original", Token);
		Directory.CreateDirectory(store.StateFolderPath);
		StateFileTestHelpers.CreateFileLinkOrSkip(PathOf(store, "tabs.bin"), target);

		WorkspaceStateWriteResult written = await store.WriteAsync("tabs.bin", new byte[] { 1, 2, 3 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, written.Outcome);
		Assert.IsInstanceOfType<IOException>(written.Exception);
		Assert.AreEqual("original", await File.ReadAllTextAsync(target, Token));
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheFolderBecomesALinkAfterAnEarlierWrite_FailsOnTheNextWrite()
	{
		using var temp = new TemporaryFolder();

		string elsewhere = Directory.CreateDirectory(Path.Combine(temp.Path, "elsewhere")).FullName;
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateWriteResult first = await store.WriteAsync("tabs.bin", new byte[] { 1 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, first.Outcome);

		Directory.Delete(store.StateFolderPath, recursive: true);
		StateFileTestHelpers.CreateFolderLinkOrSkip(store.StateFolderPath, elsewhere);

		try
		{
			WorkspaceStateWriteResult second = await store.WriteAsync("tabs.bin", new byte[] { 2 }, Token);

			Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, second.Outcome);
			Assert.IsEmpty(Directory.GetFileSystemEntries(elsewhere));
		}
		finally
		{
			// The link goes before the folder, so a recursive delete never has to cross it.
			TestLinks.Remove(store.StateFolderPath);
		}
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheStateFolderIsAJunctionWhoseReparseDataCannotBeRead_FailsAndWritesNothingBehindTheLink()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows has a junction.");

		using var temp = new TemporaryFolder();

		string elsewhere = Directory.CreateDirectory(Path.Combine(temp.Path, "elsewhere")).FullName;
		WorkspaceStateStore store = Create(temp);

		if (!TestLinks.TryCreateJunction(store.StateFolderPath, elsewhere))
			Assert.Inconclusive("The session may not create a junction.");

		try
		{
			if (!TestLinks.TryDenyAccess(store.StateFolderPath))
				Assert.Inconclusive("The session may not deny access to a junction with icacls.");

			// The framework reports such a junction with no link target, as it does a folder, so only the reparse tag shows it.
			WorkspaceStateWriteResult written = await store.WriteAsync("tabs.bin", new byte[] { 1, 2, 3 }, Token);

			Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, written.Outcome);
			Assert.IsInstanceOfType<IOException>(written.Exception);
			Assert.IsEmpty(Directory.GetFileSystemEntries(elsewhere));
		}
		finally
		{
			// The deny entry denies the delete too, so it goes before the junction does.
			TestLinks.RestoreAccess(store.StateFolderPath);
			TestLinks.Remove(store.StateFolderPath);
		}
	}

	[TestMethod]
	public async Task AMember_WithNullArguments_Throws()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = Create(temp);
		JsonTypeInfo<FakeEntriesDocument> typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.ReadAsync(null!, Token));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.ReadAsync<FakeEntriesDocument>("a.json", null!, Token));

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.WriteAsync(fileName: "a.json", document: (FakeEntriesDocument)null!, typeInfo, cancellationToken: Token)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.WriteAsync<FakeEntriesDocument>(fileName: "a.json", document: new FakeEntriesDocument(), typeInfo: null!, cancellationToken: Token)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.UpdateAsync<FakeEntriesDocument>(fileName: "a.json", typeInfo: null!, update: current => current, cancellationToken: Token)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			store.UpdateAsync(fileName: "a.json", typeInfo, update: null!, cancellationToken: Token)
		);
	}
}
