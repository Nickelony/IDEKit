namespace Nickelony.Toolkit.TreeList;

/// <summary>The rules of a host for what its tree lets the user drag out.</summary>
/// <typeparam name="TItem">The type of the items of the tree.</typeparam>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
public interface ITreeListDragSourcePolicy<TItem, TKey>
	where TKey : notnull
{
	/// <summary>
	/// The host's name for the kind of items the tree holds, such as <c>"files"</c>; a target tree reads it to decide what it accepts.
	/// </summary>
	string SourceKind { get; }

	/// <summary>Gets the effects a target may apply to the items; a read-only tree offers <see cref="TransferEffects.Copy"/> only.</summary>
	/// <param name="items">The items to drag.</param>
	TransferEffects GetAllowedEffects(IReadOnlyList<TItem> items);

	/// <summary>Gets the text of the drag preview.</summary>
	/// <param name="items">The items to drag.</param>
	/// <returns>The text, or <see langword="null"/> for the label of the first item, followed by the count when there are several.</returns>
	string? GetDragLabel(IReadOnlyList<TItem> items);

	/// <summary>Gets the paths of the files the items stand for, so a drop outside the application receives them.</summary>
	/// <param name="items">The items to drag.</param>
	/// <returns>The paths; empty for items that are no files.</returns>
	IReadOnlyList<string> GetFilePaths(IReadOnlyList<TItem> items);

	/// <summary>
	/// Learns how a drag ended; for a target in this process it is the real result, possibly long after the operating system ended the drag.
	/// </summary>
	/// <param name="session">The session of the drag.</param>
	/// <param name="result">
	/// What the drop did. For a target in another application <see cref="TransferResult.IsReported"/> is <see langword="true"/>, only the effect
	/// the system reported is known, and a source deletes nothing because of a reported move.
	/// </param>
	void HandleDragCompleted(TreeListDragSession session, TransferResult result);
}
