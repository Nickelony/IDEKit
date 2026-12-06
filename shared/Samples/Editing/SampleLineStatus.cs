using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.CodeKit.Editor.LineStatus;
using Nickelony.CodeKit.Text;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Shows the bookmarks and the unsaved-change markers of one editor in its left margins, and persists the bookmarks
/// through a store when they change and when the document is saved.
/// </summary>
internal sealed class SampleLineStatus : IDisposable
{
	private readonly BookmarkTracker _bookmarks;
	private readonly UnsavedChangesTracker _unsavedChanges;
	private readonly IBookmarkStore _store;

	private ISavedTextSource? _savedTextSource;
	private string? _filePath;

	/// <param name="editor">The editor control whose margins show the markers.</param>
	/// <param name="store">Persists the bookmarks, which the sample keeps in the state of its folder.</param>
	internal SampleLineStatus(TextEditor editor, IBookmarkStore store)
	{
		_store = store;
		_bookmarks = new BookmarkTracker(editor.TextArea);
		_unsavedChanges = new UnsavedChangesTracker(() => editor.Document);

		editor.TextArea.LeftMargins.Add(new BookmarkMargin(_bookmarks));
		editor.TextArea.LeftMargins.Add(new ChangeMarkerMargin(_unsavedChanges));

		_bookmarks.Changed += (_, _) => SaveBookmarks();
	}

	/// <summary>The one-based numbers of the lines that differ from the saved baseline.</summary>
	internal IReadOnlyList<int> ChangedLineNumbers => _unsavedChanges.GetMarkedLineNumbers();

	/// <summary>The source of the changed lines, which the overview ruler marks.</summary>
	internal ILineStatusSource ChangeSource => _unsavedChanges;

	/// <summary>The source of the bookmarked lines, which the overview ruler marks.</summary>
	internal ILineStatusSource BookmarkSource => _bookmarks;

	/// <summary>The one-based numbers of the bookmarked lines.</summary>
	internal IReadOnlyList<int> BookmarkedLineNumbers => _bookmarks.GetMarkedLineNumbers();

	/// <summary>Binds the trackers to a file that has been loaded: the store restores its bookmarks.</summary>
	internal void Bind(string filePath)
	{
		_filePath = filePath;
		_bookmarks.RestoreFrom(_store, SampleDocuments.UriOf(filePath));
	}

	/// <summary>
	/// Makes the change markers compare the editor text with the saved text of a view, which follows the store, and
	/// saves the bookmarks again when the view reports a saved text.
	/// </summary>
	internal void Follow(ISavedTextSource view)
	{
		_unsavedChanges.Follow(view);

		if (_savedTextSource is { } previous)
			previous.SavedTextChanged -= HandleSavedTextChanged;

		_savedTextSource = view;
		view.SavedTextChanged += HandleSavedTextChanged;
	}

	/// <summary>
	/// Follows the document to the path a rename gave it, so the next save stores the bookmarks under that path.
	/// </summary>
	/// <remarks>
	/// The store moves the stored bookmarks of the old path when the rename happens, which the explorer entries
	/// do for every document, open or not.
	/// </remarks>
	internal void FollowRename(string newFilePath) => _filePath = newFilePath;

	/// <summary>Toggles the bookmark of the line at the offset.</summary>
	internal void ToggleBookmark(int offset) => _bookmarks.ToggleBookmark(offset);

	public void Dispose()
	{
		if (_savedTextSource is { } view)
			view.SavedTextChanged -= HandleSavedTextChanged;

		_bookmarks.Dispose();
		_unsavedChanges.Dispose();
	}

	// An edit that moves a bookmarked line raises no Changed, so the stored numbers catch up when the document is saved. A view that closes
	// reports no saved text, and its bookmarks are not saved then.
	private void HandleSavedTextChanged(object? sender, EventArgs e)
	{
		if (sender is ISavedTextSource { SavedText: not null })
			SaveBookmarks();
	}

	private void SaveBookmarks()
	{
		// A restore raises Changed too, and saving then would write the set that the document truncated back over the stored one.
		// While the bookmarks are not bound to the current document, SaveTo throws instead of deleting the stored bookmarks.
		if (_filePath is not null && !_bookmarks.IsRestoring && _bookmarks.IsBoundToCurrentDocument)
			_bookmarks.SaveTo(_store, SampleDocuments.UriOf(_filePath));
	}
}
