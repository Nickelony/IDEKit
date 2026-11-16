#if AVALONIA
using System.Runtime.CompilerServices;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Bookmarks;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Runtime.CompilerServices;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers how a <see cref="BookmarkTracker"/> built over a text area reacts to the area showing another document.
/// </summary>
[STATestClass]
public sealed class BookmarkTrackerDocumentSwapTests
{
	[TestMethod]
	public void SwappingTheDocument_WithNoBookmarkChange_MakesTheOldDocumentCollectable()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		(BookmarkTracker tracker, WeakReference oldDocument) = BookmarkLineOfNewDocument(editor);

		editor.Document = new TextDocument("one\r\ntwo");

		CollectGarbage();

		// The tracker and the editor outlive the old document, so an anchor or a bound-document field left on the tracker would keep it reachable.
		Assert.IsFalse(oldDocument.IsAlive);

		GC.KeepAlive(tracker);
		GC.KeepAlive(editor);
	}

	[TestMethod]
	public void SwappingTheDocument_ReportsNoBookmarksAndRefusesToSaveUntilBookmarksAreRestored()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using var tracker = new BookmarkTracker(editor.TextArea);

		tracker.ToggleBookmark(editor.Document.GetLineByNumber(2).Offset);

		int changedCount = 0;
		tracker.Changed += (_, _) => changedCount++;

		editor.Document = new TextDocument("one\r\ntwo\r\nthree");

		// The bookmarks mark lines of the old document, so they do not carry over to the new one.
		Assert.IsEmpty(tracker.GetMarkedLineNumbers());
		Assert.IsFalse(tracker.IsBoundToCurrentDocument);
		Assert.ThrowsExactly<InvalidOperationException>(() => tracker.SaveTo(new BookmarkSidecarStore(".bookmarks"), TestDocumentUris.Of("unused")));
		Assert.AreEqual(0, changedCount);

		tracker.RestoreBookmarks([3]);

		Assert.IsTrue(tracker.IsBoundToCurrentDocument);
		Assert.AreSequenceEqual([3], tracker.GetMarkedLineNumbers());
	}

	[TestMethod]
	public void SwappingTheDocument_ToTheSameDocument_KeepsTheBookmarks()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");
		using var tracker = new BookmarkTracker(editor.TextArea);

		tracker.ToggleBookmark(editor.Document.GetLineByNumber(2).Offset);

		editor.Document = editor.Document;

		Assert.IsTrue(tracker.IsBoundToCurrentDocument);
		Assert.AreSequenceEqual([2], tracker.GetMarkedLineNumbers());
	}

	[TestMethod]
	public void Dispose_StopsTheTextAreaFromKeepingTheTrackerAlive()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		WeakReference trackerReference = CreateAndDisposeTracker(editor.TextArea);

		CollectGarbage();

		Assert.IsFalse(trackerReference.IsAlive);

		GC.KeepAlive(editor);
	}

	[TestMethod]
	public void Dispose_ReleasesTheAnchorsOnTheCurrentDocument()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");
		var tracker = new BookmarkTracker(editor.TextArea);

		tracker.ToggleBookmark(editor.Document.GetLineByNumber(2).Offset);
		tracker.Dispose();

		Assert.IsEmpty(tracker.GetMarkedLineNumbers());
		Assert.IsFalse(tracker.IsBoundToCurrentDocument);

		tracker.Dispose();
	}

	[TestMethod]
	public void Constructor_NullTextArea_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new BookmarkTracker(textArea: null!));

	// The old document and its bookmark are created in a frame of their own, so no local of the calling test keeps the document reachable.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static (BookmarkTracker Tracker, WeakReference OldDocument) BookmarkLineOfNewDocument(TextEditor editor)
	{
		var document = new TextDocument("one\r\ntwo\r\nthree");
		editor.Document = document;

		var tracker = new BookmarkTracker(editor.TextArea);
		tracker.ToggleBookmark(document.GetLineByNumber(2).Offset);

		return (tracker, new WeakReference(document));
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference CreateAndDisposeTracker(TextArea textArea)
	{
		var tracker = new BookmarkTracker(textArea);
		tracker.Dispose();

		return new WeakReference(tracker);
	}

	private static void CollectGarbage()
	{
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	}
}
