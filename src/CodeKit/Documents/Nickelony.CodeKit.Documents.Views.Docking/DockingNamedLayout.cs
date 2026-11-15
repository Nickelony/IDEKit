using Nickelony.CodeKit.Documents.Views.Tabs;

namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>A layout that a host saved under a name: the editor area as the editor layout captured it, and what the docking library saved for its panels.</summary>
/// <remarks>
/// The panels belong to the library, so their state is the text that the library writes and a host stores as it is: the text of AvalonDock for
/// <c>Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf</c>, and the host's own serialization of the panel records for another adapter.
/// </remarks>
public sealed record DockingNamedLayout
{
	/// <summary>The name that <see cref="DockingLayoutStore"/> finds the layout by.</summary>
	public string Name { get; init; } = string.Empty;

	/// <summary>The groups, tabs and windows of the editor area, as <see cref="EditorLayout.Capture"/> returned them.</summary>
	public EditorLayoutState Editors { get; init; } = new();

	/// <summary>The state of the panels, as the adapter of the library returned it.</summary>
	public string Panels { get; init; } = string.Empty;
}
