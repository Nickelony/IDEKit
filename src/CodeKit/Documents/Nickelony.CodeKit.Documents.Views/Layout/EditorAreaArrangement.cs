using Nickelony.Toolkit.Windowing;

namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>The arrangement of one <see cref="EditorArea"/>.</summary>
public sealed record EditorAreaArrangement
{
	/// <summary>
	/// The id of the area to arrange, or <see langword="null"/> for the layout to keep the id of the main area
	/// and to assign one to a new floating area.
	/// </summary>
	public string? Id { get; init; }

	/// <summary>The group, or the split of groups, that the area holds.</summary>
	public EditorArrangementNode Root { get; init; } = new();

	/// <summary>Where the window of a floating area stands; the main area takes <see langword="null"/>.</summary>
	public WindowBounds? Bounds { get; init; }

	/// <summary>
	/// Whether the window of a floating area is maximized; the main area takes <see langword="false"/>.
	/// </summary>
	public bool IsMaximized { get; init; }
}
