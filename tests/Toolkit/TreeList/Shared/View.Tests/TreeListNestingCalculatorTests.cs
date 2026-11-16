#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers how the rows on screen nest under each other, which is how a screen reader learns the level of a row.
/// </summary>
[TestClass]
public sealed class TreeListNestingCalculatorTests
{
	[TestMethod]
	public void GetParents_OfNoRows_IsEmpty() => Assert.IsEmpty(TreeListNestingCalculator.GetParents([]));

	[TestMethod]
	public void GetParents_OfRowsAtTheRoot_AreAllWithoutAParent() =>
		Assert.AreSequenceEqual([-1, -1, -1], TreeListNestingCalculator.GetParents([0, 0, 0]));

	[TestMethod]
	public void GetParents_OfAnExpandedFolder_NestsItsChildrenUnderIt() =>
		Assert.AreSequenceEqual([-1, 0, 0, -1, -1], TreeListNestingCalculator.GetParents([0, 1, 1, 0, 0]));

	[TestMethod]
	public void GetParents_OfAFolderInAFolder_NestsEachLevelUnderTheNearestShallowerRow() =>
		Assert.AreSequenceEqual([-1, 0, 1, 2, 1, 4, -1], TreeListNestingCalculator.GetParents([0, 1, 2, 3, 2, 3, 0]));

	[TestMethod]
	public void GetParents_WhoseFirstRowsAreDeepBecauseTheirParentScrolledOut_LeavesThemWithoutAParent() =>
		Assert.AreSequenceEqual([-1, -1, 1, 1, -1], TreeListNestingCalculator.GetParents([2, 2, 3, 3, 1]));

	[TestMethod]
	public void GetParents_OfADeeperRowAfterAShallowerOne_NestsUnderTheRowThatIsStillOpen() =>
		Assert.AreSequenceEqual([-1, 0, 1, 0, 3], TreeListNestingCalculator.GetParents([0, 1, 2, 1, 2]));
}
