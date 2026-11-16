using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>One document of a pane, as a docking library shows it or as the editor layout wants it shown.</summary>
public sealed record DockingTabSnapshot
{
	/// <summary>
	/// The library document, or <see langword="null"/> while the library has none for <see cref="Tab"/>.
	/// </summary>
	public object? Key { get; init; }

	/// <summary>
	/// The tab of the layout that the document shows; a snapshot of the library leaves it <see langword="null"/>.
	/// </summary>
	public EditorTab? Tab { get; init; }
}
