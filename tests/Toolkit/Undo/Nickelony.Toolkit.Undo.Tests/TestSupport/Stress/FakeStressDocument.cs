using System.Collections.Concurrent;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// The document that many threads change in a stress run: a few cells for each history, and what the file of each holds.
/// </summary>
/// <remarks>
/// Each write gives a cell a value that no other write gave, and the document knows the value that it replaced. So a cell
/// tells whether it went back to a state before another one. A cell takes one writer at a time: a second one means that the
/// history let two changes of one place run at once.
/// </remarks>
internal sealed class FakeStressDocument
{
	public const int HistoryCount = 4;
	public const int CellCount = 5;

	private readonly int[][] _values = CreateCells();
	private readonly int[][] _file = CreateCells();
	private readonly int[][] _writers = CreateCells();
	private readonly ConcurrentDictionary<int, int> _replaced = [];

	private int _lastValue;

	public int this[int history, int cell] => _values[history][cell];

	/// <summary>Writes a value that no cell held before.</summary>
	/// <returns>The value before and the new one.</returns>
	public FakeStressWrite Write(int history, int cell)
	{
		int before = _values[history][cell];
		int after = Interlocked.Increment(ref _lastValue);

		_replaced[after] = before;
		Set(history, cell, after);

		return new FakeStressWrite(history, cell, before, after);
	}

	/// <summary>Restores a value, as an undo and a redo do.</summary>
	public void Set(int history, int cell, int value)
	{
		if (Interlocked.Exchange(ref _writers[history][cell], 1) != 0)
			throw new StressFaultException($"Two changes write {history}/{cell} at once.");

		_values[history][cell] = value;
		Volatile.Write(ref _writers[history][cell], 0);
	}

	/// <summary>Writes a history to its file.</summary>
	public void Save(int history) => _values[history].CopyTo(_file[history], index: 0);

	public bool IsSaved(int history) => _values[history].AsSpan().SequenceEqual(_file[history]);

	/// <summary>The values of all cells, to compare with later ones.</summary>
	public int[] Copy() => [.. _values.SelectMany(cells => cells)];

	/// <summary>Whether a value is another one or came before it at the same cell.</summary>
	public bool IsBefore(int value, int later)
	{
		while (later != value && later != 0)
			later = _replaced[later];

		return later == value;
	}

	private static int[][] CreateCells() => [.. Enumerable.Range(0, HistoryCount).Select(_ => new int[CellCount])];
}

/// <summary>One write of a cell, with the values that an entry needs to take it back and to do it again.</summary>
internal readonly record struct FakeStressWrite(int History, int Cell, int Before, int After);

/// <summary>Tells what went wrong in a stress run, from the place at which it shows.</summary>
internal sealed class StressFaultException(string message) : Exception(message);

/// <summary>An exception that a stress run throws on purpose, as the code of a host that has a defect.</summary>
internal sealed class DeliberateException(string where) : Exception($"The code of the host fails on purpose in {where}.");
