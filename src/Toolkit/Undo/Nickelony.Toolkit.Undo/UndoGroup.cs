namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Collects the entries that one user action records, so the history undoes and redoes them as one step.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="UndoTracker.BeginGroup"/> opens a group for the async flow of the caller,
/// and every entry recorded in that flow joins it. A nested <c>BeginGroup</c> joins the open group, so only the outermost
/// call names the step. When the outer group ends first, the nested one goes on as a group of its own.
/// </para>
/// <para>
/// A call that names another author than the open group joins nothing. It opens a group of that author, and the flow is
/// back in the outer group once the inner one ended.
/// </para>
/// <para>
/// Disposal commits the group, whatever happened inside, because the changes that were made are made.
/// A group with no entry adds nothing, and a group with one entry is that entry under the name of the group.
/// A closed group collects nothing: a recorder that arrives after the disposal records into the group that the closed one
/// had joined, as long as that one is open, and otherwise an entry of its own.
/// <see cref="RevertAsync"/> undoes what the group collected instead of committing it, so an action that
/// must apply whole or not at all can take back its first changes when a later one fails.
/// </para>
/// <para>
/// An open group holds the places that its entries changed, and those that <see cref="UndoHistory.TryBeginGroup"/> or
/// <see cref="UndoHistory.BeginGroupAsync"/> took for it. An undo or a redo there from outside the group is refused
/// until the group closes. A change of others that was recorded there all the same joins the step when the two came in
/// turn, because neither can then be undone without the other.
/// </para>
/// <para>
/// A save recorded while the group held entries of a history wrote those entries to the file. The history has no unsaved
/// changes until the group goes on, and a revert that ran its entries loses the saved point.
/// </para>
/// </remarks>
public sealed class UndoGroup : IDisposable
{
	private readonly UndoGroup? _outer;
	private readonly UndoRun? _run;

	private volatile bool _isPending;
	private volatile bool _isClosed;

	/// <param name="tracker">The tracker that opens the group.</param>
	/// <param name="content">What the group collects and holds itself.</param>
	/// <param name="outer">The open group that this one joins, or <see langword="null"/> for none.</param>
	/// <param name="run">The run whose entry opens the group, or <see langword="null"/> outside a run.</param>
	internal UndoGroup(UndoTracker tracker, UndoOpenChange content, UndoGroup? outer, UndoRun? run)
	{
		_outer = outer;
		_run = run;

		Tracker = tracker;
		Content = content;
	}

	/// <summary>
	/// The name of the step that the entries go to, which the outermost open <see cref="UndoTracker.BeginGroup"/> call
	/// gave.
	/// </summary>
	public string Description => (FindCollector() ?? this).Content.Description;

	/// <summary>
	/// Who makes the step, or <see langword="null"/> for the author that has no name.
	/// </summary>
	public string? Author => Content.Author;

	/// <summary>Whether the group was disposed or reverted, after which it collects nothing.</summary>
	public bool IsClosed => _isClosed;

	/// <summary>
	/// Whether the group joined one that an outer call of the same author opened.
	/// </summary>
	/// <remarks>
	/// What the nested group records goes to the step of the outer one while that is open, so <see cref="RevertAsync"/>
	/// throws for a nested group.
	/// </remarks>
	public bool IsNested => _outer is not null;

	internal UndoTracker Tracker { get; }

	/// <summary>What the group collects once no outer group does, and the places that it took.</summary>
	internal UndoOpenChange Content { get; }

	/// <summary>Whether the group has its places and has not ended.</summary>
	internal bool IsOpen => !_isPending && !_isClosed;

	/// <summary>
	/// The run whose entry opened the group and that still lasts, so what the group collects adds no step.
	/// </summary>
	internal UndoRun? ActiveRun => _run is { IsEnded: false } ? _run : null;

	/// <summary>Commits the group as one step of every history that its entries touch.</summary>
	/// <remarks>
	/// The disposal of a nested group leaves the step to the outer one and frees the places that it took itself. One whose
	/// outer group ended before commits what it collected since.
	/// </remarks>
	public void Dispose() => Tracker.CloseGroup(this);

	/// <summary>
	/// Makes the group the one that the calling flow records into, until the returned handle is disposed.
	/// </summary>
	/// <returns>The handle, which leaves the group open.</returns>
	/// <remarks>
	/// <para>
	/// The flow that opened the group is in it already. A flow that the group does not reach enters it: the caller of
	/// an <c>async</c> method that opened the group and returned it, a handler of an event, and work that was queued
	/// before. Once the group ended, the flow is in the outer group that it had joined while that one is open, and
	/// otherwise where it was before.
	/// </para>
	/// <para>
	/// The disposal of the handle takes the flow out of the group, whatever the flow opened, ended or left open since. It
	/// also leaves the groups that it opened inside and that joined this one, because what they collect goes to this one.
	/// Such a group stays open until its own end, and a call that names it still records into it. A group inside that is a
	/// step of its own, as one of another author is, stays the group of the flow. Work that the flow started meanwhile
	/// stays in the groups that it began in, as it does with <see cref="UndoTracker.BeginGroup"/>, and a disposal in a flow
	/// that never came from this call does nothing.
	/// </para>
	/// </remarks>
	public IDisposable Enter() => Tracker.EnterGroup(this);

	/// <summary>
	/// Undoes the entries that the group collected, newest first, and closes it without adding a step, so a failed
	/// or tried action leaves the histories as they were.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the revert before any entry runs.</param>
	/// <returns>What the revert did; it never throws for a token that was canceled.</returns>
	/// <exception cref="InvalidOperationException">The group is nested or closed.</exception>
	/// <remarks>
	/// <para>The group is closed when the call returns, whatever the outcome, and a later disposal does nothing:</para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// <see cref="UndoOutcome.Applied"/> means every entry ran its undo and was disposed, and the document holds nothing of
	/// the group. The histories keep their steps, except the undone ones that were made over a change of the group.
	/// <see cref="UndoOutcome.NothingToApply"/> means nothing was recorded in the group.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="UndoOutcome.Incomplete"/> means a part of the group left it for good, of which the message says why, and
	/// the revert ran the entries that remained. A barrier, such as a failed undo of another flow, or a clear dropped
	/// an entry. A step over an entry left for good, by <see cref="UndoHistory.Discard"/> or beyond a limit, or a run of
	/// another flow wrote over the place. A capture could not be recorded, the flow of the group recorded a barrier itself, or
	/// an entry answered that it is obsolete. When the revert is then refused or fails, it answers
	/// <see cref="UndoOutcome.Refused"/> or <see cref="UndoOutcome.Failed"/> instead.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="UndoOutcome.Refused"/> means no entry ran, because a check answered blocked, every entry is obsolete, an undo
	/// or a redo opened the group, the call came from inside a run that holds a history of the group, or another flow
	/// changed a place of the group after the group did, such as a step of the user that an undo of the group would
	/// overwrite. A change in progress that holds such a place refuses the revert too, except a group around the call
	/// that did not change the place since. <see cref="UndoResult.BlockingStep"/> names what is in the way,
	/// and the message says so in words. <see cref="UndoOutcome.Canceled"/> means the token was canceled before any entry
	/// ran. In both cases nothing was taken back, and the group commits what it holds as its disposal would, except entries
	/// that are all obsolete, which make no step. A barrier or a clear that lands before the commit still drops entries. When
	/// one of them dropped entries before the call returned, the message adds that some or all of the group stays with no step
	/// to undo.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="UndoOutcome.Failed"/> means an entry threw, so the entries are dropped and every history
	/// they touch gets a barrier at their places, as a failed undo leaves it.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// The revert holds the histories while it runs, as an undo does, and raises no
	/// <see cref="UndoTracker.RunCompleted"/>, because no step of a history moved.
	/// </para>
	/// <para>
	/// A capture belongs to the group once it ended. One that is still open at the call makes a step of its own later, so a
	/// host ends its captures first.
	/// </para>
	/// </remarks>
	public ValueTask<UndoResult> RevertAsync(CancellationToken cancellationToken = default)
	{
		if (_outer is not null)
			throw new InvalidOperationException($"The group joined '{_outer.Description}', which an outer call opened, so only that call can revert it.");

		return new UndoGroupRevertRunner(Tracker, this).RevertAsync(cancellationToken);
	}

	internal void MarkPending() => _isPending = true;

	internal void MarkOpen() => _isPending = false;

	internal void MarkClosed() => _isClosed = true;

	/// <summary>
	/// Finds the group that collects what is recorded into this one: the outermost open one of those that it joined, or
	/// itself.
	/// </summary>
	/// <returns>The group, or <see langword="null"/> when all of them ended.</returns>
	internal UndoGroup? FindCollector() => Chain().LastOrDefault(group => group.IsOpen);

	/// <summary>
	/// Finds the group that a flow in this one works in: itself, or else the innermost open one of those that it joined.
	/// </summary>
	/// <returns>The group, or <see langword="null"/> when all of them ended.</returns>
	internal UndoGroup? FindOpen() => Chain().FirstOrDefault(group => group.IsOpen);

	/// <summary>
	/// Whether the group and another one are the same or joined the same one, so what they collect can go to one step.
	/// </summary>
	internal bool IsJoinedWith(UndoGroup other) => Chain().Intersect(other.Chain()).Any();

	/// <summary>What the group and the ones that it joined hold, as far as they are open.</summary>
	internal UndoOpenChange[] OpenContents() => [.. Chain().Where(group => group.IsOpen).Select(group => group.Content)];

	private IEnumerable<UndoGroup> Chain()
	{
		for (UndoGroup? group = this; group is not null; group = group._outer)
			yield return group;
	}
}
