using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>
/// An area of panes, as a docking library shows it or as the editor layout wants it shown: the main area, or the window
/// of a floating area.
/// </summary>
public sealed record DockingAreaSnapshot
{
	/// <summary>
	/// The library window of a floating area, or <see langword="null"/> for the main area and for a window
	/// that the library lacks.
	/// </summary>
	public object? Key { get; init; }

	/// <summary>The area of the layout; a snapshot of the library leaves it <see langword="null"/>.</summary>
	public EditorArea? Area { get; init; }

	/// <summary>The pane, or the split of panes, that the area shows.</summary>
	public DockingNodeSnapshot Root { get; init; } = new();

	/// <summary>
	/// Where the window stands in the pixels of the virtual desktop, or <see langword="null"/> for the main area
	/// and for a window that reports none.
	/// </summary>
	public WindowBounds? Bounds { get; init; }

	/// <summary>Whether the window is maximized.</summary>
	public bool IsMaximized { get; init; }

	// Compares a snapshot of the layout with a snapshot of the library.
	internal bool Matches(DockingAreaSnapshot shown) => Root.Matches(shown.Root) && Bounds == shown.Bounds && IsMaximized == shown.IsMaximized;
}
