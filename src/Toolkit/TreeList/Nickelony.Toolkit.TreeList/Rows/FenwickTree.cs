namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// A binary indexed tree over positive sizes: prefix sums and the search for the element that holds a given offset,
/// both in logarithmic time.
/// </summary>
internal sealed class FenwickTree
{
	private readonly int[] _tree;

	private FenwickTree(int[] tree) => _tree = tree;

	internal static FenwickTree Empty => new([0]);

	internal int Count => _tree.Length - 1;

	internal static FenwickTree Build(IReadOnlyList<int> values)
	{
		int[] tree = new int[values.Count + 1];

		for (int index = 1; index <= values.Count; index++)
			tree[index] += values[index - 1];

		for (int index = 1; index <= values.Count; index++)
		{
			int parent = index + (index & -index);

			if (parent <= values.Count)
				tree[parent] += tree[index];
		}

		return new FenwickTree(tree);
	}

	/// <summary>Sums the first <paramref name="count"/> values.</summary>
	internal int Prefix(int count)
	{
		int sum = 0;

		for (int index = count; index > 0; index -= index & -index)
			sum += _tree[index];

		return sum;
	}

	internal void Add(int index, int delta)
	{
		for (int position = index + 1; position < _tree.Length; position += position & -position)
			_tree[position] += delta;
	}

	/// <summary>
	/// Finds the element whose span holds <paramref name="offset"/>, where the spans are laid end to end.
	/// </summary>
	/// <param name="offset">A zero-based offset below the total of all values.</param>
	/// <param name="before">The sum of the values before the element that was found.</param>
	/// <returns>The zero-based index of the element.</returns>
	internal int Find(int offset, out int before)
	{
		int position = 0;
		int remaining = offset;

		for (int step = HighestPowerOfTwo(Count); step > 0; step >>= 1)
		{
			int next = position + step;

			if (next <= Count && _tree[next] <= remaining)
			{
				position = next;
				remaining -= _tree[next];
			}
		}

		before = offset - remaining;
		return position;
	}

	private static int HighestPowerOfTwo(int value) => value <= 0 ? 0 : 1 << (31 - int.LeadingZeroCount(value));
}
