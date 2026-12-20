namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Collects the entries that one user action records, so the history undoes and redoes them as one step.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="UndoTracker.BeginGroup(string)"/> opens a group for the async flow of the caller,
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
/// A save recorded while the group held entries of a history wrote those entries to the file, at a state that no
/// revision names. The commit of the group and a revert that ran its entries forget the saved point of that history,
/// so <see cref="UndoHistory.IsDirty"/> reads <see langword="true"/> until the next save.
/// </para>
/// </remarks>
public sealed class UndoGroup : IDisposable
{
	private readonly UndoGroup? _outer;

	private volatile bool _isClosed;

	internal UndoGroup(UndoTracker tracker, string description, string? author, bool isBoundToRun)
	{
		Tracker = tracker;
		Description = description;
		Author = author;
		IsBoundToRun = isBoundToRun;
	}

	private UndoGroup(UndoGroup outer)
	{
		_outer = outer;

		Tracker = outer.Tracker;
		Description = outer.Description;
		Author = outer.Author;
	}

	/// <summary>
	/// The name of the step, which the outermost <see cref="UndoTracker.BeginGroup(string)"/> call gave.
	/// </summary>
	public string Description { get; }

	/// <summary>
	/// The actor that makes the step, which the outermost <see cref="UndoTracker.BeginGroup(string, string)"/> call
	/// gave, or <see langword="null"/> when the host does not track authors.
	/// </summary>
	public string? Author { get; }

	/// <summary>Whether the group was disposed or reverted, after which it collects nothing.</summary>
	public bool IsClosed => Root._isClosed;

	/// <summary>
	/// Whether a nested <see cref="UndoTracker.BeginGroup(string)"/> returned the handle, which joined a group that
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

	/// <summary>
	/// The entries that the group collected, each with the histories it touches: one for a plain entry,
	/// several for a spanning one.
	/// </summary>
	internal List<(UndoHistory[] Histories, IUndoEntry Entry)> Children { get; } = [];

	/// <summary>
	/// The revision of each history when the group first collected an entry for it, which a revert compares with the
	/// revision of the history, so it never undoes over a step that another flow committed meanwhile.
	/// </summary>
	internal Dictionary<UndoHistory, long> StartRevisions { get; } = [];

	/// <summary>
	/// The histories that recorded a save while the group held entries of them, so the file holds those entries and no
	/// revision names its state once the group commits or reverts.
	/// </summary>
	internal HashSet<UndoHistory> SavedWhileCollecting { get; } = [];

	/// <summary>
	/// Why a barrier or a clear dropped an entry that the group collected, such as "a history was cleared", or
	/// <see langword="null"/> while the group holds every entry it collected.
	/// </summary>
	/// <remarks>
	/// The document keeps what a dropped entry did, so a revert that finds this set and runs the entries answers
	/// <see cref="UndoOutcome.Incomplete"/>, and a refusal says so in its message. The first cause stays.
	/// </remarks>
	internal string? DropCause { get; set; }

	/// <summary>Commits the group as one step of every history that its entries touch.</summary>
	/// <remarks>
	/// The disposal of a handle that a nested <see cref="UndoTracker.BeginGroup(string)"/> returned does nothing.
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
	/// <see cref="UndoOutcome.Applied"/> means every entry ran its undo and was disposed, and no history changed
	/// its lists. <see cref="UndoOutcome.NothingToApply"/> means the group collected no entry.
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
	/// or a redo opened the group, the call came from inside a run that holds a history of the group, or another
	/// flow changed a history of the group after the group collected its first entry there, or has a change of it
	/// waiting for a run to end, such as a step of the user that an undo of the group would overwrite.
	/// <see cref="UndoOutcome.Canceled"/> means the token was canceled before any entry ran. In both cases nothing was
	/// taken back, and the group commits what it holds as its disposal would, so a barrier or a clear that lands before
	/// the commit still drops entries. When a barrier or a clear dropped entries before the call returned, the message
	/// adds that some or all of the group stays with no step to undo.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="UndoOutcome.Failed"/> means a check or an entry threw, so the entries are dropped and every history
	/// they touch gets a barrier, as a failed undo leaves it.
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

	/// <summary>
	/// Creates the result of a revert that a barrier or a clear kept from taking back every change of the group.
	/// </summary>
	/// <param name="anyTakenBack">Whether the revert took back the entries that remained.</param>
	internal UndoResult Incomplete(bool anyTakenBack)
	{
		string message = anyTakenBack
			? $"Part of \"{Description}\" could not be taken back, because {DropCause}, so the document still holds that part. "
				+ "The rest was taken back."
			: $"\"{Description}\" could not be taken back, because {DropCause}, so the document still holds its changes.";

		return new UndoResult(UndoOutcome.Incomplete, Description, message) { Author = Author };
	}

	internal UndoGroup Join() => new(this);
}
