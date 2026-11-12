namespace Nickelony.Toolkit.TreeList;

/// <summary>The rules of a host for what its tree accepts: whether an offer is acceptable and what a drop does.</summary>
/// <typeparam name="TItem">The type of the items of the tree.</typeparam>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <remarks>
/// A tree of one item type accepts the items of a tree of another by reading the payload with <see cref="TreeListDragPayload.TryGetItems{TSource}"/>
/// and doing the work itself, which also covers a copy that remaps ids. The tree refuses a drop on a dragged item or below it before it asks.
/// </remarks>
public interface ITreeListDropPolicy<TItem, TKey>
	where TKey : notnull
{
	/// <summary>Decides what a drop at the offered position would do, without changing anything; it runs on every pointer move.</summary>
	/// <param name="offer">The payload, the position and the keys held down.</param>
	/// <remarks>
	/// A policy that cannot answer at once returns <see cref="DropDecision.Defer"/>, and the tree asks it once for the position
	/// instead of on every move.
	/// </remarks>
	DropDecision Decide(DropOffer<TItem, TKey> offer);

	/// <summary>Carries out an accepted drop.</summary>
	/// <param name="offer">The offer that <see cref="Decide"/> accepted.</param>
	/// <param name="decision">The accepted decision.</param>
	/// <param name="cancellationToken">A token that can cancel the drop.</param>
	/// <returns>What the drop did; its new keys are selected in the tree.</returns>
	Task<TransferResult> DropAsync(DropOffer<TItem, TKey> offer, DropDecision decision, CancellationToken cancellationToken);
}
