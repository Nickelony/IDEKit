using System.IO;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using static Nickelony.CodeKit.Editor.Avalonia.Tests.DocumentTestHelpers;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
using static Nickelony.CodeKit.Editor.Wpf.Tests.DocumentTestHelpers;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

[TestClass]
public sealed class BookmarkTrackerAsyncTests
{
	private static readonly DocumentUri s_document = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "tracker-async.lua"));

	[TestMethod]
	public async Task SaveToAsync_SavesTheNumbersOfTheCallThroughTheStore()
	{
		var document = new TextDocument("one\r\ntwo\r\nthree");
		var tracker = new BookmarkTracker(() => document);
		var store = new ScriptedStore();

		tracker.RestoreBookmarks([]);
		tracker.ToggleBookmark(GetLineOffset(document, 2));

		bool saved = await tracker.SaveToAsync(store, s_document);

		Assert.IsTrue(saved);
		CollectionAssert.AreEqual(new[] { 2 }, store.Saved.Single().ToArray());
	}

	[TestMethod]
	public async Task SaveToAsync_ReadsTheNumbersWhenCalled_NotWhenTheStoreRuns()
	{
		var document = new TextDocument("one\r\ntwo\r\nthree");
		var tracker = new BookmarkTracker(() => document);
		var store = new ScriptedStore { HoldSaves = true };

		tracker.RestoreBookmarks([]);
		tracker.ToggleBookmark(GetLineOffset(document, 1));

		Task<bool> first = tracker.SaveToAsync(store, s_document);

		tracker.ToggleBookmark(GetLineOffset(document, 3));
		store.Release();

		await first;

		CollectionAssert.AreEqual(new[] { 1 }, store.Saved.Single().ToArray());
	}

	[TestMethod]
	public async Task SaveToAsync_SavesReachTheStoreInTheOrderOfTheCalls()
	{
		var document = new TextDocument("one\r\ntwo\r\nthree");
		var tracker = new BookmarkTracker(() => document);
		var store = new ScriptedStore { HoldSaves = true };

		tracker.RestoreBookmarks([]);
		tracker.ToggleBookmark(GetLineOffset(document, 1));

		Task<bool> first = tracker.SaveToAsync(store, s_document);

		tracker.ToggleBookmark(GetLineOffset(document, 2));

		Task<bool> second = tracker.SaveToAsync(store, s_document);

		// The second save waits for the first, so nothing reaches the store before the first one is released.
		await Task.Delay(50);

		Assert.AreEqual(1, store.Started);

		store.Release();
		await first;

		store.Release();
		await second;

		CollectionAssert.AreEqual(new[] { 1 }, store.Saved[0].ToArray());
		CollectionAssert.AreEqual(new[] { 1, 2 }, store.Saved[1].ToArray());
	}

	[TestMethod]
	public async Task SaveToAsync_AFailedEarlierSave_DoesNotStopTheNextOne()
	{
		var document = new TextDocument("one\r\ntwo");
		var tracker = new BookmarkTracker(() => document);
		var store = new ScriptedStore { ThrowOnFirstSave = true };

		tracker.RestoreBookmarks([]);

		Task<bool> first = tracker.SaveToAsync(store, s_document);
		Task<bool> second = tracker.SaveToAsync(store, s_document);

		await Assert.ThrowsAsync<InvalidOperationException>(() => first);
		Assert.IsTrue(await second);
	}

	[TestMethod]
	public void SaveToAsync_AnUnboundTracker_ThrowsBeforeItReturnsATask()
	{
		var tracker = new BookmarkTracker(() => new TextDocument("one"));
		Assert.ThrowsExactly<InvalidOperationException>(() => tracker.SaveToAsync(new ScriptedStore(), s_document));
	}

	[TestMethod]
	public async Task RestoreFromAsync_ReplacesTheBookmarksWithTheLoadedNumbers()
	{
		var document = new TextDocument("one\r\ntwo\r\nthree");
		var tracker = new BookmarkTracker(() => document);
		var store = new ScriptedStore { Loaded = [2, 3] };

		bool restored = await tracker.RestoreFromAsync(store, s_document);

		Assert.IsTrue(restored);
		CollectionAssert.AreEqual(new[] { 2, 3 }, tracker.GetMarkedLineNumbers().ToArray());
	}

	[TestMethod]
	public async Task RestoreFromAsync_AFailedLoad_ChangesNothing()
	{
		var document = new TextDocument("one\r\ntwo");
		var tracker = new BookmarkTracker(() => document);
		var store = new ScriptedStore { LoadSucceeds = false, Loaded = [1] };

		tracker.RestoreBookmarks([2]);

		Assert.IsFalse(await tracker.RestoreFromAsync(store, s_document));
		CollectionAssert.AreEqual(new[] { 2 }, tracker.GetMarkedLineNumbers().ToArray());
	}

	[TestMethod]
	public async Task RestoreFromAsync_TheEditorShowsAnotherDocumentWhenTheLoadEnds_DropsTheNumbers()
	{
		var first = new TextDocument("one\r\ntwo\r\nthree");
		var second = new TextDocument("other\r\ntext");

		TextDocument current = first;

		var tracker = new BookmarkTracker(() => current);
		var store = new ScriptedStore { Loaded = [3], HoldLoads = true };

		Task<bool> restoring = tracker.RestoreFromAsync(store, s_document);

		current = second;
		store.Release();

		Assert.IsFalse(await restoring);
		Assert.IsEmpty(tracker.GetMarkedLineNumbers());
	}

	[TestMethod]
	public async Task AsyncMembers_NullArguments_Throw()
	{
		var tracker = new BookmarkTracker(() => new TextDocument("one"));
		var store = new ScriptedStore();

		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.SaveToAsync(null!, s_document));
		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.SaveToAsync(store, null!));

		// The restore is an async method, so its guards fault the task it returns.
		await Assert.ThrowsAsync<ArgumentNullException>(() => tracker.RestoreFromAsync(null!, s_document));
		await Assert.ThrowsAsync<ArgumentNullException>(() => tracker.RestoreFromAsync(store, null!));
	}

	private sealed class ScriptedStore : IBookmarkStore
	{
		private readonly object _sync = new();
		private readonly List<TaskCompletionSource> _gates = [];

		private int _awaited;
		private int _released;

		public List<IReadOnlyList<int>> Saved { get; } = [];

		public IReadOnlyList<int> Loaded { get; init; } = [];

		public bool LoadSucceeds { get; init; } = true;

		public bool HoldSaves { get; init; }

		public bool HoldLoads { get; init; }

		public bool ThrowOnFirstSave { get; init; }

		public int Started { get; private set; }

		public bool TrySave(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers) => throw new NotSupportedException();

		public bool TryLoad(DocumentUri documentUri, out IReadOnlyList<int> bookmarkLineNumbers) => throw new NotSupportedException();

		public bool TryRename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri) => throw new NotSupportedException();

		public async Task<bool> TrySaveAsync(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers, CancellationToken cancellationToken = default)
		{
			lock (_sync)
				Started++;

			if (HoldSaves)
				await NextGate().ConfigureAwait(false);

			if (ThrowOnFirstSave && Saved.Count == 0)
			{
				Saved.Add(bookmarkLineNumbers);
				throw new InvalidOperationException("The first save fails.");
			}

			Saved.Add(bookmarkLineNumbers);

			return true;
		}

		public async Task<BookmarkLoadResult> LoadAsync(DocumentUri documentUri, CancellationToken cancellationToken = default)
		{
			if (HoldLoads)
				await NextGate().ConfigureAwait(false);

			return new BookmarkLoadResult(LoadSucceeds, LoadSucceeds ? Loaded : []);
		}

		public void Release()
		{
			lock (_sync)
				GateAt(_released++).TrySetResult();
		}

		private Task NextGate()
		{
			lock (_sync)
				return GateAt(_awaited++).Task;
		}

		// Gates are numbered in the order the store waits on them, and a release opens the oldest one that is still closed, even before the store
		// reaches it.
		private TaskCompletionSource GateAt(int index)
		{
			while (_gates.Count <= index)
				_gates.Add(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

			return _gates[index];
		}
	}
}
