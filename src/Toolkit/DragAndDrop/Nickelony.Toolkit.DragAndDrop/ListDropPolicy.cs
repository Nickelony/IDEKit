using System.Collections;

namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// The target policy of an items control: it reorders the items of its list and exchanges items with a list
/// of the same runtime type.
/// </summary>
/// <remarks>
/// <para>
/// The policy works on the list that <see cref="DropRequest.TargetList"/> names and keeps no state
/// between two drags, so one instance serves several controls of the same item type. A drop inside one list removes
/// the moved items and inserts them at the index that <see cref="DropIndexOperations"/> gives. A drop from another list
/// of the same runtime type inserts the items, or a clone of each for a copy, and removes a moved item from the origin
/// of the session once it arrived. A list of another type, and a drag from outside the hub, are refused.
/// <see cref="ListDropPolicy{T}"/> exchanges items between lists of different types, and a host policy reads the files
/// or the text of a payload.
/// </para>
/// <para>
/// The policy uses no reflection and changes its lists on the calling thread, which is the UI thread.
/// </para>
/// </remarks>
public sealed class ListDropPolicy : IDropPolicy
{
	private readonly ListDropOptions _options;

	/// <summary>Creates a policy.</summary>
	/// <param name="options">
	/// The hooks that change a list, or <see langword="null"/> to use the calls of <see cref="IList"/>.
	/// </param>
	public ListDropPolicy(ListDropOptions? options = null) => _options = options ?? ListDropOptions.Default;

	/// <inheritdoc/>
	public DropDecision Decide(DropRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Payload);

		if (request.Payload.Session is not { } session || request.TargetList is not { } target)
			return DropDecision.Reject();

		var origin = session.Origin as IList;

		if (!ReferenceEquals(origin, target) && (origin is null || origin.GetType() != target.GetType()))
			return DropDecision.Reject();

		return ListDropKernel.Decide(options: _options, request, target, items: session.Items, origin, originIndexes: session.OriginIndexes);
	}

	/// <inheritdoc/>
	public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Payload);
		ArgumentNullException.ThrowIfNull(decision);

		if (cancellationToken.IsCancellationRequested)
			return Task.FromResult(TransferResult.Canceled());

		if (request.Payload.Session is not { } session || request.TargetList is not { } target)
			return Task.FromResult(TransferResult.Canceled());

		return Task.FromResult(
			ListDropKernel.Drop(
				options: _options,
				request,
				decision,
				target,
				items: session.Items,
				origin: session.Origin as IList,
				originIndexes: session.OriginIndexes
			)
		);
	}

	/// <summary>
	/// Moves items of a list by a delta through the same decision and work as a drop, so a key can reorder a list
	/// as a drag does.
	/// </summary>
	/// <param name="list">The list that holds the items.</param>
	/// <param name="items">The items to move, which the list holds.</param>
	/// <param name="delta">How many places to move them: negative toward the start, positive toward the end.</param>
	/// <param name="cancellationToken">A token that can cancel the move.</param>
	/// <returns>
	/// What the move did. <see cref="TransferOutcome.Canceled"/> says that nothing moved and nothing failed: the items are
	/// at the end that the delta points to, the policy refuses the move, or <paramref name="cancellationToken"/>, the token
	/// of the caller, was canceled before the move started.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="list"/> or <paramref name="items"/> is <see langword="null"/>.
	/// </exception>
	public Task<TransferResult> MoveAsync(IList list, IReadOnlyList<object> items, int delta, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(list);
		ArgumentNullException.ThrowIfNull(items);

		return ListDropKernel.MoveAsync(policy: this, list, items, delta, cancellationToken);
	}
}

/// <summary>
/// The target policy of an items control for lists of different types: it accepts the items of any list
/// that are a <typeparamref name="T"/>.
/// </summary>
/// <typeparam name="T">The type of the items the control accepts.</typeparam>
/// <remarks>
/// The policy behaves as <see cref="ListDropPolicy"/> does, except that it needs no list of the same runtime type:
/// a pair such as a <c>List&lt;Trigger&gt;</c> and an <c>ObservableCollection&lt;Trigger&gt;</c> exchange items,
/// and so do a tree list and a list box whose items are of one type. A source that names no list in the origin
/// of its session inserts the items without removing the originals, which the source does itself.
/// </remarks>
public sealed class ListDropPolicy<T> : IDropPolicy
{
	private readonly ListDropOptions _options;

	/// <summary>Creates a policy.</summary>
	/// <param name="options">
	/// The hooks that change a list, or <see langword="null"/> to use the calls of <see cref="IList"/>.
	/// </param>
	public ListDropPolicy(ListDropOptions? options = null) => _options = options ?? ListDropOptions.Default;

	/// <inheritdoc/>
	public DropDecision Decide(DropRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Payload);

		if (
			request.Payload.Session is not { } session
			|| request.TargetList is not { } target
			|| !request.Payload.TryGetItems(out IReadOnlyList<T> _)
		)
		{
			return DropDecision.Reject();
		}

		return ListDropKernel.Decide(
			options: _options,
			request,
			target,
			items: session.Items,
			origin: session.Origin as IList,
			originIndexes: session.OriginIndexes
		);
	}

	/// <inheritdoc/>
	public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Payload);
		ArgumentNullException.ThrowIfNull(decision);

		if (cancellationToken.IsCancellationRequested)
			return Task.FromResult(TransferResult.Canceled());

		if (request.Payload.Session is not { } session || request.TargetList is not { } target)
			return Task.FromResult(TransferResult.Canceled());

		return Task.FromResult(
			ListDropKernel.Drop(
				options: _options,
				request,
				decision,
				target,
				items: session.Items,
				origin: session.Origin as IList,
				originIndexes: session.OriginIndexes
			)
		);
	}

	/// <summary>
	/// Moves items of a list by a delta through the same decision and work as a drop, so a key can reorder a list
	/// as a drag does.
	/// </summary>
	/// <param name="list">The list that holds the items.</param>
	/// <param name="items">The items to move, which the list holds.</param>
	/// <param name="delta">How many places to move them: negative toward the start, positive toward the end.</param>
	/// <param name="cancellationToken">A token that can cancel the move.</param>
	/// <returns>
	/// What the move did. <see cref="TransferOutcome.Canceled"/> says that nothing moved and nothing failed: the items are
	/// at the end that the delta points to, the policy refuses the move, or <paramref name="cancellationToken"/>, the token
	/// of the caller, was canceled before the move started.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="list"/> or <paramref name="items"/> is <see langword="null"/>.
	/// </exception>
	public Task<TransferResult> MoveAsync(IList list, IReadOnlyList<T> items, int delta, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(list);
		ArgumentNullException.ThrowIfNull(items);

		return ListDropKernel.MoveAsync(policy: this, list, items: [.. items.OfType<object>()], delta, cancellationToken);
	}
}
