using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia;

/// <summary>
/// Where a panel stands, how much room it takes and whether it is shown, as the record that
/// <see cref="EditorDockPresenter.CapturePanels"/> writes into its text.
/// </summary>
/// <remarks>
/// The serializers of Dock fail to read back a layout of its Avalonia models, so the presenter saves the panels as
/// these records in a text of its own.
/// </remarks>
internal sealed record DockedPanelState
{
	internal const double DefaultShare = 0.2;

	/// <summary>The <see cref="DockedPanel.Id"/> of the panel.</summary>
	[JsonPropertyName("id")]
	public string Id { get; init; } = string.Empty;

	/// <summary>The edge the panel stands on.</summary>
	[JsonPropertyName("side")]
	public DockedPanelSide Side { get; init; } = DockedPanelSide.Left;

	/// <summary>
	/// The share of the dock of the panel's side, which every panel of that side shares; the first panel on a side sets
	/// it until the user drags the splitter, and a later panel's value is ignored.
	/// </summary>
	[JsonPropertyName("share")]
	public double Share { get; init; } = DefaultShare;

	/// <summary>
	/// The former name of <see cref="Share"/>, which a text saved before the rename still holds;
	/// <see cref="EditorDockPresenter.RestorePanels"/> reads it whenever it is present.
	/// A save never writes it.
	/// </summary>
	[JsonPropertyName("size")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public double? Size { get; init; }

	/// <summary>Whether the panel is shown.</summary>
	[JsonPropertyName("isVisible")]
	public bool IsVisible { get; init; } = true;

	// What a restore reads: the share that a file saved under the former name holds, or else the share.
	internal double ReadShare() => Size is { } legacy ? legacy : Share;
}
