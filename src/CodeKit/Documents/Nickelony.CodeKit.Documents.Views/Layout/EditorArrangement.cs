using Nickelony.Toolkit.Windowing;

namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>
/// The shape that <see cref="EditorLayout.Arrange(EditorArrangement)"/> gives the groups of a layout: the main area
/// and the floating areas.
/// </summary>
/// <remarks>
/// An arrangement names groups by <see cref="EditorGroup.Id"/> and holds no tab, so applying it reshapes
/// the groups a layout has and loses no tab. A group that the arrangement omits merges its tabs into the first group
/// of the main area.
/// </remarks>
public sealed record EditorArrangement
{
	/// <summary>The arrangement of the main area.</summary>
	public EditorAreaArrangement Main { get; init; } = new();

	/// <summary>The floating areas, in the order of <see cref="EditorLayout.FloatingAreas"/>.</summary>
	public IReadOnlyList<EditorAreaArrangement> Floating { get; init; } = [];
}
