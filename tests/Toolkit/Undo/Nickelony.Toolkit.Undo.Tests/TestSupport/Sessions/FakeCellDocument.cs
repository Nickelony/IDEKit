namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// The document of a random session: cells that each change writes, and the writes in the order in which they were made.
/// </summary>
/// <remarks>
/// A new value depends on the value before it, so a change that is redone over another state gives another value than the
/// replay does.
/// </remarks>
internal sealed class FakeCellDocument
{
	/// <summary>The places that a change can touch in one history.</summary>
	public static readonly string[] Cells = ["r1/a", "r1/b", "r2/a"];

	private readonly Dictionary<FakeCell, long> _values = [];
	private readonly List<FakeWrite> _writes = [];

	public static FakeCell[] CellsOf(int history, UndoPlaces places) =>
		[.. Cells.Where(cell => places.Overlaps(UndoPlaces.Of(cell))).Select(cell => new FakeCell(history, cell))];

	/// <summary>The number of the last write.</summary>
	public int LastNumber => _writes.Count;

	public long this[FakeCell cell] => _values.GetValueOrDefault(cell);

	public Dictionary<FakeCell, long> Read(IEnumerable<FakeCell> cells) => cells.ToDictionary(cell => cell, cell => this[cell]);

	/// <summary>Restores values that an undo or a redo holds.</summary>
	public void Restore(IReadOnlyDictionary<FakeCell, long> values)
	{
		foreach ((FakeCell cell, long value) in values)
			_values[cell] = value;
	}

	/// <summary>Makes a new change of some cells.</summary>
	public FakeWrite Write(IReadOnlyList<FakeCell> cells)
	{
		FakeWrite write = new(_writes.Count + 1, cells);

		_writes.Add(write);
		write.ApplyTo(_values);

		return write;
	}

	/// <summary>Leaves some cells in the state in which a failed run left them, whatever was done there before.</summary>
	public void Accept(IReadOnlyList<FakeCell> cells) => _writes.Add(new FakeWrite(_writes.Count + 1, cells) { Fixed = Read(cells) });

	/// <summary>Finds the cells that writes after a number changed, of those writes that are done and are none of the given ones.</summary>
	public IEnumerable<FakeCell> CellsChangedSince(int number, IReadOnlyList<FakeWrite> except) =>
		_writes.Skip(number).Where(write => write.IsDone && !except.Contains(write)).SelectMany(write => write.Cells);

	/// <summary>Whether nothing that is done came over some writes at their cells.</summary>
	public bool AreNewest(IReadOnlyList<FakeWrite> writes) => writes
		.SelectMany(write => write.Cells)
		.All(cell => writes.Contains(_writes.FindLast(write => write.IsDone && write.Cells.Contains(cell))));

	/// <summary>Finds a cell whose value is not the one that the writes that are done leave, when they run in order.</summary>
	public string? FindDifference()
	{
		Dictionary<FakeCell, long> replay = [];

		foreach (FakeWrite write in _writes.Where(write => write.IsDone))
			write.ApplyTo(replay);

		return _values.Keys.Where(cell => this[cell] != replay.GetValueOrDefault(cell)).Select(cell => $"{cell.Name} of {"xy"[cell.History]}").FirstOrDefault();
	}
}

/// <summary>One cell of the document of a random session.</summary>
internal readonly record struct FakeCell(int History, string Name);

/// <summary>One change of the document, which an undo takes back and a redo makes again.</summary>
/// <param name="Number">The number of the change in the order of the session.</param>
/// <param name="Cells">The cells that it wrote.</param>
internal sealed record FakeWrite(int Number, IReadOnlyList<FakeCell> Cells)
{
	public bool IsDone { get; set; } = true;

	/// <summary>The values that a failed run left, or <see langword="null"/> for a change that depends on the values before it.</summary>
	public IReadOnlyDictionary<FakeCell, long>? Fixed { get; init; }

	public void ApplyTo(Dictionary<FakeCell, long> values)
	{
		foreach (FakeCell cell in Cells)
			values[cell] = Fixed?[cell] ?? (values.GetValueOrDefault(cell) * 1_000_003) + Number;
	}
}
