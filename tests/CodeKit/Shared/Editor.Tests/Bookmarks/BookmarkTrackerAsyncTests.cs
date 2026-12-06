using System.IO;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using static Nickelony.CodeKit.Editor.Avalonia.Tests.DocumentTestHelpers;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
using static Nickelony.CodeKit.Editor.Wpf.Tests.DocumentTestHelpers;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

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
		Assert.AreSequenceEqual([2], [.. store.Saved.Single()]);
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

		Assert.AreSequenceEqual([1], [.. store.Saved.Single()]);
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

		Assert.AreSequenceEqual([1], [.. store.Saved[0]]);
		Assert.AreSequenceEqual([1, 2], [.. store.Saved[1]]);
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
		Assert.AreSequenceEqual([2, 3], [.. tracker.GetMarkedLineNumbers()]);
	}

	[TestMethod]
	public async Task RestoreFromAsync_AFailedLoad_ChangesNothing()
	{
		var document = new TextDocument("one\r\ntwo");
		var tracker = new BookmarkTracker(() => document);
		var store = new ScriptedStore { LoadSucceeds = false, Loaded = [1] };

		tracker.RestoreBookmarks([2]);

		Assert.IsFalse(await tracker.RestoreFromAsync(store, s_document));
		Assert.AreSequenceEqual([2], [.. tracker.GetMarkedLineNumbers()]);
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
	[DataRow("toggle", DisplayName = "AToggle")]
	[DataRow("clear", DisplayName = "AClear")]
	[DataRow("restore", DisplayName = "ARestore")]
	public async Task RestoreFromAsync_TheUserChangesTheBookmarksWhileTheLoadRuns_KeepsTheChangeAndAppliesNothing(string change)
	{
		var document = new TextDocument("one\r\ntwo\r\nthree");
		var tracker = new BookmarkTracker(() => document);
		var store = new ScriptedStore { Loaded = [1, 3], HoldLoads = true };

		tracker.RestoreBookmarks([2]);

		Task<bool> restoring = tracker.RestoreFromAsync(store, s_document);

		switch (change)
		{
			case "toggle":
				tracker.ToggleBookmark(GetLineOffset(document, 3));
				break;
			case "clear":
				tracker.ClearBookmarks();
				break;
			default:
				tracker.RestoreBookmarks([3]);
				break;
		}

		int[] expected = [.. tracker.GetMarkedLineNumbers()];

		store.Release();

		Assert.IsFalse(await restoring, "A change of the user while the load ran voids the loaded numbers.");
		Assert.AreSequenceEqual(expected, [.. tracker.GetMarkedLineNumbers()]);
	}

	[TestMethod]
	public async Task RestoreFromAsync_WaitsForAPendingSaveBeforeItLoads()
	{
		var document = new TextDocument("one\r\ntwo\r\nthree");
		var tracker = new BookmarkTracker(() => document);

		// The load fails on purpose: the held save ends on a pool thread, where this test has no synchronization context to return to,
		// and only the order of the save and the load is under test, which a failed load answers without touching the document.
		var store = new ScriptedStore { LoadSucceeds = false, HoldSaves = true };

		tracker.RestoreBookmarks([1]);

		Task<bool> saving = tracker.SaveToAsync(store, s_document);
		Task<bool> restoring = tracker.RestoreFromAsync(store, s_document);

		await Task.Delay(50);

		Assert.AreEqual(0, store.LoadsStarted, "The load must not start while the earlier save has not ended.");

		store.Release();

		Assert.IsTrue(await saving);
		Assert.IsFalse(await restoring);
		Assert.AreEqual(1, store.LoadsStarted, "The load starts once the save ended.");
	}

	[TestMethod]
	public async Task RestoreFromAsync_AFailedEarlierSave_DoesNotStopTheRestore()
	{
		var document = new TextDocument("one\r\ntwo");
		var tracker = new BookmarkTracker(() => document);
		var store = new ScriptedStore { ThrowOnFirstSave = true, Loaded = [2] };

		tracker.RestoreBookmarks([]);

		Task<bool> saving = tracker.SaveToAsync(store, s_document);

		Assert.IsTrue(await tracker.RestoreFromAsync(store, s_document));
		await Assert.ThrowsAsync<InvalidOperationException>(() => saving);
	}

	[TestMethod]
	public async Task RestoreFromAsync_WithoutADocumentWhenTheLoadProducedANumber_FaultsTheTask()
	{
		TextDocument? document = null;

		var tracker = new BookmarkTracker(() => document);
		var store = new ScriptedStore { Loaded = [1] };

		await Assert.ThrowsAsync<InvalidOperationException>(() => tracker.RestoreFromAsync(store, s_document));
	}

	[TestMethod]
	public void IsRestoring_IsTrueOnlyWhileARestoreRaisesChanged()
	{
		var document = new TextDocument("one\r\ntwo\r\nthree");
		var tracker = new BookmarkTracker(() => document);
		var seen = new List<bool>();

		tracker.Changed += (_, _) => seen.Add(tracker.IsRestoring);

		Assert.IsFalse(tracker.IsRestoring);

		tracker.ToggleBookmark(GetLineOffset(document, 1));
		tracker.ClearBookmarks();
		tracker.RestoreBookmarks([2]);
		tracker.ToggleBookmark(GetLineOffset(document, 3));

		Assert.AreSequenceEqual([false, false, true, false], [.. seen]);
		Assert.IsFalse(tracker.IsRestoring);
	}

	[TestMethod]
	public void IsRestoring_IsFalseAgainWhenAHandlerThrows()
	{
		var document = new TextDocument("one");
		var tracker = new BookmarkTracker(() => document);

		tracker.Changed += (_, _) => throw new InvalidOperationException("The handler fails.");

		Assert.ThrowsExactly<InvalidOperationException>(() => tracker.RestoreBookmarks([1]));
		Assert.IsFalse(tracker.IsRestoring);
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

		public int LoadsStarted { get; private set; }

		public bool TrySave(DocumentUri documentUri, IReadOnlyList<int> bookmarkLineNumbers) => throw new NotSupportedException();

		public bool TryLoad(DocumentUri documentUri, out IReadOnlyList<int> bookmarkLineNumbers) => throw new NotSupportedException();

		public bool TryRename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri) => throw new NotSupportedException();

		public async Task<bool> TrySaveAsync(
			DocumentUri documentUri,
			IReadOnlyList<int> bookmarkLineNumbers,
			CancellationToken cancellationToken = default
		)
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
			lock (_sync)
				LoadsStarted++;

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
