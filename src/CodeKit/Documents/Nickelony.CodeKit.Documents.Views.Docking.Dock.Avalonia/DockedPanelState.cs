namespace Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia;

/// <summary>
/// Where a panel stands, how much room it takes and whether it is shown, as a plain record that a host saves
/// with its own serializer.
/// </summary>
/// <remarks>
/// The serializers of Dock fail to read back a layout of its Avalonia models, so the panels are saved as these records
/// and the editor area is saved as an <c>EditorLayoutState</c>.
/// </remarks>
public sealed record DockedPanelState
{
	/// <summary>The <see cref="DockedPanel.Id"/> of the panel.</summary>
	public string Id { get; init; } = string.Empty;

	/// <summary>The edge the panel stands on.</summary>
	public DockedPanelSide Side { get; init; } = DockedPanelSide.Left;

	/// <summary>The share of the dock that the panel takes.</summary>
	public double Size { get; init; } = 0.2;

	/// <summary>Whether the panel is shown.</summary>
	public bool IsVisible { get; init; } = true;
}
