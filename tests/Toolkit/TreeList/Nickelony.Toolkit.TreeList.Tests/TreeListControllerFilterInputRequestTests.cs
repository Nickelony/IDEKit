namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// Covers <see cref="ITreeListController.FilterInputRequested"/>, which only a request to type a filter raises, so a view
/// moves the focus into its filter box for that request and for no filter that a host sets.
/// </summary>
[TestClass]
public sealed class TreeListControllerFilterInputRequestTests
{
	private static TreeListTestHost CreateHost()
	{
		return new([TreeListTestHost.Folder("docs", TreeListTestHost.File("readme")), TreeListTestHost.File("license")]);
	}

	[TestMethod]
	public void BeginFilter_RaisesTheEventOnce_AfterTheFilterIsOpen()
	{
		using TreeListTestHost host = CreateHost();

		int raised = 0;
		string? textWhenRaised = "unset";

		host.Controller.FilterInputRequested += (_, _) =>
		{
			raised++;
			textWhenRaised = host.Controller.FilterText;
		};

		host.Controller.BeginFilter();

		Assert.AreEqual(1, raised);
		Assert.AreEqual(string.Empty, textWhenRaised, "The view finds the filter open when the event arrives.");
	}

	[TestMethod]
	public void BeginFilter_RaisesTheEventAgain_WhenTheFilterIsOpenAlready()
	{
		using TreeListTestHost host = CreateHost();

		int raised = 0;

		host.Controller.FilterInputRequested += (_, _) => raised++;

		host.Controller.SetFilterText("readme");

		host.Controller.BeginFilter();
		host.Controller.BeginFilter();

		Assert.AreEqual(2, raised);
		Assert.AreEqual("readme", host.Controller.FilterText);
	}

	[TestMethod]
	public void TheFilterKey_RaisesTheEvent()
	{
		using TreeListTestHost host = CreateHost();

		int raised = 0;

		host.Controller.FilterInputRequested += (_, _) => raised++;

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Filter, InputModifiers.Primary, pageSize: 5));
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void SetFilterText_ClearFilter_AndSetFilterMode_RaiseNoEvent()
	{
		using TreeListTestHost host = CreateHost();

		int raised = 0;

		host.Controller.FilterInputRequested += (_, _) => raised++;

		host.Controller.SetFilterText("readme");
		host.Controller.SetFilterText(string.Empty);

		host.Controller.SetFilterMode(TreeListFilterMode.Fuzzy);

		host.Controller.SetFilterText("rdm");
		host.Controller.ClearFilter();

		Assert.AreEqual(0, raised);
	}
}
