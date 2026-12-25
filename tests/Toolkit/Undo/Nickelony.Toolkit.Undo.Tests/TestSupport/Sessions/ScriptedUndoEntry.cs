namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// The entry of a random session, which holds the values before and after its change, as an entry of a host does.
/// </summary>
internal sealed class ScriptedUndoEntry(SessionTestHost world, ScriptedCall call, FakeWrite write, Dictionary<FakeCell, long> before) : IUndoEntry, IDisposable
{
	private readonly Dictionary<FakeCell, long> _before = before;
	private readonly Dictionary<FakeCell, long> _after = world.Document.Read(write.Cells);
	private readonly List<FakeWrite> _writes = [write];

	private bool _isDamaged;

	/// <summary>The name of the entry, which counts the entries of the session.</summary>
	public required string Description { get; init; }

	public string? Author => call.Author;

	public UndoPlaces Places => call.Places;

	public long EstimatedBytes => 1;

	public bool ChecksContent => call.Fault != ScriptedFault.ChecksNothing;

	public bool CanRedo => call.Fault != ScriptedFault.HasNoRedo;

	/// <summary>Whether the entry writes nothing.</summary>
	public bool IsEmpty => call.IsEmpty;

	/// <summary>Who has to be named by the step of the change, which is the author of its group when it has one.</summary>
	public string? StepAuthor { get; init; } = call.Author;

	/// <summary>Whether something outside the history took the change back, so the entry has nothing to undo.</summary>
	public bool IsOutdated { get; private set; }

	public int DisposeCount { get; private set; }

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(Check(undo: true, ScriptedFault.IsGoneAtUndo));

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => new(Check(undo: false, ScriptedFault.IsGoneAtRedo));

	public ValueTask UndoAsync(CancellationToken cancellationToken)
	{
		world.Pass(ScriptedMoment.BeforeChange);

		if (call.Fault == ScriptedFault.RefusesUndo)
			throw Refuse();

		Run(undo: true, isFailing: call.Fault == ScriptedFault.FailsUndo);
		return ValueTask.CompletedTask;
	}

	public ValueTask RedoAsync(CancellationToken cancellationToken)
	{
		world.Pass(ScriptedMoment.BeforeChange);

		if (call.Fault == ScriptedFault.RefusesRedo)
			throw Refuse();

		Run(undo: false, isFailing: call.Fault == ScriptedFault.FailsRedo);
		return ValueTask.CompletedTask;
	}

	public bool TryMerge(IUndoEntry newer)
	{
		if (MergeKeyOfCall is null || newer is not ScriptedUndoEntry other || other.MergeKeyOfCall != MergeKeyOfCall)
			return false;

		world.Pass(ScriptedMoment.Merge);

		foreach ((FakeCell cell, long value) in other._before)
			_ = _before.TryAdd(cell, value);

		foreach ((FakeCell cell, long value) in other._after)
			_after[cell] = value;

		_writes.AddRange(other._writes);
		return true;
	}

	private string? MergeKeyOfCall => call.IsEmpty ? null : call.MergeKey;

	/// <summary>Takes in a change that the history let the entry go on with.</summary>
	public void Extend(FakeWrite further)
	{
		foreach (FakeCell cell in further.Cells)
			_after[cell] = world.Document[cell];

		_writes.Add(further);
	}

	/// <summary>
	/// Takes the change back as something outside the history does, such as another program, unless the document moved on.
	/// </summary>
	public bool TryTakeBackOutside()
	{
		if (IsOutdated || !Fits(_after))
			return false;

		world.Document.Restore(_before);
		_writes.ForEach(one => one.IsDone = false);

		return IsOutdated = true;
	}

	public void Dispose() => DisposeCount++;

	private UndoReadiness Check(bool undo, ScriptedFault gone)
	{
		// The rules have to hold without the help of the entries, so these look at the document only once something outside the rules touched it.
		UndoReadiness readiness =
			IsOutdated || call.Fault == gone ? world.AnswerObsolete()
			: _isDamaged ? UndoReadiness.Blocked("The entry left a part of its change.")
			: !world.AreEntriesChecking || !ChecksContent || (undo ? _after : _before).All(cell => WillHold(cell.Key, cell.Value, undo)) ? UndoReadiness.Ready
			: UndoReadiness.Blocked("The document moved on.");

		// The answer is as old as it is when a check takes time.
		world.Pass(ScriptedMoment.Check);
		return readiness;
	}

	/// <summary>
	/// Whether a cell holds a value when the turn of the entry comes, which what runs before it in the same step decides.
	/// Nobody knows what a capture in the step puts there.
	/// </summary>
	private bool WillHold(FakeCell cell, long value, bool undo)
	{
		ScriptedUndoEntry? ahead = world.EntriesAhead.OfType<ScriptedUndoEntry>().LastOrDefault(entry => entry._before.ContainsKey(cell));
		long left = ahead is null ? world.Document[cell] : (undo ? ahead._before : ahead._after)[cell];

		return left == value || world.IsCapturedInStepOf(this, cell);
	}

	private UndoRefusedException Refuse()
	{
		world.NoteStop(this);
		return new UndoRefusedException(UndoReadiness.Blocked("The entry refuses."));
	}

	private bool Fits(Dictionary<FakeCell, long> expected) => expected.All(cell => world.Document[cell.Key] == cell.Value);

	private void Run(bool undo, bool isFailing)
	{
		if (DisposeCount > 0)
			world.Report($"{Description} ran after its disposal");

		if (isFailing)
		{
			FakeWrite damage = world.Document.Write([.. _before.Keys]);
			damage.IsDone = false;

			world.Document.Accept(damage.Cells);
			world.NoteStop(this);
			_isDamaged = true;

			throw new IOException($"{Description} failed.");
		}

		// What left the history can have put the content back that the entry left, so its undo is right over that.
		bool isAsLeft = ChecksContent
			&& world.AreEntriesChecking
			&& Fits(undo ? _after : _before)
			&& !_before.Keys.Any(cell => world.IsCapturedInStepOf(this, cell));

		world.Document.Restore(undo ? _before : _after);
		_writes.ForEach(one => one.IsDone = !undo);

		if (isAsLeft && world.Document.FindDifferences(_before.Keys) is { Length: > 0 } cells)
			_ = world.Document.Accept(cells);

		world.AcceptOverwritten(_writes, _writes.SelectMany(write => write.Cells));
		world.Pass(ScriptedMoment.AfterChange);
	}
}
