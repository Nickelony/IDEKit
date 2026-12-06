namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// The rules of a host for what a control accepts: whether a request is acceptable and what a drop does.
/// </summary>
/// <remarks>
/// A target accepts the items of a source of another item type by reading
/// the payload with <see cref="DragPayload.TryGetItems{TSource}"/> and doing the work itself, which also covers a copy
/// that remaps ids. The coordinator refuses a drop on a dragged item or inside one before it asks. Members added
/// after 1.0 arrive as default interface members, so a policy that the host wrote keeps compiling.
/// </remarks>
public interface IDropPolicy
{
	/// <summary>
	/// Decides what a drop at the requested
	/// position would do, without changing anything; it runs on every new position.
	/// </summary>
	/// <param name="request">The payload, the position and the keys held down.</param>
	/// <remarks>
	/// <para>
	/// Runs on the UI thread. <see cref="DropAsync"/> of an earlier drag can still be awaiting while it runs for the next
	/// drag of the same hub.
	/// </para>
	/// <para>
	/// A policy that cannot answer at once returns <see cref="DropDecision.Defer"/>,
	/// and the coordinator asks it once for the position instead of on every move. A resolver,
	/// and every continuation of it, runs inside the drag loop of the system, so it reads and answers and never opens
	/// a window or a dialog.
	/// </para>
	/// </remarks>
	DropDecision Decide(DropRequest request);

	/// <summary>Carries out an accepted drop.</summary>
	/// <param name="request">The request that <see cref="Decide"/> accepted.</param>
	/// <param name="decision">The accepted decision.</param>
	/// <param name="cancellationToken">A token that can cancel the drop.</param>
	/// <returns>
	/// What the drop did; its new keys are selected in the target. A canceled token ends the drop as
	/// <see cref="TransferOutcome.Canceled"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Starts on the UI thread after the drop callback returned, and the coordinator observes its result on the UI thread.
	/// It can still be awaiting while <see cref="Decide"/> runs for the next drag of the same hub.
	/// </para>
	/// <para>
	/// The coordinator also accepts an <see cref="OperationCanceledException"/> from a policy of the host and reports
	/// the drop as <see cref="TransferOutcome.Canceled"/>.
	/// </para>
	/// </remarks>
	Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken);
}
