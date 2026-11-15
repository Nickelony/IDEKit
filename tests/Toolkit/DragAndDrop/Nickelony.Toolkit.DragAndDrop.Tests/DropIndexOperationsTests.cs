namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class DropIndexOperationsTests
{
	[TestMethod]
	public void GetInsertionIndex_SubtractsTheMovedItemsBeforeTheDropPoint()
	{
		Assert.AreEqual(3, DropIndexOperations.GetInsertionIndex(5, [0, 4]));
		Assert.AreEqual(5, DropIndexOperations.GetInsertionIndex(5, [5, 6]));
		Assert.AreEqual(1, DropIndexOperations.GetInsertionIndex(1, [7, 8]));
	}

	[TestMethod]
	public void GetInsertionIndex_IgnoresTheOrderOfTheSources() =>
		Assert.AreEqual(DropIndexOperations.GetInsertionIndex(6, [1, 5, 3]), DropIndexOperations.GetInsertionIndex(6, [5, 3, 1]));

	[TestMethod]
	[DataRow(3, new[] { 3 }, true)]
	[DataRow(4, new[] { 3 }, true)]
	[DataRow(2, new[] { 3 }, false)]
	[DataRow(5, new[] { 3 }, false)]
	[DataRow(3, new[] { 3, 4, 5 }, true)]
	[DataRow(6, new[] { 3, 4, 5 }, true)]
	[DataRow(7, new[] { 3, 4, 5 }, false)]
	[DataRow(4, new[] { 3, 5 }, false)]
	public void IsNoOp_RecognizesADropWhereTheItemsAlreadyAre(int insertIndex, int[] sources, bool expected) =>
		Assert.AreEqual(expected, DropIndexOperations.IsNoOp(insertIndex, sources));

	[TestMethod]
	public void IsNoOp_WithoutSources_IsTrue() => Assert.IsTrue(DropIndexOperations.IsNoOp(2, []));

	[TestMethod]
	public void TheMembers_RejectNoSources()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => DropIndexOperations.GetInsertionIndex(2, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => DropIndexOperations.IsNoOp(2, null!));
	}
}
