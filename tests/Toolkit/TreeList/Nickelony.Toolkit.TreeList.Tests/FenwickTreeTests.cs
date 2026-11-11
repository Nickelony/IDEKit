namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class FenwickTreeTests
{
	[TestMethod]
	public void Prefix_SumsTheFirstValues()
	{
		FenwickTree tree = FenwickTree.Build([3, 1, 4, 1, 5]);

		Assert.AreEqual(0, tree.Prefix(0));
		Assert.AreEqual(3, tree.Prefix(1));
		Assert.AreEqual(8, tree.Prefix(3));
		Assert.AreEqual(14, tree.Prefix(5));
	}

	[TestMethod]
	public void Find_ReturnsTheElementThatHoldsTheOffset()
	{
		FenwickTree tree = FenwickTree.Build([3, 1, 4]);

		int[] expected = [0, 0, 0, 1, 2, 2, 2, 2];

		for (int offset = 0; offset < expected.Length; offset++)
			Assert.AreEqual(expected[offset], tree.Find(offset, out _), $"offset {offset}");
	}

	[TestMethod]
	public void Find_ReportsTheSumBeforeTheElement()
	{
		FenwickTree tree = FenwickTree.Build([3, 1, 4]);

		_ = tree.Find(5, out int before);

		Assert.AreEqual(4, before);
	}

	[TestMethod]
	public void Add_ChangesLaterPrefixesAndSearches()
	{
		FenwickTree tree = FenwickTree.Build([1, 1, 1, 1]);

		tree.Add(1, 4);

		Assert.AreEqual(1, tree.Prefix(1));
		Assert.AreEqual(6, tree.Prefix(2));
		Assert.AreEqual(1, tree.Find(5, out int before));
		Assert.AreEqual(1, before);
	}

	[TestMethod]
	public void Build_OfNothing_HasNoElement()
	{
		FenwickTree tree = FenwickTree.Build([]);

		Assert.AreEqual(0, tree.Count);
		Assert.AreEqual(0, tree.Prefix(0));
	}

	[TestMethod]
	public void Find_MatchesALinearScanOnRandomSizes()
	{
		Random random = new(7);
		int[] sizes = [.. Enumerable.Range(0, 200).Select(_ => random.Next(1, 40))];
		FenwickTree tree = FenwickTree.Build(sizes);

		for (int offset = 0; offset < sizes.Sum(); offset += 13)
		{
			int running = 0;
			int index = 0;

			while (running + sizes[index] <= offset)
				running += sizes[index++];

			Assert.AreEqual(index, tree.Find(offset, out int before));
			Assert.AreEqual(running, before);
		}
	}
}
