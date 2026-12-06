using Avalonia.Controls;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia;

/// <summary>
/// A panel of the application, such as an explorer or a problems list, that the dock hosts beside the editor area.
/// </summary>
/// <remarks>
/// A panel is no tab of the editor layout. The dock owns its side, its share and whether it is shown, and the host
/// keeps its own content control.
/// </remarks>
public sealed record DockedPanel
{
	/// <summary>
	/// The id that <see cref="EditorDockPresenter.ShowPanel"/> and a saved panel record name the panel by.
	/// </summary>
	public required string Id { get; init; }

	/// <summary>The text of the tab of the panel.</summary>
	public required string Title { get; init; }

	/// <summary>The control that the panel shows.</summary>
	public required Control Content { get; init; }

	/// <summary>
	/// The edge the panel stands on until a restored state moves it; defaults to <see cref="DockedPanelSide.Left"/>.
	/// </summary>
	public DockedPanelSide Side { get; init; } = DockedPanelSide.Left;

	/// <summary>
	/// The share of the dock of the panel's side, which every panel of that side shares; the first panel on a side sets
	/// it until the user drags the splitter, and a later panel's value is ignored.
	/// </summary>
	/// <remarks>
	/// A share outside the range that the dock allows is brought inside it, and one that is not a number takes
	/// the default.
	/// </remarks>
	public double Share { get; init; } = 0.2;
}
