using Avalonia.Controls;

namespace Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia;

/// <summary>A panel of the application, such as an explorer or a problems list, that the dock hosts beside the editor area.</summary>
/// <remarks>
/// A panel is no tab of the editor layout. The dock owns its side, its size and whether it is shown, and the host keeps its own content control.
/// </remarks>
public sealed record DockedPanel
{
	/// <summary>The id that <see cref="EditorDockPresenter.ShowPanel"/> and a saved <see cref="DockedPanelState"/> name the panel by.</summary>
	public required string Id { get; init; }

	/// <summary>The text of the tab of the panel.</summary>
	public required string Title { get; init; }

	/// <summary>The control that the panel shows.</summary>
	public required Control Content { get; init; }

	/// <summary>The edge the panel stands on until a restored state moves it.</summary>
	public DockedPanelSide Side { get; init; } = DockedPanelSide.Left;

	/// <summary>The share of the dock that the panel takes, between 0 and 1, until a restored state sets another.</summary>
	public double Size { get; init; } = 0.2;
}
