namespace Nickelony.Toolkit.Undo;

/// <summary>One finished change that a history can undo and do again.</summary>
/// <remarks>
/// <para>
/// An entry is reusable: the same object undoes, redoes and undoes again. The history disposes an entry that implements
/// <see cref="IDisposable"/> when the entry leaves it without a further run. An entry leaves when it is beyond a limit,
/// cleared by a barrier or by a later record, undone with no redo, dropped by the host or after a failure or an obsolete
/// answer, dropped with a step that was made over it and stays in the document, absorbed by a merge, or left behind by
/// the removal of its history.
/// </para>
/// <para>
/// An entry that throws <see cref="UndoRefusedException"/> before its first change leaves the history as it was, unless
/// it says that it is obsolete, and so does one that throws <see cref="OperationCanceledException"/> there because the
/// token of the call was canceled. The entries of its step that ran before it run in the other direction then, each
/// after its check. Any other exception ends the run as a failure with a barrier, because the entry may have changed
/// part of the state, unless entries ran before it and <see cref="ChecksContent"/> lets its check say that nothing
/// changed. A cancellation that the caller did not ask for is one of them, such as the end of a time limit that the
/// entry has itself, so an entry that gives up before its first change refuses.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an entry that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IUndoEntry
{
	/// <summary>The text of the change, such as "Rename symbol", which a host shows as "Undo Rename symbol".</summary>
	/// <remarks>
	/// The history reads it at the record, and again after the entry took in a newer one or was amended, so an entry
	/// can say "Move 3 objects" once it stands for more. An answer that changes at another time reaches no step.
	/// </remarks>
	string Description { get; }

	/// <summary>
	/// Who made the change, such as a person, a script or an AI agent, or <see langword="null"/> for the author that has no
	/// name.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Authors let several of them work in one history: <see cref="UndoHistory.ForAuthor"/> undoes and redoes the steps of
	/// one and leaves those of the others alone. A host with one author leaves every author <see langword="null"/>.
	/// </para>
	/// <para>
	/// The value is a name that the host chooses and that the history compares as an ordinal string. Two who share a name
	/// are one author, and one of them can take back the work of the other, so each needs a name of their own. It is a plain
	/// string, so a log or a message carries it as it is.
	/// </para>
	/// <para>
	/// The history reads it once, at the record. An empty or whitespace-only author counts as none there, because a record is
	/// never refused, while every call that takes an author throws for one. A group step takes the author that
	/// <see cref="UndoTracker.BeginGroup"/> gave, and the authors of its children are not read. Two entries of different
	/// authors never merge.
	/// </para>
	/// </remarks>
	string? Author => null;

	/// <summary>What the change touched, which tells the history the steps that depend on each other.</summary>
	/// <remarks>
	/// <para>
	/// The places are a promise: the undo, the redo and the checks read and write only what they name. Two steps whose
	/// places do not overlap run in either order, so an author undoes one under a later step of another. A place that is
	/// missing here damages the document without a word, and the default,
	/// <see cref="UndoPlaces.Everything"/>, only refuses an undo that would have been safe.
	/// </para>
	/// <para>
	/// The history reads them once, at the record. State that is computed again from the places does not count.
	/// </para>
	/// </remarks>
	UndoPlaces Places => UndoPlaces.Everything;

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
	/// that its undo deletes. The undo of such an entry drops it, together with the undone steps that lie over it, because
	/// they were made for a state that nothing brings back.
	/// </remarks>
	bool CanRedo => true;

	/// <summary>
	/// Whether the two checks compare what the places hold with what the entry left and found there, so they refuse a run that
	/// would write over a change that no step describes.
	/// </summary>
	/// <remarks>
	/// <see cref="UndoHistory.ClearOwnEntries"/> and an entry that answers <see cref="UndoReadiness.Obsolete"/> to its
	/// undo leave such a change behind, and a redo that finds an entry obsolete leaves its change out. A step next to
	/// it stays only when its entries say <see langword="true"/> here, and leaves the history otherwise. A run asks
	/// such an entry again when it threw after others ran or when one before it was obsolete only as it ran. The run
	/// stops instead of calling it when a change came over it since its check. The history reads the value once, at the
	/// record.
	/// </remarks>
	bool ChecksContent => false;

	/// <summary>
	/// The number of bytes the entry holds, which <see cref="UndoHistoryOptions.MaxEstimatedBytes"/> counts. A negative
	/// number counts as nothing.
	/// </summary>
	long EstimatedBytes => 0;

	/// <summary>Tells whether <see cref="UndoAsync"/> can run now.</summary>
	/// <remarks>
	/// A check changes nothing, so one that throws loses no step: the exception is reported and counts as
	/// <see cref="UndoReadiness.Blocked"/> with its message.
	/// </remarks>
	/// <param name="cancellationToken">A token that can cancel the check.</param>
	ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(UndoReadiness.Ready);

	/// <summary>
	/// Tells whether <see cref="RedoAsync"/> can run now. An exception counts as in <see cref="CheckUndoAsync"/>.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the check.</param>
	ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => new(UndoReadiness.Ready);

	/// <summary>Reverts the change.</summary>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	ValueTask UndoAsync(CancellationToken cancellationToken);

	/// <summary>Does the change again after it was undone.</summary>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	ValueTask RedoAsync(CancellationToken cancellationToken);

	/// <summary>
	/// Lets the newest entry of an author absorb the entry that the author recorded after it, so a slider drag is one step.
	/// </summary>
	/// <param name="newer">The entry recorded next.</param>
	/// <returns>
	/// <see langword="true"/> when this entry now stands
	/// for both and <paramref name="newer"/> is disposed; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The history calls it on the thread of the record and in the execution context that the tracker was made in, so
	/// it reads no <see cref="AsyncLocal{T}"/> of the recorder. The history keeps both entries and their places until
	/// the answer, so an undo there is refused meanwhile, and an exception is reported and counts as
	/// <see langword="false"/>. Only a plain entry merges: a group never merges into or from another entry, and nothing
	/// merges across an undo or a redo of a step of the author, a barrier or a save. Steps of other authors between the
	/// two do not matter when they changed other places than both entries. The step then holds the places of both.
	/// </remarks>
	bool TryMerge(IUndoEntry newer) => false;
}
