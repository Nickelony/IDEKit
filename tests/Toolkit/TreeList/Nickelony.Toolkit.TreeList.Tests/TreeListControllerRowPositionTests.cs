namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>Covers the position of a row among the item rows under its parent, which assistive technology reads.</summary>
[TestClass]
public sealed class TreeListControllerRowPositionTests
{
	private static TreeListTestHost CreateHost(ITreeListEditPolicy<FakeNode, string>? editPolicy = null)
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
			],

			editPolicy: editPolicy
		);
	}

	private static (string Label, int Position, int Size)[] Positions(TreeListTestHost host) =>
		[.. host.Controller.GetRows(0, host.Controller.RowCount).Select(row => (row.Descriptor.Label, row.PositionInSet, row.SizeOfSet))];

	[TestMethod]
	public void ARow_CarriesItsPositionAmongTheItemRowsUnderItsParent()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.ToggleRow(0);
		host.Controller.ToggleRow(1);
		host.Controller.ToggleRow(4);

		Assert.AreSequenceEqual(
			[
				("src", 1, 3),
				("core", 1, 2),
				("a.cs", 1, 2),
				("b.cs", 2, 2),
				("tests", 2, 2),
				("a.test.cs", 1, 1),
				("docs", 2, 3),
				("license", 3, 3),
			],

			Positions(host)
		);
	}

	[TestMethod]
	public void WhileAFilterKeepsRows_ARowCountsOnlyTheRowsTheFilterKeepsUnderItsParent()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("a.");

		Assert.AreSequenceEqual(
			[
				("src", 1, 1),
				("core", 1, 2),
				("a.cs", 1, 1),
				("tests", 2, 2),
				("a.test.cs", 1, 1),
			],

			Positions(host)
		);
	}

	[TestMethod]
	public async Task APlaceholderRow_IsNoSiblingOfTheItemRowsAndHasNoPosition()
	{
		using TreeListTestHost host = CreateHost(new ScriptedEditPolicy());

		host.Controller.ToggleRow(0);

		Assert.IsTrue(await host.Controller.BeginCreateAsync("src", isContainer: false));

		Assert.AreSequenceEqual(
			[
				("src", 1, 3),
				(string.Empty, 0, 0),
				("core", 1, 2),
				("tests", 2, 2),
				("docs", 2, 3),
				("license", 3, 3),
			],

			Positions(host)
		);
	}
}
