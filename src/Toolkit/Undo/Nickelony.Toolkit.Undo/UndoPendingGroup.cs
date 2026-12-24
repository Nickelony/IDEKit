namespace Nickelony.Toolkit.Undo;

/// <summary>A group that waits until the places are free that it was asked to take.</summary>
/// <param name="group">The group, which opens with the grant.</param>
/// <param name="list">The history that the places count for.</param>
/// <param name="places">The places.</param>
/// <param name="caller">What the waiting flow has open itself.</param>
/// <param name="cancellationToken">A token that ends the wait.</param>
/// <remarks>
/// The caller of its members holds the lock of the tracker, except the one that awaits <see cref="Opened"/>, which goes on
/// through <see cref="UndoHostCalls.LeaveLockAsync{TResult}"/>.
/// </remarks>
internal sealed class UndoPendingGroup(
	UndoGroup group,
	UndoStepList list,
	UndoPlaces places,
	UndoCallContext caller,
	CancellationToken cancellationToken
)
{
	private readonly TaskCompletionSource<UndoGroup> _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

	internal UndoOpenChange Content => group.Content;

	internal UndoStepList List => list;

	internal UndoPlaces Places => places;

	internal UndoCallContext Caller => caller;

	internal CancellationToken CancellationToken => cancellationToken;

	internal Task<UndoGroup> Opened => _opened.Task;

	internal void Grant()
	{
		group.MarkOpen();
		_opened.SetResult(group);
	}

	internal void Cancel()
	{
		group.MarkClosed();
		_opened.SetCanceled(cancellationToken);
	}
}
