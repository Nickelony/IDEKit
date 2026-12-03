namespace Nickelony.Toolkit.EditorGroups;

/// <summary>
/// The groups, tabs and windows of an <see cref="EditorLayout"/> as plain records that a host serializes
/// with its own context.
/// </summary>
/// <remarks>
/// <see cref="EditorLayout.Capture"/> writes it and <see cref="EditorLayout.Restore"/> reads it. A release that raises
/// <see cref="Version"/> reads the older versions too, and a new optional property of a record grows a state
/// without a new version. A file saved under the former names
/// of <c>Sizes</c>, <c>Document</c>, <c>ActiveDocument</c> and <c>RecentDocuments</c> restores too: each former name is a hidden
/// property that <see cref="EditorLayout.Restore"/> reads whenever it is present, and a save never writes it.
/// </remarks>
public sealed record EditorLayoutState
{
	internal const int CurrentVersion = 1;

	/// <summary>
	/// The version of the format of this state, which is the one <see cref="EditorLayout.Capture"/> writes by default.
	/// </summary>
	public int Version { get; init; } = CurrentVersion;

	/// <summary>Where the groups stand, with the ids of the areas and the places of the floating windows.</summary>
	public EditorArrangement Arrangement { get; init; } = new();

	/// <summary>The tabs of each group of <see cref="Arrangement"/>, in layout order.</summary>
	public IReadOnlyList<EditorGroupState> Groups { get; init; } = [];

	/// <summary>
	/// The id of the group that had the focus, or <see langword="null"/> for the first group that holds a tab.
	/// </summary>
	public string? ActiveGroupId { get; init; }
}
