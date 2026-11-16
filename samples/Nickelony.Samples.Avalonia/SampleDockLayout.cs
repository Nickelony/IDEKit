using Nickelony.CodeKit.Documents.Views.Docking;
using Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia;
using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.Samples.Avalonia;

/// <summary>
/// The dock of the sample as it is remembered between runs: the editor layout, the panels and the layouts that a person
/// saved by name.
/// </summary>
/// <param name="Version">
/// The version of the form; a file of another version is read as no state, and the next save replaces it.
/// </param>
/// <param name="Editors">The groups, tabs and windows of the editor area.</param>
/// <param name="Panels">The side, the size and the visibility of each panel.</param>
/// <param name="Layouts">
/// The layouts that a person saved by name, or <see langword="null"/> in a file that was written before the sample
/// kept any.
/// </param>
internal sealed record SampleDockLayout(
	int Version,
	EditorLayoutState Editors,
	IReadOnlyList<DockedPanelState> Panels,
	DockingLayoutStoreState? Layouts = null
)
{
	/// <summary>The version that this sample writes and reads.</summary>
	internal const int CurrentVersion = 1;
}
