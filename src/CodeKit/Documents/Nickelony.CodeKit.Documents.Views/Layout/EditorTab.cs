using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>
/// One tab of an <see cref="EditorGroup"/>: the document it shows, whether it is pinned and the host object
/// that displays it.
/// </summary>
/// <remarks>
/// A document has at most one tab in a group and any number of tabs across groups, each with a view
/// of its own. The layout creates and changes a tab, so a host reads it and keeps its own view in <see cref="Tag"/>,
/// which <see cref="EditorLayout.SetTag"/> changes.
/// </remarks>
public sealed class EditorTab
{
	internal EditorTab(DocumentUri documentUri, object? tag, bool isPinned)
	{
		DocumentUri = documentUri;
		Tag = tag;
		IsPinned = isPinned;
	}

	/// <summary>The document the tab shows, which <see cref="EditorLayout.RenameDocument"/> keeps current.</summary>
	public DocumentUri DocumentUri { get; internal set; }

	/// <summary>
	/// The host's object for the tab, such as the view that displays the document,
	/// or <see langword="null"/> while the host keeps none.
	/// </summary>
	public object? Tag { get; internal set; }

	/// <summary>
	/// Whether the tab stands among the pinned tabs, which come first in its group and which the closing of several
	/// tabs leaves open.
	/// </summary>
	public bool IsPinned { get; internal set; }

	/// <summary>
	/// Whether the next preview tab opened in the group replaces this tab, which holds the document a person looked
	/// at without choosing to keep it.
	/// </summary>
	/// <remarks>
	/// A group has at most one preview tab. A tab stops being a preview
	/// when the host calls <see cref="EditorLayout.KeepOpen"/>, when the tab is pinned, and when the document is opened
	/// again as a tab to keep.
	/// </remarks>
	public bool IsPreview { get; internal set; }

	/// <summary>The group that holds the tab, or <see langword="null"/> once the tab is closed.</summary>
	public EditorGroup? Group { get; internal set; }

	/// <summary>Whether a group of the layout still holds the tab.</summary>
	public bool IsOpen => Group is not null;
}
