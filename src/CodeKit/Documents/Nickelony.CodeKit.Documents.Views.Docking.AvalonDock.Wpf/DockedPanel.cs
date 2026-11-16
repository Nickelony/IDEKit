using System.Windows;

namespace Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf;

/// <summary>
/// A panel of the application, such as an explorer or a problems list, that AvalonDock hosts around the editor area.
/// </summary>
/// <remarks>
/// A panel is no tab of the editor layout. AvalonDock owns its side, its size, whether it is shown,
/// auto-hide and floating, and saves them, and the host keeps its own content control.
/// </remarks>
public sealed record DockedPanel
{
	/// <summary>
	/// The id that <see cref="EditorAvalonDockPresenter.ShowPanel"/> and a saved layout name the panel by.
	/// </summary>
	public required string Id { get; init; }

	/// <summary>The text of the title of the panel.</summary>
	public required string Title { get; init; }

	/// <summary>The element that the panel shows.</summary>
	public required UIElement Content { get; init; }

	/// <summary>The edge the panel stands on until the user or a restored layout moves it.</summary>
	public DockedPanelSide Side { get; init; } = DockedPanelSide.Left;

	/// <summary>
	/// The width of a panel on the left or the right, or the height of a panel at the bottom,
	/// in device-independent pixels.
	/// </summary>
	/// <remarks>
	/// The panel keeps the value until the user or a restored layout changes it.
	/// </remarks>
	public double Size { get; init; } = 250;

	/// <summary>
	/// The width that the panel keeps when the user drags a splitter, in device-independent pixels, or 0 for none.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The application owns the minimum, so the presenter sets it again each time a layout loads.
	/// </para>
	/// <para>
	/// A layout saved before the application changed it gets the current value.
	/// </para>
	/// </remarks>
	public double MinWidth { get; init; }

	/// <summary>
	/// The height that the panel keeps when the user drags a splitter, in device-independent pixels, or 0 for none.
	/// </summary>
	public double MinHeight { get; init; }
}
