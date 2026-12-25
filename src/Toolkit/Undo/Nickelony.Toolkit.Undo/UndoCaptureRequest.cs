namespace Nickelony.Toolkit.Undo;

/// <summary>Describes a change whose entry swaps the state before it with the state after it.</summary>
/// <typeparam name="TState">The state that the change replaces, held as a copy that the entry owns.</typeparam>
/// <remarks>
/// <para>
/// <see cref="UndoHistory.BeginCapture"/> reads
/// the state before the change, and <see cref="UndoCaptureHandle{TState}.Commit"/> records one entry. An undo captures
/// the state now, applies the held state and holds the captured one, and a redo does the same, so one entry
/// serves both directions and the redo state is whatever the state was when the undo ran. A change that touches a part
/// captures that part, because every step costs the size of its state.
/// </para>
/// <para>
/// The begin and the end of the capture call the functions on the thread that begins and ends it, because the change comes
/// between the two. A host whose object belongs to another thread makes the whole capture there. Only an undo and a redo
/// of the entry go to the <see cref="Dispatcher"/>.
/// </para>
/// <para>
/// An add or a remove is no swap, because removing an object and adding it again are different operations.
/// Such a change implements <see cref="IUndoEntry"/> or takes <see cref="UndoEntryFactory"/>.
/// </para>
/// </remarks>
public sealed record UndoCaptureRequest<TState>
{
	/// <summary>The text of the change, such as "Raise sectors".</summary>
	public required string Description { get; init; }

	/// <summary>
	/// Who makes the change, which becomes <see cref="IUndoEntry.Author"/> of the entry, or <see langword="null"/>
	/// for the author that has no name.
	/// </summary>
	public string? Author { get; init; }

	/// <summary>
	/// What the state covers, which becomes <see cref="IUndoEntry.Places"/> of the entry and is held while the capture is
	/// open.
	/// </summary>
	public UndoPlaces Places { get; init; } = UndoPlaces.Everything;

	/// <summary>Copies the state of the object as it is now.</summary>
	/// <remarks>
	/// It runs on the thread of the caller when the capture begins and when it ends, and on the thread of the
	/// <see cref="Dispatcher"/> each time the entry swaps.
	/// </remarks>
	public required Func<TState> CaptureState { get; init; }

	/// <summary>Puts a state back into the object.</summary>
	/// <remarks>
	/// The object holds the state when the call returns, so an <c>async</c> lambda is refused. A change that has to wait takes
	/// the asynchronous delegates of <see cref="UndoEntryFactory"/>.
	/// </remarks>
	public required Action<TState> ApplyState { get; init; }

	/// <summary>
	/// Tells whether the held state still fits the object, or <see langword="null"/> when every state does.
	/// </summary>
	/// <remarks>
	/// The question is often whether the state fits the object as it is now, as it does for the geometry of a room
	/// whose size changed. The check receives the state that the next undo or redo would apply.
	/// </remarks>
	public Func<TState, UndoReadiness>? CheckState { get; init; }

	/// <summary>
	/// The key for merging the entry with the entry before it, or <see langword="null"/> to never merge;
	/// two entries merge when their keys are equal and the places of the older one cover those of the newer one.
	/// </summary>
	/// <remarks>
	/// The older entry keeps its held state and the newer one is discarded, so a drag that records a capture
	/// for each move is one step, and the state to return to is the state before the drag. A capture never merges into an
	/// entry that was recorded while it was open, because the older state is then its own. The key is new for each gesture,
	/// because one that names only the changed object makes one step of two drags.
	/// </remarks>
	public object? MergeKey { get; init; }

	/// <summary>
	/// The comparer that decides whether the state after the change equals
	/// the state before it, or <see langword="null"/> for the default equality of the type.
	/// </summary>
	/// <remarks>
	/// An unchanged state records nothing, so a drag that ends where it started leaves no entry.
	/// <see cref="UndoCaptureHandle{TState}.Commit"/> names the exception. A type that compares its objects by
	/// reference, such as an array, needs a comparer, because two copies of it never equal each other.
	/// </remarks>
	public IEqualityComparer<TState>? Comparer { get; init; }

	/// <summary>
	/// The group that the entry joins, or <see langword="null"/> for the ambient group of the calling flow.
	/// </summary>
	/// <remarks>
	/// A recorder in a flow that the ambient group does not reach, such as a timer that started
	/// before the group opened, names the group here.
	/// </remarks>
	public UndoGroup? Group { get; init; }

	/// <summary>
	/// The dispatcher that runs an undo and a redo of the entry on the thread of the object, or <see langword="null"/>
	/// to use the one of the history.
	/// </summary>
	/// <remarks>The begin and the end of the capture do not use it, because they run where the host makes the
	/// change.</remarks>
	public IUiDispatcher? Dispatcher { get; init; }

	/// <summary>
	/// Estimates the bytes that a held state occupies, or <see langword="null"/> for an entry that counts nothing.
	/// </summary>
	public Func<TState, long>? EstimateBytes { get; init; }
}
