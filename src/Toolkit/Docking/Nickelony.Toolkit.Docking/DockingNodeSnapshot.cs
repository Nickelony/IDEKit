using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking;

/// <summary>
/// A part of the arrangement of an area, as a docking library shows it or as the editor layout wants it shown: a pane,
/// or a split of nodes.
/// </summary>
/// <remarks>
/// A pane node sets <see cref="Pane"/> and nothing else. A split node
/// sets <see cref="Orientation"/> and <see cref="Children"/>, and may set <see cref="Shares"/>. A node that sets
/// neither stands for an area that shows nothing.
/// </remarks>
public sealed record DockingNodeSnapshot
{
	// Two shares that differ by less than this are one share, because a library reports the proportions of what it laid out.
	private const double ShareTolerance = 1e-3;

	/// <summary>The pane that a pane node shows.</summary>
	public DockingPaneSnapshot? Pane { get; init; }

	/// <summary>How a split node stands its children.</summary>
	public EditorSplitOrientation? Orientation { get; init; }

	/// <summary>The children of a split node, in order.</summary>
	public IReadOnlyList<DockingNodeSnapshot>? Children { get; init; }

	/// <summary>
	/// The share of each child of a split node, in any scale, or <see langword="null"/> for equal shares.
	/// </summary>
	/// <remarks>
	/// A share that is not positive and finite makes every share equal, such as the not-a-number proportion of a dock
	/// that no layout pass has measured.
	/// </remarks>
	public IReadOnlyList<double>? Shares { get; init; }

	/// <summary>
	/// Reads the share of each child of a split node as a fraction, so a target sets the proportions of the library
	/// from it.
	/// </summary>
	/// <returns>
	/// One share for each child, which sum to 1 and are equal when <see cref="Shares"/> cannot be read; an empty list
	/// for a node with no children.
	/// </returns>
	public IReadOnlyList<double> GetShares() => Children is { } children ? NormalizeShares(Shares, children.Count) : [];

	// Compares a snapshot of the layout with a snapshot of the library.
	internal bool Matches(DockingNodeSnapshot shown)
	{
		if (Pane is { } pane)
			return shown.Pane is { } shownPane && pane.Matches(shownPane);

		if (Children is not { } children || shown.Children is not { } shownChildren)
			return false;

		if (Orientation != shown.Orientation || children.Count != shownChildren.Count)
			return false;

		for (int i = 0; i < children.Count; i++)
		{
			if (!children[i].Matches(shownChildren[i]))
				return false;
		}

		IReadOnlyList<double> mine = NormalizeShares(Shares, children.Count);
		IReadOnlyList<double> theirs = NormalizeShares(shown.Shares, children.Count);

		return !mine.Where((share, index) => Math.Abs(share - theirs[index]) >= ShareTolerance).Any();
	}

	// Scales the shares to sum to 1, and gives every child an equal share when they cannot be read.
	internal static IReadOnlyList<double> NormalizeShares(IReadOnlyList<double>? shares, int count)
	{
		if (shares is null || shares.Count != count || shares.Any(static share => !double.IsFinite(share) || share <= 0))
			return [.. Enumerable.Repeat(1.0 / count, count)];

		double sum = shares.Sum();

		return [.. shares.Select(share => share / sum)];
	}
}
