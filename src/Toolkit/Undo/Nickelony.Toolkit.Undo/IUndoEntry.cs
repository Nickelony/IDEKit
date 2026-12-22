namespace Nickelony.Toolkit.Undo;

/// <summary>One finished change that a history can undo and do again.</summary>
/// <remarks>
/// <para>
/// An entry is reusable: the same object undoes, redoes and undoes again. The history disposes an entry that implements
/// <see cref="IDisposable"/> when the entry leaves it without a further run. An entry leaves when it is evicted,
/// cleared by a barrier or by a later record, dropped after a failure or an obsolete answer, absorbed by a merge,
/// or left behind by the removal of its history.
/// </para>
/// <para>
/// An entry that throws <see cref="UndoRefusedException"/> or <see cref="OperationCanceledException"/> before its first
/// change leaves the history as it was. Any other exception ends the run as a failure with a barrier, because the entry
/// may have changed part of the state.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an entry that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IUndoEntry
{
	/// <summary>The text of the change, such as "Rename symbol", which a host shows as "Undo Rename symbol".</summary>
	string Description { get; }

	/// <summary>
	/// Which actor made the change, such as the user, a script, an automation or an AI agent, or
	/// <see langword="null"/> when the host does not track authors.
	/// </summary>
	/// <remarks>
	/// <para>
	/// An author lets a host that has several actors editing one history tell their steps apart, so it can show who
	/// made a step or undo only the newest steps of one actor (<see cref="UndoHistory.CountNewestUndoStepsBy"/>).
	/// A host with one actor leaves every author <see langword="null"/>.
	/// </para>
	/// <para>
	/// The value is an id of the actor that the host chooses, such as <c>"user"</c> or <c>"assistant"</c> (examples),
	/// not a person's name. It is a plain string, so a command answer serializes it as it is, and the history
	/// compares two authors as ordinal strings.
	/// </para>
	/// <para>
	/// The step of a plain entry takes this author when it is recorded. A group step takes the author that
	/// <see cref="UndoTracker.BeginGroup(string, string)"/> gave, and the authors of its children are not read. Two
	/// entries of different authors never merge.
	/// </para>
	/// </remarks>
	string? Author => null;

	/// <summary>
	/// The dispatcher of the thread that the entry touches, or <see langword="null"/> to use the one of its history.
	/// </summary>
	/// <remarks>
	/// The history runs the checks, the undo, the redo and the disposal of the entry on this dispatcher.
	/// </remarks>
	IUiDispatcher? Dispatcher => null;

	/// <summary>Whether the entry can be done again after it was undone.</summary>
	/// <remarks>
	/// <see langword="false"/> marks a change that has no way back, such as the creation of an object
	/// that its undo deletes. The undo of such an entry drops it and empties the redo list, because the entries
	/// on that list were made for a state the undo changed.
	/// </remarks>
	bool CanRedo => true;

	/// <summary>
	/// The number of bytes the entry holds, which <see cref="UndoHistoryOptions.MaxEstimatedBytes"/> counts.
	/// </summary>
	long EstimatedBytes => 0;

	/// <summary>Tells whether <see cref="UndoAsync"/> can run now.</summary>
	/// <param name="cancellationToken">A token that can cancel the check.</param>
	ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(UndoReadiness.Ready);

	/// <summary>Tells whether <see cref="RedoAsync"/> can run now.</summary>
	/// <param name="cancellationToken">A token that can cancel the check.</param>
	ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => new(UndoReadiness.Ready);

	/// <summary>Reverts the change.</summary>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	ValueTask UndoAsync(CancellationToken cancellationToken);

	/// <summary>Does the change again after it was undone.</summary>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	ValueTask RedoAsync(CancellationToken cancellationToken);

	/// <summary>
	/// Lets the newest entry of a history absorb the entry that was recorded after it, so a slider drag is one step.
	/// </summary>
	/// <param name="newer">The entry recorded next.</param>
	/// <returns>
	/// <see langword="true"/> when this entry now stands
	/// for both and <paramref name="newer"/> is disposed; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The history calls it under its lock, so it reads its two
	/// entries and calls nothing else. Only a plain entry merges: a group never merges into or from another entry,
	/// and nothing merges across an undo, a redo, a barrier, the saved point or a change of <see cref="Author"/>.
	/// </remarks>
	bool TryMerge(IUndoEntry newer) => false;
}
