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

	/// <summary>Whether the group was disposed, after which it collects nothing.</summary>
	public bool IsClosed => Root._isClosed;

	internal UndoTracker Tracker { get; }

	/// <summary>Whether the run of an entry opened the group, which then adds no step of its own.</summary>
	internal bool IsBoundToRun { get; }

	internal UndoGroup Root => _outer?.Root ?? this;

	/// <summary>
	/// The entries that the group collected, each with the histories it touches: one for a plain entry,
	/// several for a spanning one.
	/// </summary>
	internal List<(UndoHistory[] Histories, IUndoEntry Entry)> Children { get; } = [];

	/// <summary>Commits the group as one step of every history that its entries touch.</summary>
	/// <remarks>
	/// The disposal of a handle that a nested <see cref="UndoTracker.BeginGroup(string)"/> returned does nothing.
	/// </remarks>
	public void Dispose()
	{
		if (_outer is null)
			Tracker.CloseGroup(this);
	}

	internal void MarkClosed() => _isClosed = true;

	internal UndoGroup Join() => new(this);
}
