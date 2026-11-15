using Nickelony.Toolkit.FuzzyMatching;

namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerFilterModeTests
{
	private static TreeListTestHost CreateHost()
	{
		return new(
			[
				TreeListTestHost.Folder(
					"src",
					TreeListTestHost.Folder("core", TreeListTestHost.File("a.cs"), TreeListTestHost.File("b.cs")),
					TreeListTestHost.Folder("tests", TreeListTestHost.File("a.test.cs"))
				),

				TreeListTestHost.Folder("docs", TreeListTestHost.File("readme")),
				TreeListTestHost.File("license"),
			]
		);
	}

	[TestMethod]
	public void TheMode_IsSubstringUntilItChanges()
	{
		using TreeListTestHost host = CreateHost();

		Assert.AreEqual(TreeListFilterMode.Substring, host.Controller.FilterMode);

		host.Controller.SetFilterText("acs");

		Assert.IsEmpty(host.Layout());
	}

	[TestMethod]
	public void TheFuzzyMode_KeepsTheRowsWhoseCharactersAppearInOrder_AndTheirAncestors()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterMode(TreeListFilterMode.Fuzzy);
		host.Controller.SetFilterText("acs");

		Assert.AreEqual(TreeListFilterMode.Fuzzy, host.Controller.FilterMode);
		CollectionAssert.AreEqual(new[] { "src", "  core", "    a.cs", "  tests", "    a.test.cs" }, host.Layout());
	}

	[TestMethod]
	public void ChangingTheMode_WhileATextFilters_FiltersTheRowsAgain()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("acs");

		Assert.IsEmpty(host.Layout());

		host.Controller.SetFilterMode(TreeListFilterMode.Fuzzy);

		CollectionAssert.AreEqual(new[] { "src", "  core", "    a.cs", "  tests", "    a.test.cs" }, host.Layout());

		host.Controller.SetFilterMode(TreeListFilterMode.Substring);

		Assert.IsEmpty(host.Layout());
	}

	[TestMethod]
	public void ChangingTheMode_WhileNoTextFilters_ChangesNoRowAndRaisesNothing()
	{
		using TreeListTestHost host = CreateHost();

		int raised = host.StateChangedCount;
		int version = host.Controller.Version;

		host.Controller.SetFilterMode(TreeListFilterMode.Fuzzy);

		Assert.AreEqual(raised, host.StateChangedCount);
		Assert.AreEqual(version, host.Controller.Version);

		CollectionAssert.AreEqual(new[] { "src", "docs", "license" }, host.Layout());
	}

	[TestMethod]
	public void ARow_CarriesTheRangesOfItsOwnLabelThatTheFilterMatched()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("a.");

		TreeListRow[] rows = [.. host.Controller.GetRows(0, host.Controller.RowCount)];

		Assert.IsEmpty(rows[0].MatchRanges);
		Assert.IsEmpty(rows[1].MatchRanges);
		Assert.AreSequenceEqual([new MatchRange(0, 2)], rows[2].MatchRanges);
		Assert.AreSequenceEqual([new MatchRange(0, 2)], rows[4].MatchRanges);
	}

	[TestMethod]
	public void InTheFuzzyMode_ARowCarriesOneRangePerRunOfMatchedCharacters()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterMode(TreeListFilterMode.Fuzzy);
		host.Controller.SetFilterText("acs");

		TreeListRow row = host.Controller.GetRows(0, host.Controller.RowCount).Single(candidate => candidate.Descriptor.Label == "a.cs");

		Assert.AreSequenceEqual([new MatchRange(0, 1), new MatchRange(2, 2)], row.MatchRanges);
	}

	[TestMethod]
	public void WhileNoTextFilters_ARowCarriesNoRange()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("a.");
		host.Controller.ClearFilter();

		Assert.IsTrue(host.Controller.GetRows(0, host.Controller.RowCount).All(row => row.MatchRanges.Count == 0));
	}

	[TestMethod]
	public void AnUndefinedMode_Throws()
	{
		using TreeListTestHost host = CreateHost();
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => host.Controller.SetFilterMode((TreeListFilterMode)9));
	}
}
