namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Collects the entries that one user action records, so the history undoes and redoes them as one step.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="UndoTracker.BeginGroup"/> opens a group for the async flow of the caller,
/// and every entry recorded in that flow joins it. A nested <c>BeginGroup</c> joins the open group and returns a handle
/// whose disposal does nothing, so only the outermost call names the step.
/// </para>
/// <para>
/// Disposal commits the group, whatever happened inside, because the changes that were made are made.
/// A group with no entry adds nothing, and a group with one entry is that entry under the name of the group.
/// A closed group collects nothing: a recorder that arrives after the disposal records an entry of its own.
/// <see cref="RevertAsync"/> undoes what the group collected instead of committing it, so an action that
/// must apply whole or not at all can take back its first changes when a later one fails.
/// </para>
/// <para>
/// An open group holds the places that its entries changed, and those that
/// <see cref="UndoHistory.TryBeginGroup"/> took for it. An undo or a redo there from outside the group is refused until
/// the group closes. A change of others that was recorded there all the same joins the step when the two came in turn,
/// because neither can then be undone without the other.
/// </para>
/// <para>
/// A save recorded while the group held entries of a history wrote those entries to the file. The history has no unsaved
/// changes until the group goes on, and a revert that ran its entries loses the saved point.
/// </para>
/// </remarks>
public sealed class UndoGroup : IDisposable
{
	private readonly UndoGroup? _outer;

	private volatile bool _isClosed;

	internal UndoGroup(UndoTracker tracker, UndoOpenChange content, bool isBoundToRun)
	{
		Tracker = tracker;
		Content = content;
		IsBoundToRun = isBoundToRun;
	}

	private UndoGroup(UndoGroup outer)
		: this(outer.Tracker, outer.Content, outer.IsBoundToRun) => _outer = outer;

	/// <summary>
	/// The name of the step, which the outermost <see cref="UndoTracker.BeginGroup"/> call gave.
	/// </summary>
	public string Description => Content.Description;

	/// <summary>
	/// Who makes the step, which the outermost <see cref="UndoTracker.BeginGroup"/> call gave, or <see langword="null"/> for
	/// the author that has no name.
	/// </summary>
	public string? Author => Content.Author;

	/// <summary>Whether the group was disposed or reverted, after which it collects nothing.</summary>
	public bool IsClosed => Root._isClosed;

	/// <summary>
	/// Whether a nested <see cref="UndoTracker.BeginGroup"/> returned the handle, which joined a group that
	/// an outer call opened.
	/// </summary>
	/// <remarks>
	/// The outer call owns the step, so the disposal of a nested handle does nothing and <see cref="RevertAsync"/>
	/// throws for it.
	/// </remarks>
	public bool IsNested => _outer is not null;

	internal UndoTracker Tracker { get; }

	/// <summary>Whether the run of an entry opened the group, which then adds no step of its own.</summary>
	internal bool IsBoundToRun { get; }

	internal UndoGroup Root => _outer?.Root ?? this;

	/// <summary>What the group collected and the places that it holds.</summary>
	internal UndoOpenChange Content { get; }

	/// <summary>Commits the group as one step of every history that its entries touch.</summary>
	/// <remarks>
	/// The disposal of a handle that a nested <see cref="UndoTracker.BeginGroup"/> returned does nothing.
	/// </remarks>
	public void Dispose()
	{
		if (_outer is null)
			Tracker.CloseGroup(this);
	}

	/// <summary>
	/// Undoes the entries that the group collected, newest first, and closes it without adding a step, so a failed
	/// or tried action leaves the histories as they were.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the revert before any entry runs.</param>
	/// <returns>What the revert did; it never throws for a token that was canceled.</returns>
	/// <exception cref="InvalidOperationException">The handle is nested, or the group is closed.</exception>
	/// <remarks>
	/// <para>The group is closed when the call returns, whatever the outcome, and a later disposal does nothing:</para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// <see cref="UndoOutcome.Applied"/> means every entry ran its undo and was disposed. The histories keep their
	/// steps, except the undone ones that were made over a change of the group.
	/// <see cref="UndoOutcome.NothingToApply"/> means the group collected no entry.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="UndoOutcome.Incomplete"/> means a barrier, such as a failed undo of another flow, or a clear dropped
	/// some or all of the entries before the revert held their histories, and the revert ran the rest. The document
	/// still holds what the dropped entries did, which the message says. A drop followed by a refusal or a failure
	/// answers <see cref="UndoOutcome.Refused"/> or <see cref="UndoOutcome.Failed"/> instead.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="UndoOutcome.Refused"/> means no entry ran, because a check answered blocked or obsolete, an undo
	/// or a redo opened the group, the call came from inside a run that holds a history of the group, or another flow
	/// changed a place of the group after the group did, such as a step of the user that an undo of the group would
	/// overwrite. A change that holds such a place or waits there for a run to end refuses the revert too, and
	/// <see cref="UndoResult.BlockingStep"/> names a step or a change in progress that is in the way.
	/// <see cref="UndoOutcome.Canceled"/> means the token was canceled before any entry ran. In both cases nothing was
	/// taken back, and the group commits what it holds as its disposal would, so a barrier or a clear that lands before
	/// the commit still drops entries. When a barrier or a clear dropped entries before the call returned, the message
	/// adds that some or all of the group stays with no step to undo.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="UndoOutcome.Failed"/> means a check or an entry threw, so the entries are dropped and every history
	/// they touch gets a barrier at their places, as a failed undo leaves it.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// The revert holds the histories while it runs, as an undo does, and raises no
	/// <see cref="UndoTracker.RunCompleted"/>, because no step of a history moved.
	/// </para>
	/// </remarks>
	public ValueTask<UndoResult> RevertAsync(CancellationToken cancellationToken = default)
	{
		if (_outer is not null)
			throw new InvalidOperationException($"The handle joined the group '{Description}' that an outer call opened, so only that call can revert it.");

		return Tracker.RevertGroupAsync(this, cancellationToken);
	}

	internal void MarkClosed() => _isClosed = true;

	/// <summary>Creates the result of a revert that found no entry in the group.</summary>
	internal UndoResult Empty()
	{
		// What a playback records belongs to the running entry, so the group of a run takes back nothing of its own.
		if (IsBoundToRun)
			return new UndoResult(UndoOutcome.Refused, Description, "The group opened inside an undo or a redo, whose entry owns what it recorded.");

		return Content.DropCause is null
			? new UndoResult(UndoOutcome.NothingToApply, Description, "The group collected no entry.")
			: Incomplete(anyTakenBack: false);
	}

	/// <summary>
	/// Creates the result of a revert that a barrier or a clear kept from taking back every change of the group.
	/// </summary>
	/// <param name="anyTakenBack">Whether the revert took back the entries that remained.</param>
	internal UndoResult Incomplete(bool anyTakenBack)
	{
		string message = anyTakenBack
			? $"Part of \"{Description}\" could not be taken back, because {Content.DropCause}, so the document still holds that part. "
				+ "The rest was taken back."
			: $"\"{Description}\" could not be taken back, because {Content.DropCause}, so the document still holds its changes.";

		return new UndoResult(UndoOutcome.Incomplete, Description, message);
	}

	internal UndoGroup Join() => new(this);
}
