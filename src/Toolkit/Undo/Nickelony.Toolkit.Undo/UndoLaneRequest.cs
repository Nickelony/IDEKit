namespace Nickelony.Toolkit.Undo;

/// <summary>One call that wants to hold histories, from the moment of the call until it holds them.</summary>
/// <param name="run">The run that will hold the histories.</param>
/// <param name="first">The histories that the call names itself.</param>
/// <param name="findAll">
/// Finds the histories of what the call would run now, once the ones that it names are free, or <see langword="null"/> when
/// it needs no others.
/// </param>
/// <param name="begin">
/// What happens in the same moment in which the run gets the histories, or <see langword="null"/> for nothing.
/// </param>
/// <param name="cancellationToken">A token that can cancel the call until the run holds the histories.</param>
/// <remarks>
/// The caller of its members holds the lock of the tracker, except the one that awaits <see cref="Answered"/>, which goes on
/// through <see cref="UndoHostCalls.LeaveLockAsync{TResult}"/>.
/// </remarks>
internal sealed class UndoLaneRequest(
	UndoRun run,
	IReadOnlyList<UndoHistory> first,
	Func<IReadOnlyList<UndoHistory>>? findAll,
	Action? begin,
	CancellationToken cancellationToken
)
{
	private readonly TaskCompletionSource<string?> _answered = new(TaskCreationOptions.RunContinuationsAsynchronously);

	// What the call waits for, which can be more once the histories that it names are free.
	private IReadOnlyList<UndoHistory> _wanted = [];

	/// <summary>
	/// Why the call may not wait for its histories, or <see langword="null"/> once the run holds them.
	/// </summary>
	internal Task<string?> Answered => _answered.Task;

	internal CancellationToken CancellationToken => cancellationToken;

	/// <summary>
	/// Gives the run its histories when they are free, or ends the call when it may not wait for them or was canceled.
	/// </summary>
	/// <param name="passed">The calls that came before this one and still wait.</param>
	/// <returns>Whether the call has its answer; <see langword="false"/> when it goes on waiting.</returns>
	internal bool TryAnswer(IReadOnlyList<UndoLaneRequest> passed)
	{
		_wanted = first;

		if (IsFree(passed) && findAll is not null)
			_wanted = findAll();

		// A call that can never go on is told so, whatever became of its token. One that needs no history has nothing to wait for and
		// answers as it is.
		if (run.WouldWaitForItself(_wanted))
			_answered.SetResult(UndoRun.ReentryMessage);
		else if (first.Count > 0 && cancellationToken.IsCancellationRequested)
			_answered.SetCanceled(cancellationToken);
		else if (IsFree(passed))
		{
			run.Hold(_wanted);
			begin?.Invoke();

			_answered.SetResult(null);
		}
		else if (!run.MayWaitFor(_wanted.Where(history => history.Holder is not null)))
			_answered.SetResult(UndoRun.BusyMessage);

		return _answered.Task.IsCompleted;
	}

	/// <summary>Whether no run holds one of the histories, and no call waits for one that this call has to let pass.</summary>
	private bool IsFree(IReadOnlyList<UndoLaneRequest> passed) =>
		_wanted.All(history => history.Holder is null && !passed.Any(other => other._wanted.Contains(history) && IsBehind(other)));

	/// <summary>
	/// Whether the call keeps its place behind an earlier one, as every call does that comes from no run.
	/// </summary>
	/// <remarks>
	/// The earlier call can wait for the run that this one comes from, which waits for this one. So a call from inside a run
	/// passes all calls that wait, except those of the same run.
	/// </remarks>
	private bool IsBehind(UndoLaneRequest earlier) => run.Outer is null || run.Outer == earlier.Run.Outer;

	private UndoRun Run => run;
}
