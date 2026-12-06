using System.ComponentModel;

namespace Nickelony.Toolkit.EditorGroups;

/// <summary>
/// The groups, tabs and windows of an <see cref="EditorLayout"/> as plain records that a host serializes
/// with its own context.
/// </summary>
/// <remarks>
/// <see cref="EditorLayout.Capture"/> writes it and <see cref="EditorLayout.Restore"/> reads it. A release that raises
/// <see cref="Version"/> reads the older versions too, and a new optional property of a record grows a state
/// without a new version. A state saved before 1.0 stores four values under their former names (<c>Sizes</c>,
/// <c>Document</c>, <c>ActiveDocument</c> and <c>RecentDocuments</c>) and still works: each former name is a hidden
/// property that <see cref="EditorLayout.Restore"/> and <see cref="EditorLayout.Arrange(EditorLayoutState)"/> read
/// whenever it is present, and a save never writes it.
/// </remarks>
public sealed record EditorLayoutState
{
	/// <summary>
	/// The newest version of the format: the one that <see cref="EditorLayout.Capture"/> writes, and the newest one that
	/// <see cref="EditorLayout.Restore"/> and <see cref="EditorLayout.Arrange(EditorLayoutState)"/> read.
	/// </summary>
	/// <remarks>
	/// A property and not a constant, so a host that reads it does not compile a version into its own assembly. A host
	/// that keeps the state in a file compares <see cref="Version"/> with it before it trusts the rest.
	/// </remarks>
	public static int CurrentVersion => 1;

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

	/// <summary>
	/// Gives the state the current names: a value that a state saved before 1.0 holds under a former name moves
	/// to its current property and wins over the value of that property, and the former property becomes
	/// <see langword="null"/>.
	/// </summary>
	/// <returns>
	/// A state that holds no value under a former name, or this state when it holds none already.
	/// </returns>
	/// <remarks>
	/// A host that keeps a state as it was read calls it so that its next save writes the current names only.
	/// </remarks>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public EditorLayoutState FoldFormerNames() => EditorLayoutStateConversion.FoldFormerNames(this);
}
