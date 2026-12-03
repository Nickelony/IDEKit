using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia;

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
	internal const double DefaultShare = 0.2;

	/// <summary>The <see cref="DockedPanel.Id"/> of the panel.</summary>
	public string Id { get; init; } = string.Empty;

	/// <summary>The edge the panel stands on.</summary>
	public DockedPanelSide Side { get; init; } = DockedPanelSide.Left;

	/// <summary>The share of the dock that the panel takes.</summary>
	public double Share { get; init; } = DefaultShare;

	/// <summary>
	/// The former name of <see cref="Share"/>, which a layout file saved before the rename still holds;
	/// <see cref="EditorDockPresenter.RestorePanels"/> reads it whenever it is present.
	/// A save never writes it.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public double? Size { get; init; }

	/// <summary>Whether the panel is shown.</summary>
	public bool IsVisible { get; init; } = true;

	// What a restore reads: the share that a file saved under the former name holds, or else the share.
	internal double ReadShare() => Size is { } legacy ? legacy : Share;
}
