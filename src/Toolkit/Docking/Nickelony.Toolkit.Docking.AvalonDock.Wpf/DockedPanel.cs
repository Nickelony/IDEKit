using System.Windows;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>
/// A panel of the application, such as an explorer or a problems list, that AvalonDock hosts around the editor area.
/// </summary>
/// <remarks>
/// A panel is no tab of the editor layout. AvalonDock owns its side, its size, whether it is shown,
/// auto-hide and floating, and saves them, and the host keeps its own content control.
/// </remarks>
public sealed record DockedPanel
{
	// The size of a panel that names none, and of one whose size is not a positive finite number.
	internal const double DefaultSize = 250;

	/// <summary>
	/// The id that <see cref="EditorAvalonDockPresenter.ShowPanel"/> and a saved layout name the panel by.
	/// </summary>
	public required string Id { get; init; }

	/// <summary>The text of the title of the panel.</summary>
	public required string Title { get; init; }

	/// <summary>The element that the panel shows.</summary>
	public required UIElement Content { get; init; }

	/// <summary>
	/// The edge the panel stands on until the user or a restored layout moves it; defaults to <see cref="DockedPanelSide.Left"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A panel with an <see cref="AnchorId"/> stands on this edge only when its anchor is not in the layout.
	/// </para>
	/// <para>
	/// A panel without an <see cref="AnchorId"/> joins the pane of another such panel on its edge as a tab.
	/// </para>
	/// </remarks>
	public DockedPanelSide Side { get; init; } = DockedPanelSide.Left;

	/// <summary>
	/// The <see cref="Id"/> of the panel this one stands beside, or <see langword="null"/> to use <see cref="Side"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The anchor is added before this panel, and a panel whose anchor is absent stands on its <see cref="Side"/>.
	/// </para>
	/// <para>
	/// A floating anchor takes only a tab, so any other relation stands on <see cref="Side"/>.
	/// </para>
	/// <para>
	/// An auto-hidden anchor hides this panel on the same edge, as a tab of its group or as a group beside it.
	/// </para>
	/// </remarks>
	public string? AnchorId { get; init; }

	/// <summary>
	/// Where the panel stands by its <see cref="AnchorId"/>; defaults to <see cref="DockedPanelRelationKind.Below"/>.
	/// </summary>
	/// <remarks>
	/// The value changes nothing while <see cref="AnchorId"/> is <see langword="null"/>.
	/// </remarks>
	public DockedPanelRelationKind Relation { get; init; } = DockedPanelRelationKind.Below;

	/// <summary>
	/// The width of a panel on the left or the right, or the height of a panel at the bottom,
	/// in device-independent pixels.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The panel keeps the value until the user or a restored layout changes it. A value that is not positive and finite
	/// gives the default of 250.
	/// </para>
	/// <para>
	/// A panel that starts a new row or column with its <see cref="AnchorId"/> shares the room equally with it instead.
	/// </para>
	/// </remarks>
	public double Size { get; init; } = DefaultSize;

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
