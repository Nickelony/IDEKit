using System.Collections;

namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The entries of a step whose check is done, which grows while the step is checked. A check that still reads it on another
/// thread sees whole entries only.
/// </summary>
/// <param name="capacity">How many entries the step has.</param>
internal sealed class UndoEntryList(int capacity) : IReadOnlyList<IUndoEntry>
{
	private readonly IUndoEntry[] _entries = new IUndoEntry[capacity];
	private int _count;

	public int Count => Volatile.Read(ref _count);

	public IUndoEntry this[int index]
	{
		get
		{
			ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
			return _entries[index];
		}
	}

	public IEnumerator<IUndoEntry> GetEnumerator() => _entries.Take(Count).GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	internal void Add(IUndoEntry entry)
	{
		_entries[_count] = entry;
		Volatile.Write(ref _count, _count + 1);
	}
}
