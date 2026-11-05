using System.Text;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>Covers reading and writing a named state file whole: the bytes, the typed form, a missing file, a damaged file and a failed publish.</summary>
[TestClass]
public sealed class WorkspaceStateStoreFileTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static WorkspaceStateStore Create(TemporaryDirectory temp) =>
		WorkspaceStateStore.CreateInWorkspace(temp.Path, ".state", LocalPathComparisonPolicy.ForCurrentPlatform);

	private static string PathOf(WorkspaceStateStore store, string fileName) => Path.Combine(store.StateFolderPath, fileName);

	[TestMethod]
	public async Task ReadAsync_OfAMissingFile_IsMissingWhetherOrNotTheFolderExists()
	{
		using var temp = new TemporaryDirectory();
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
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateWriteResult written = await store.WriteAsync("tabs.bin", new byte[] { 1, 2, 3 }, Token);
		WorkspaceStateReadResult<ReadOnlyMemory<byte>> read = await store.ReadAsync("tabs.bin", Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, written.Outcome);
		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, read.Value.ToArray());
		Assert.IsEmpty(Directory.GetFiles(store.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	public async Task WriteAsync_OverAnExistingFile_ReplacesItWhole()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);

		await store.WriteAsync("tabs.txt", "a long first content"u8.ToArray(), Token);
		await store.WriteAsync("tabs.txt", "short"u8.ToArray(), Token);

		Assert.AreEqual("short", await File.ReadAllTextAsync(PathOf(store, "tabs.txt"), Token));
	}

	[TestMethod]
	public async Task ReadAsync_OfAnEmptyFile_ReadsNoBytes()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);

		await store.WriteAsync("empty.bin", ReadOnlyMemory<byte>.Empty, Token);
		WorkspaceStateReadResult<ReadOnlyMemory<byte>> read = await store.ReadAsync("empty.bin", Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		Assert.IsTrue(read.Value.IsEmpty);
	}

	[TestMethod]
	public async Task WriteAsync_WhereTheStateFolderIsAFile_FailsWithTheException()
	{
		using var temp = new TemporaryDirectory();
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
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore plain = Create(temp);
		await plain.WriteAsync("tabs.txt", "old"u8.ToArray(), Token);

		var failing = new AtomicFilePrimitives { ReplaceFile = static (_, _) => throw new IOException("the replace failed") };
		var store = new WorkspaceStateStore(plain.RootFolderPath, plain.StateFolderPath, plain.PathComparison, failing);

		WorkspaceStateWriteResult result = await store.WriteAsync("tabs.txt", "new"u8.ToArray(), Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.AreEqual("the replace failed", result.Exception?.Message);
		Assert.AreEqual("old", await File.ReadAllTextAsync(PathOf(plain, "tabs.txt"), Token));
		Assert.IsEmpty(Directory.GetFiles(plain.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	public async Task AnOperationWithACanceledToken_IsCanceledAndTouchesNothing()
	{
		using var temp = new TemporaryDirectory();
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
			(await store.WriteAsync("tabs.json", new FakeEntriesDocument(), TestEntriesSerialization.Default.FakeEntriesDocument, canceled.Token)).Outcome
		);

		Assert.IsFalse(Directory.Exists(store.StateFolderPath));
	}

	[TestMethod]
	public async Task TheTypedForms_RoundTripADocument()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		FakeEntriesDocument document = FakeEntriesDocument.With(FakeEntriesDocument.With(null, "a/b.map", 3), "c.map", 7);

		WorkspaceStateWriteResult written = await store.WriteAsync("entries.json", document, TestEntriesSerialization.Default.FakeEntriesDocument, Token);
		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync("entries.json", TestEntriesSerialization.Default.FakeEntriesDocument, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, written.Outcome);
		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		Assert.AreEqual(3, read.Value?.Entries["a/b.map"]);
		Assert.AreEqual(7, read.Value?.Entries["c.map"]);
		Assert.Contains("\"Entries\"", await File.ReadAllTextAsync(PathOf(store, "entries.json"), Token));
	}

	[TestMethod]
	public async Task ReadAsync_OfAMissingFile_IsMissingInTheTypedFormToo()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync("entries.json", TestEntriesSerialization.Default.FakeEntriesDocument, Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Missing, read.Outcome);
		Assert.IsNull(read.Value);
	}

	[TestMethod]
	[DataRow("{ this is not json")]
	[DataRow("")]
	[DataRow("null")]
	[DataRow("[1, 2, 3]")]
	[DataRow("{\"Entries\": 5}")]
	public async Task ReadAsync_OfAFileThatDoesNotDecode_IsFailedAndLeavesTheFileAsItWas(string content)
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		Directory.CreateDirectory(store.StateFolderPath);
		await File.WriteAllTextAsync(PathOf(store, "entries.json"), content, Token);

		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync("entries.json", TestEntriesSerialization.Default.FakeEntriesDocument, Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Failed, read.Outcome);
		Assert.IsNull(read.Value);
		Assert.IsNotNull(read.Exception);
		Assert.AreEqual(content, await File.ReadAllTextAsync(PathOf(store, "entries.json"), Token));
	}

	[TestMethod]
	public async Task ReadAsync_OfAFileThatIsADirectory_IsFailed()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		Directory.CreateDirectory(PathOf(store, "tabs.json"));

		WorkspaceStateReadResult<ReadOnlyMemory<byte>> read = await store.ReadAsync("tabs.json", Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Failed, read.Outcome);
		Assert.IsNotNull(read.Exception);
	}

	[TestMethod]
	public async Task ReadAsync_WhileAnotherHandleHoldsTheFileOpenForWriting_StillReadsIt()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		await store.WriteAsync("tabs.txt", Encoding.UTF8.GetBytes("content"), Token);

		await using var holder = new FileStream(PathOf(store, "tabs.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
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
	public async Task AMember_WithAFileNameThatIsNoSingleName_Throws(string fileName)
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		var typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.ReadAsync(fileName, Token));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.ReadAsync(fileName, typeInfo, Token));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.WriteAsync(fileName, new byte[] { 1 }, Token));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.WriteAsync(fileName, new FakeEntriesDocument(), typeInfo, Token));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.UpdateAsync(fileName, typeInfo, current => current, Token));
	}

	[TestMethod]
	public async Task AMember_WithNullArguments_Throws()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		var typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.ReadAsync(null!, Token));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.ReadAsync<FakeEntriesDocument>("a.json", null!, Token));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.WriteAsync("a.json", (FakeEntriesDocument)null!, typeInfo, Token));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.WriteAsync<FakeEntriesDocument>("a.json", new FakeEntriesDocument(), null!, Token));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.UpdateAsync<FakeEntriesDocument>("a.json", null!, current => current, Token));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.UpdateAsync("a.json", typeInfo, null!, Token));
	}
}
