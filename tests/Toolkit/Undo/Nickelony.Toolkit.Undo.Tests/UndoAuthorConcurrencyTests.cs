using System.Collections.Concurrent;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers several authors on real threads who take places, change them, and undo beside each other.
/// </summary>
[TestClass]
public sealed class UndoAuthorConcurrencyTests
{
	private const int CallCount = 400;

	private static readonly string[] s_places = ["a/0", "a/1", "b", "a"];

	private readonly long[] _cells = new long[3];
	private readonly ConcurrentQueue<string> _faults = new();
	private readonly ConcurrentQueue<CellEntry> _entries = new();
	private long _value;

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task AuthorsOnSeveralThreads_NeverRunAnEntryOverTheChangeOfAnother()
	{
		UndoTracker tracker = new(reportFault: exception => _faults.Enqueue(exception.Message));
		UndoHistory history = tracker.CreateHistory("level", new UndoHistoryOptions { MaxDepth = int.MaxValue });

		await Task.WhenAll(
			Enumerable.Range(0, 4).Select(index => Task.Run(() => WorkAsync(history, $"author {index}", new Random(index)), TestContext.CancellationToken))
		);

		Assert.IsEmpty(_faults);
		Assert.IsNotEmpty(history.UndoSteps);

		while (history.CanUndo)
		{
			UndoResult undone = await history.UndoAsync(TestContext.CancellationToken);
			Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		}

		Assert.IsEmpty(_faults);
		Assert.AreSequenceEqual([0, 0, 0], _cells);

		history.Clear();

		Assert.IsTrue(_entries.All(entry => entry.DisposeCount == 1), "Each entry left once.");
	}

	private async Task WorkAsync(UndoHistory history, string author, Random random)
	{
		UndoAuthorHistory own = history.ForAuthor(author);

		for (int call = 0; call < CallCount; call++)
		{
			switch (random.Next(6))
			{
				case 0:
					_ = await own.UndoAsync();
					break;

				case 1:
					_ = await own.RedoAsync();
					break;

				case 2:
					_ = await history.UndoAsync();
					break;

				default:
					await ChangeAsync(history, author, s_places[random.Next(s_places.Length)], isReverted: random.Next(5) == 0);
					break;
			}
		}
	}

	private async Task ChangeAsync(UndoHistory history, string author, string place, bool isReverted)
	{
		if (!history.TryBeginGroup("work", UndoPlaces.Of(place), out UndoGroup? group, out _, author))
			return;

		using UndoGroup open = group;
		CellEntry entry = new(this, place, Interlocked.Increment(ref _value));

		_entries.Enqueue(entry);
		history.Record(entry);

		await Task.Yield();

		if (isReverted && await group.RevertAsync() is { Outcome: not UndoOutcome.Applied } refused)
			_faults.Enqueue($"A group that held its place was not taken back: {refused.Message}");
	}

	private static int[] CellsOf(string place) => place switch
	{
		"a/0" => [0],
		"a/1" => [1],
		"b" => [2],
		_ => [0, 1],
	};

	private sealed class CellEntry : IUndoEntry, IDisposable
	{
		private readonly UndoAuthorConcurrencyTests _owner;
		private readonly int[] _indexes;
		private readonly long[] _before;
		private readonly long _after;
		private int _disposeCount;

		public CellEntry(UndoAuthorConcurrencyTests owner, string place, long value)
		{
			_owner = owner;
			_indexes = CellsOf(place);
			_before = [.. _indexes.Select(index => Interlocked.Read(ref owner._cells[index]))];
			_after = value;

			Places = UndoPlaces.Of(place);

			foreach (int index in _indexes)
				_ = Interlocked.Exchange(ref owner._cells[index], value);
		}

		public string Description => $"value {_after}";

		public UndoPlaces Places { get; }

		public int DisposeCount => Volatile.Read(ref _disposeCount);

		public async ValueTask UndoAsync(CancellationToken cancellationToken)
		{
			await Task.Yield();

			for (int index = 0; index < _indexes.Length; index++)
				Swap(_indexes[index], expected: _after, _before[index]);
		}

		public async ValueTask RedoAsync(CancellationToken cancellationToken)
		{
			await Task.Yield();

			for (int index = 0; index < _indexes.Length; index++)
				Swap(_indexes[index], expected: _before[index], _after);
		}

		public void Dispose() => _ = Interlocked.Increment(ref _disposeCount);

		private void Swap(int cell, long expected, long value)
		{
			long found = Interlocked.Exchange(ref _owner._cells[cell], value);

			if (found != expected)
				_owner._faults.Enqueue($"{Description} found {found} in place of {expected}.");
		}
	}
}
