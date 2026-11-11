using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.CodeKit.Editor.LineStatus;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
using Nickelony.CodeKit.Editor.Wpf.Themes;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Shows the bookmarks and the unsaved-change markers of one editor in its left margins, and persists the bookmarks through a store.
/// </summary>
internal sealed class SampleLineStatus : IDisposable
{
	private readonly BookmarkTracker _bookmarks;
	private readonly UnsavedChangesTracker _unsavedChanges;
	private readonly IBookmarkStore _store;
	private readonly BookmarkMargin _bookmarkMargin;
	private readonly ChangeMarkerMargin _changeMarkerMargin;

	private string? _filePath;

	/// <param name="editor">The editor control whose margins show the markers.</param>
	/// <param name="store">Persists the bookmarks, which the sample keeps in the state of its folder.</param>
	internal SampleLineStatus(TextEditor editor, IBookmarkStore store)
	{
		_store = store;
		_bookmarks = new BookmarkTracker(editor.TextArea);
		_unsavedChanges = new UnsavedChangesTracker(() => editor.Document);

		_bookmarkMargin = new BookmarkMargin(_bookmarks, _bookmarks);
		_changeMarkerMargin = new ChangeMarkerMargin(_unsavedChanges);

		editor.TextArea.LeftMargins.Add(_bookmarkMargin);
		editor.TextArea.LeftMargins.Add(_changeMarkerMargin);

		_bookmarks.Changed += (_, _) => SaveBookmarks();
	}

	/// <summary>The one-based numbers of the lines that differ from the saved baseline.</summary>
	internal IReadOnlyList<int> ChangedLines => _unsavedChanges.GetMarkedLineNumbers();

	/// <summary>The source of the changed lines, which the overview ruler marks.</summary>
	internal ILineStatusSource ChangeSource => _unsavedChanges;

	/// <summary>The source of the bookmarked lines, which the overview ruler marks.</summary>
	internal ILineStatusSource BookmarkSource => _bookmarks;

	/// <summary>The one-based numbers of the bookmarked lines.</summary>
	internal IReadOnlyList<int> BookmarkedLines => _bookmarks.GetMarkedLineNumbers();

	/// <summary>Binds the trackers to a file that has been loaded: the store restores its bookmarks.</summary>
	internal void Bind(string filePath)
	{
		_filePath = filePath;
		_bookmarks.RestoreFrom(_store, SampleDocuments.UriOf(filePath));
	}

	/// <summary>Makes the change markers compare the editor text with the saved text of a view, which follows the store.</summary>
	internal void Follow(ISavedTextSource view) => _unsavedChanges.Follow(view);

	/// <summary>Gives the bookmark icons and the change markers the colors of the theme.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		EditorVisualPalette palette = SampleVisualPalettes.Create(theme);

		palette.Apply(_bookmarkMargin);
		palette.Apply(_changeMarkerMargin);
	}

	/// <summary>Follows the document to the path a rename gave it, so the next save stores the bookmarks under that path.</summary>
	/// <remarks>
	/// The store moves the stored bookmarks of the old path when the rename happens, which the explorer entries do for every document, open or not.
	/// </remarks>
	internal void FollowRename(string newFilePath) => _filePath = newFilePath;

	/// <summary>Toggles the bookmark of the line at the offset.</summary>
	internal void ToggleBookmark(int offset) => _bookmarks.ToggleBookmark(offset);

	public void Dispose()
	{
		_bookmarks.Dispose();
		_unsavedChanges.Dispose();
	}

	private void SaveBookmarks()
	{
		// While the bookmarks are not bound to the current document, SaveTo throws instead of deleting the stored bookmarks.
		if (_filePath is not null && _bookmarks.IsBoundToCurrentDocument)
			_bookmarks.SaveTo(_store, SampleDocuments.UriOf(_filePath));
	}
}
