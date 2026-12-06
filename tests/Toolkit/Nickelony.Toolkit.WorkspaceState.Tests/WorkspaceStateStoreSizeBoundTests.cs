using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>
/// Covers the size bound that a write and an update share with a read: content past it is refused and publishes nothing,
/// so the store never writes a file that every later read and update would report as failed.
/// </summary>
[TestClass]
public sealed class WorkspaceStateStoreSizeBoundTests
{
	private const string FileName = "tabs.json";

	private static readonly JsonTypeInfo<FakeEntriesDocument> s_typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static WorkspaceStateStore Create(TemporaryFolder temp) =>
		WorkspaceStateStore.CreateInWorkspace(temp.Path, ".state", LocalPathComparisonPolicy.ForCurrentPlatform);

	// One entry whose key alone is longer than the bound, so the encoded document is past it.
	private static FakeEntriesDocument OversizedDocument() =>
		new() { Entries = new Dictionary<string, int> { [new string('k', (int)StateFileReader.MaxStateFileBytes)] = 1 } };

	[TestMethod]
	public async Task WriteAsync_OfContentOverTheSizeBound_IsFailedWithAnIOExceptionAndPublishesNothing()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateWriteResult result = await store.WriteAsync(FileName, new byte[StateFileTestHelpers.OversizedByteCount], Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<IOException>(result.Exception);
		Assert.IsFalse(Directory.Exists(store.StateFolderPath), "The refused write creates neither the folder nor the file.");
	}

	[TestMethod]
	public async Task WriteAsync_OfContentOverTheSizeBound_LeavesTheFileThatTheStoreHeld()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);
		string path = Path.Combine(store.StateFolderPath, FileName);

		await store.WriteAsync(FileName, "kept"u8.ToArray(), Token);

		WorkspaceStateWriteResult result = await store.WriteAsync(FileName, new byte[StateFileTestHelpers.OversizedByteCount], Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, result.Outcome);
		Assert.AreEqual("kept", await File.ReadAllTextAsync(path, Token));
		Assert.IsEmpty(Directory.GetFiles(store.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	public async Task WriteAsync_OfContentExactlyAtTheSizeBound_IsWrittenAndReadsBack()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateWriteResult written = await store.WriteAsync(FileName, new byte[StateFileReader.MaxStateFileBytes], Token);
		WorkspaceStateReadResult<ReadOnlyMemory<byte>> read = await store.ReadAsync(FileName, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, written.Outcome);
		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		Assert.AreEqual((int)StateFileReader.MaxStateFileBytes, read.Value.Length);
	}

	[TestMethod]
	public async Task WriteAsync_OfADocumentThatEncodesPastTheSizeBound_IsFailedWithAnIOExceptionAndPublishesNothing()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateWriteResult result = await store.WriteAsync(FileName, OversizedDocument(), s_typeInfo, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<IOException>(result.Exception);
		Assert.IsFalse(File.Exists(Path.Combine(store.StateFolderPath, FileName)));
	}

	[TestMethod]
	public async Task UpdateAsync_ToADocumentThatEncodesPastTheSizeBound_IsFailedWithAnIOExceptionAndLeavesTheFile()
	{
		using var temp = new TemporaryFolder();
		WorkspaceStateStore store = Create(temp);
		string path = Path.Combine(store.StateFolderPath, FileName);

		await store.WriteAsync(FileName, FakeEntriesDocument.With(null, "kept", 1), s_typeInfo, Token);

		byte[] before = await File.ReadAllBytesAsync(path, Token);

		WorkspaceStateWriteResult result = await store.UpdateAsync(FileName, s_typeInfo, _ => OversizedDocument(), Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<IOException>(result.Exception);
		Assert.AreSequenceEqual(before, await File.ReadAllBytesAsync(path, Token));
		Assert.IsEmpty(Directory.GetFiles(store.StateFolderPath, "*.tmp"));
	}
}
