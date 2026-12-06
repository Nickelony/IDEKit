using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class BookmarkStoreAsyncTests
{
	private static readonly DocumentUri s_document = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "bookmarks-async.lua"));
	private static readonly DocumentUri s_other = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "bookmarks-async-other.lua"));

	[TestMethod]
	public async Task TrySaveAsync_Default_RunsTheSynchronousSaveWithoutBlockingTheCaller()
	{
		using var gate = new ManualResetEventSlim();
		var store = new GatedStore(gate);

		IBookmarkStore contract = store;

		Task<bool> task = contract.TrySaveAsync(s_document, [2, 5]);

		// The store waits for the gate, so a save that ran on the calling thread would not have returned.
		Assert.IsFalse(task.IsCompleted);

		gate.Set();

		Assert.IsTrue(await task);
		Assert.AreEqual(s_document, store.SavedUri);

		Assert.AreSequenceEqual([2, 5], [.. store.SavedNumbers]);
	}

	[TestMethod]
	public async Task LoadAsync_Default_CarriesTheSuccessAndTheNumbers()
	{
		using var gate = new ManualResetEventSlim();
		var store = new GatedStore(gate) { Loaded = [3, 4] };

		IBookmarkStore contract = store;

		Task<BookmarkLoadResult> task = contract.LoadAsync(s_document);

		Assert.IsFalse(task.IsCompleted);

		gate.Set();

		BookmarkLoadResult result = await task;

		Assert.IsTrue(result.Succeeded);
		Assert.AreSequenceEqual([3, 4], [.. result.LineNumbers]);
	}

	[TestMethod]
	public async Task LoadAsync_Default_ReportsAFailedLoad()
	{
		var store = new GatedStore(gate: null) { LoadSucceeds = false };
		IBookmarkStore contract = store;

		BookmarkLoadResult result = await contract.LoadAsync(s_document);

		Assert.IsFalse(result.Succeeded);
		Assert.IsEmpty(result.LineNumbers);
	}

	[TestMethod]
	public async Task TryRenameAsync_Default_RunsTheSynchronousRename()
	{
		using var gate = new ManualResetEventSlim();
		var store = new GatedStore(gate);

		IBookmarkStore contract = store;

		Task<bool> task = contract.TryRenameAsync(s_document, s_other);

		Assert.IsFalse(task.IsCompleted);

		gate.Set();

		Assert.IsTrue(await task);
		Assert.AreEqual((s_document, s_other), store.Renamed);
	}

	[TestMethod]
	public async Task TrySaveAsync_ACanceledToken_DoesNotSave()
	{
		var store = new GatedStore(gate: null);
		IBookmarkStore contract = store;
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		await Assert.ThrowsAsync<TaskCanceledException>(() => contract.TrySaveAsync(s_document, [1], canceled.Token));
		Assert.IsNull(store.SavedUri);
	}

	[TestMethod]
	public void TryRemove_Default_SavesAnEmptySet()
	{
		var store = new GatedStore(gate: null);
		IBookmarkStore contract = store;

		Assert.IsTrue(contract.TryRemove(s_document));
		Assert.AreEqual(s_document, store.SavedUri);
		Assert.IsEmpty(store.SavedNumbers);
	}

	[TestMethod]
	public void TryRenameFolderAndTryRemoveFolder_Default_ReportFalseSoAHostFallsBackToTheDocuments()
	{
		IBookmarkStore contract = new GatedStore(gate: null);

		Assert.IsFalse(contract.TryRenameFolder(s_document, s_other));
		Assert.IsFalse(contract.TryRemoveFolder(s_document));
	}

	[TestMethod]
	public void FolderMembers_NullArguments_Throw()
	{
		IBookmarkStore contract = new GatedStore(gate: null);

		Assert.ThrowsExactly<ArgumentNullException>(() => contract.TryRemove(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => contract.TryRenameFolder(null!, s_other));
		Assert.ThrowsExactly<ArgumentNullException>(() => contract.TryRenameFolder(s_document, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => contract.TryRemoveFolder(null!));
	}

	[TestMethod]
	public void AsyncMembers_NullArguments_Throw()
	{
		IBookmarkStore contract = new GatedStore(gate: null);

		Assert.ThrowsExactly<ArgumentNullException>(() => contract.TrySaveAsync(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => contract.TrySaveAsync(s_document, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => contract.LoadAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => contract.TryRenameAsync(null!, s_other));
		Assert.ThrowsExactly<ArgumentNullException>(() => contract.TryRenameAsync(s_document, null!));
	}

	/// <summary>
	/// A store that implements the synchronous members only, and holds each of them until a gate opens.
	/// </summary>
	private sealed class GatedStore(ManualResetEventSlim? gate) : IBookmarkStore
	{
		public DocumentUri? SavedUri { get; private set; }

		public IReadOnlyList<int> SavedNumbers { get; private set; } = [];

		public IReadOnlyList<int> Loaded { get; init; } = [];

		public bool LoadSucceeds { get; init; } = true;

		public (DocumentUri Old, DocumentUri New)? Renamed { get; private set; }

		public bool TrySave(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers)
		{
			gate?.Wait(TimeSpan.FromSeconds(10));

			SavedUri = documentUri;
			SavedNumbers = bookmarkLineNumbers;

			return true;
		}

		public bool TryLoad(DocumentUri documentUri, out IReadOnlyList<int> bookmarkLineNumbers)
		{
			gate?.Wait(TimeSpan.FromSeconds(10));

			bookmarkLineNumbers = LoadSucceeds ? Loaded : [];

			return LoadSucceeds;
		}

		public bool TryRename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
		{
			gate?.Wait(TimeSpan.FromSeconds(10));

			Renamed = (oldDocumentUri, newDocumentUri);

			return true;
		}
	}
}
