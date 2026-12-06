namespace Nickelony.Toolkit.DragAndDrop.Tests;

/// <summary>
/// A layout of items in a flat order whose answers a test sets, and which records the expansions the coordinator
/// asked for.
/// </summary>
internal sealed class RecordingLayout : IDropTargetLayout
{
	/// <summary>The keys of the items in their order.</summary>
	public List<object> Keys { get; } = [];

	/// <summary>
	/// The number of positions an item and its descendants fill, by key; an item with no entry fills one.
	/// </summary>
	public Dictionary<object, int> SubtreeCounts { get; } = [];

	/// <summary>The items that expand when hovered, by key.</summary>
	public HashSet<object> Expandable { get; } = [];

	/// <summary>The keys that lie below a dragged item, whatever the dragged keys are.</summary>
	public HashSet<object> InsideDragged { get; } = [];

	public List<object> Expanded { get; } = [];

	public int IndexOf(object key) => Keys.IndexOf(key);

	public int GetSubtreeCount(int index) => index < 0 || index >= Keys.Count ? 0 : SubtreeCounts.GetValueOrDefault(Keys[index], 1);

	public bool IsInsideDragged(object key, IReadOnlyList<object> draggedKeys) => InsideDragged.Contains(key) || draggedKeys.Contains(key);

	public DropItemDescriptor? GetDescriptor(int index)
	{
		if (index < 0 || index >= Keys.Count)
			return null;

		object key = Keys[index];

		return new DropItemDescriptor(key, Depth: 0, IsContainer: Expandable.Contains(key), IsExpanded: false)
		{
			IsExpandable = Expandable.Contains(key),
		};
	}

	/// <summary>The token of each <see cref="ExpandAsync"/> call.</summary>
	public List<CancellationToken> ExpandTokens { get; } = [];

	public Task ExpandAsync(object key, CancellationToken cancellationToken)
	{
		Expanded.Add(key);
		ExpandTokens.Add(cancellationToken);

		return Task.CompletedTask;
	}
}
