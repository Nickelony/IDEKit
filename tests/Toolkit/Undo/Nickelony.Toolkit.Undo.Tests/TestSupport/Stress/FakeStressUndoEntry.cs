namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// An entry of a stress run, which knows the value that it found and the one that it left at each cell, so a run over
/// another state shows at once.
/// </summary>
/// <param name="world">The run, which decides what goes wrong on purpose.</param>
/// <param name="description">The text of the step.</param>
/// <param name="author">Who made the change.</param>
/// <param name="places">What it touched.</param>
/// <param name="writes">What it changed.</param>
internal sealed class FakeStressUndoEntry(StressTestHost world, string description, string? author, UndoPlaces places, IEnumerable<FakeStressWrite> writes)
	: IUndoEntry, IDisposable
{
	private readonly List<FakeStressWrite> _writes = [.. writes];

	private int _disposeCount;
	private int _isRunning;
	private bool _isUndone;

	public string Description { get; } = description;

	public string? Author { get; } = author;

	public UndoPlaces Places { get; } = places;

	public IUiDispatcher? Dispatcher { get; init; }

	public bool CanRedo { get; init; } = true;

	public long EstimatedBytes => 10;

	public bool IsDisposed => Volatile.Read(ref _disposeCount) > 0;

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => CheckAsync();

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => CheckAsync();

	public ValueTask UndoAsync(CancellationToken cancellationToken) => RunAsync(isUndo: true, cancellationToken);

	public ValueTask RedoAsync(CancellationToken cancellationToken) => RunAsync(isUndo: false, cancellationToken);

	public bool TryMerge(IUndoEntry newer)
	{
		if (newer is not FakeStressUndoEntry { _writes: [var next] } other || _writes is not [var last] || other.Author != Author)
			return false;

		if ((last.History, last.Cell) != (next.History, next.Cell))
			return false;

		world.FailAtTimes(one: 20, nameof(TryMerge));
		world.Expect(last.After == next.Before, $"{Description} merges over a change that it does not know.");

		_writes[0] = last with { After = next.After };
		return true;
	}

	/// <summary>Takes in a write that the history let the entry go on with.</summary>
	public bool TryExtend(FakeStressWrite write, Func<bool> tryAmend)
	{
		if (_writes is not [var last] || (last.History, last.Cell) != (write.History, write.Cell) || !tryAmend())
			return false;

		_writes[0] = last with { After = write.After };
		return true;
	}

	public void Dispose()
	{
		world.Expect(Interlocked.Increment(ref _disposeCount) == 1, $"{Description} is disposed twice.");
		world.Expect(Volatile.Read(ref _isRunning) == 0, $"{Description} is disposed while it runs.");
		world.CallFromHandler(one: 40);
		world.FailAtTimes(one: 40, nameof(Dispose));
	}

	private async ValueTask<UndoReadiness> CheckAsync()
	{
		world.Expect(!IsDisposed, $"{Description} is checked after its disposal.");

		if (world.Happens(one: 3))
			await Task.Yield();

		if (world.IsCalm)
			return UndoReadiness.Ready;

		world.FailAtTimes(one: 300, "a check");
		return world.Happens(one: 12) ? UndoReadiness.Blocked("The entry is blocked on purpose.") : UndoReadiness.Ready;
	}

	private async ValueTask RunAsync(bool isUndo, CancellationToken cancellationToken)
	{
		world.Expect(Interlocked.Exchange(ref _isRunning, 1) == 0, $"{Description} runs twice at once.");
		world.Expect(!IsDisposed, $"{Description} runs after its disposal.");
		world.Expect(_isUndone != isUndo, $"{Description} runs twice in one direction.");
		world.Expect(world.Tracker.RunningEntry == this, $"{Description} runs, and RunningEntry is another entry.");

		try
		{
			if (world.Happens(one: 4))
				await Task.Yield();

			cancellationToken.ThrowIfCancellationRequested();

			if (!world.IsCalm && world.Happens(one: 25))
				throw new UndoRefusedException(UndoReadiness.Blocked("The entry refuses on purpose."));

			await world.CallFromEntryAsync(_writes[0].History);

			// What a playback records belongs to the entry, so it must leave no step.
			world.Histories[_writes[0].History].Record(new FakeStressUndoEntry(world, "a record of a playback", Author, Places, []));

			bool isFailing = !world.IsCalm && world.Happens(one: 60);

			foreach (FakeStressWrite write in isUndo ? _writes.AsEnumerable().Reverse() : _writes)
			{
				(int found, int next) = isUndo ? (write.After, write.Before) : (write.Before, write.After);

				world.Expect(world.Document[write.History, write.Cell] == found, $"{Description} runs over a state that it does not know.");

				if (world.Happens(one: 8))
					await Task.Yield();

				if (isFailing)
				{
					_ = world.Document.Write(write.History, write.Cell);
					throw new DeliberateException("an entry that changed something");
				}

				world.Document.Set(write.History, write.Cell, next);
			}

			_isUndone = isUndo;
			world.Expect(world.Tracker.RunningEntry == this, $"{Description} lost its marker over an await.");
		}
		finally
		{
			Volatile.Write(ref _isRunning, 0);
		}
	}
}
