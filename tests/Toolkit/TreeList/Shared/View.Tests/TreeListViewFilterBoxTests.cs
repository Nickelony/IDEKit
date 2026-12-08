#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows.Controls;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers a host that filters the tree from a search box of its own: the filter that the host sets keeps the focus
/// where it is, and a host can turn the filter box of the tree off.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TreeListViewFilterBoxTests
{
	private static FakeViewNode[] Tree()
	{
		return
		[
			new FakeViewNode("src", new FakeViewNode("a.cs"), new FakeViewNode("b.cs")),
			new FakeViewNode("docs", new FakeViewNode("readme")),
			new FakeViewNode("license"),
		];
	}

	// The session may give a hosted window no keyboard focus, which is the environment and not the tree.
	private static void FocusSearchBox(TextBox search)
	{
		if (!search.Focus() || !search.IsKeyboardFocusWithin)
			Assert.Inconclusive("The test session gives no keyboard focus to a control of a hosted window.");
	}

	private static void FocusList(ViewTestHost host)
	{
		if (!host.View.Focus() || !host.View.IsKeyboardFocusWithin)
			Assert.Inconclusive("The test session gives no keyboard focus to a control of a hosted window.");
	}

	[TestMethod]
	public void SetFilterText_ShowsTheBox_AndLeavesTheFocusInTheSearchBoxOfTheHost()
	{
		TextBox search = new() { Text = "readme" };
		using ViewTestHost host = new(Tree(), neighbor: search);

		FocusSearchBox(search);

		host.Controller.SetFilterText("readme");
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.View.FilterBox.IsOpen);
		Assert.IsTrue(host.View.FilterBox.FilterBox.IsVisible);
		Assert.AreEqual("readme", host.View.FilterBox.FilterBox.Text);
		Assert.AreEqual(2, host.Controller.RowCount);

		Assert.IsTrue(search.IsKeyboardFocusWithin, "The search box of the host keeps the focus.");
		Assert.IsFalse(host.View.FilterBox.FilterBox.IsKeyboardFocusWithin);
		Assert.IsFalse(host.View.IsKeyboardFocusWithin);
	}

	[TestMethod]
	public void SetFilterText_SelectsNothingInTheBox_AndASecondTextReplacesTheFirstWithoutTheFocus()
	{
		TextBox search = new();
		using ViewTestHost host = new(Tree(), neighbor: search);

		FocusSearchBox(search);

		host.Controller.SetFilterText("lic");
		host.Controller.SetFilterText("readme");

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("readme", host.View.FilterBox.FilterBox.Text);
		Assert.AreEqual(string.Empty, host.View.FilterBox.FilterBox.SelectedText);
		Assert.IsTrue(search.IsKeyboardFocusWithin);
		Assert.IsFalse(host.View.FilterBox.FilterBox.IsKeyboardFocusWithin);
	}

	[TestMethod]
	public void BeginFilter_FocusesTheBoxThatIsClosed()
	{
		TextBox search = new();
		using ViewTestHost host = new(Tree(), neighbor: search);

		FocusSearchBox(search);

		host.Controller.BeginFilter();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.View.FilterBox.IsOpen);
		Assert.IsTrue(host.View.FilterBox.FilterBox.IsKeyboardFocusWithin, "A command that asks for a filter text moves the focus to the box.");
		Assert.IsFalse(search.IsKeyboardFocusWithin);
	}

	[TestMethod]
	public void BeginFilter_FocusesTheBoxThatTheHostOpenedAlready_AndSelectsTheTextOfTheHost()
	{
		TextBox search = new();
		using ViewTestHost host = new(Tree(), neighbor: search);

		host.Controller.SetFilterText("readme");

		DispatcherTestHelpers.PumpUntilIdle();

		FocusSearchBox(search);

		host.Controller.BeginFilter();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.View.FilterBox.FilterBox.IsKeyboardFocusWithin);
		Assert.AreEqual("readme", host.View.FilterBox.FilterBox.SelectedText, "The next keys replace the text of the host.");
	}

	[TestMethod]
	public void TheFilterKey_OfAListThatHasTheFocus_FocusesTheBoxThatTheHostOpenedAlready()
	{
		TextBox search = new();
		using ViewTestHost host = new(Tree(), neighbor: search);

		FocusList(host);

		host.Controller.SetFilterText("lic");

		Assert.IsFalse(host.View.FilterBox.FilterBox.IsKeyboardFocusWithin);
		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Filter, Text: null, InputModifiers.Primary)));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.View.FilterBox.FilterBox.IsKeyboardFocusWithin);
	}

	[TestMethod]
	public void WithTheFilterBoxOff_SetFilterTextFiltersTheRowsAndShowsNoBox()
	{
		TextBox search = new();
		using ViewTestHost host = new(Tree(), neighbor: search);

		host.View.IsFilterBoxEnabled = false;

		FocusSearchBox(search);

		host.Controller.SetFilterText("readme");
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("readme", host.Controller.FilterText);
		Assert.AreEqual(2, host.Controller.RowCount, "The rows are filtered all the same.");
		Assert.IsFalse(host.View.FilterBox.IsOpen);
		Assert.IsFalse(host.View.FilterBox.FilterBox.IsVisible);
		Assert.IsFalse(host.Controller.GetRows(0, 2).All(row => row.MatchRanges.Count == 0), "The matching rows draw their match.");
		Assert.IsTrue(search.IsKeyboardFocusWithin);
	}

	[TestMethod]
	public void WithTheFilterBoxOff_TheFilterKeyAndTypingInTheListOpenNoBox_AndTheKeysStillMoveThroughTheRows()
	{
		TextBox search = new();
		using ViewTestHost host = new(Tree(), neighbor: search);

		host.View.IsFilterBoxEnabled = false;

		FocusList(host);

		Assert.IsFalse(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Filter, Text: null, InputModifiers.Primary)));
		Assert.IsNull(host.Controller.FilterText);
		Assert.IsFalse(host.View.FilterBox.IsOpen);

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(Key: null, Text: "l", InputModifiers.None)), "Typing still jumps to the next row.");
		Assert.AreEqual(2, host.Controller.CurrentRowIndex, "The row that starts with the typed letter is the current one.");
		Assert.IsNull(host.Controller.FilterText);
		Assert.IsFalse(host.View.FilterBox.IsOpen);
		Assert.IsFalse(host.View.FilterBox.FilterBox.IsVisible);

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Up, Text: null, InputModifiers.None)));
	}

	[TestMethod]
	public void WithTheFilterBoxOff_ClearFilterShowsEveryRowAgain_AndEscapeInTheListClearsTheFilter()
	{
		TextBox search = new();
		using ViewTestHost host = new(Tree(), neighbor: search);

		host.View.IsFilterBoxEnabled = false;

		host.Controller.SetFilterText("readme");

		Assert.AreEqual(2, host.Controller.RowCount);

		host.Controller.ClearFilter();

		Assert.IsNull(host.Controller.FilterText);
		Assert.AreEqual(3, host.Controller.RowCount);

		host.Controller.SetFilterText("lic");

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Escape, Text: null, InputModifiers.None)));
		Assert.IsNull(host.Controller.FilterText);
		Assert.AreEqual(3, host.Controller.RowCount);
	}

	[TestMethod]
	public void TurningTheBoxOff_WhileItHoldsTheFocus_HandsTheFocusToTheList()
	{
		TextBox search = new();
		using ViewTestHost host = new(Tree(), neighbor: search);

		FocusSearchBox(search);

		host.Controller.BeginFilter();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.View.FilterBox.FilterBox.IsKeyboardFocusWithin);

		host.View.IsFilterBoxEnabled = false;
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(host.View.FilterBox.IsOpen);
		Assert.IsTrue(host.View.IsKeyboardFocusWithin, "The keys go on to move through the rows, and not to nothing.");
	}

	[TestMethod]
	public void ARequestForAFilterText_BeforeTheTemplate_WaitsForIt_UntilTheHostSetsOrClearsTheFilter()
	{
		TextBox search = new();
		using ViewTestHost host = new(Tree(), neighbor: search);

		// A second view of the controller that no one shows has no template and no box yet.
		using TreeListView waiting = new(host.Controller);

		host.Controller.BeginFilter();

		Assert.IsTrue(waiting.IsFilterFocusPending, "The request waits for the box that opens with the template.");

		host.Controller.SetFilterText("lic");

		Assert.IsFalse(waiting.IsFilterFocusPending, "A filter that the host sets answers another command.");

		host.Controller.ClearFilter();
		host.Controller.BeginFilter();

		Assert.IsTrue(waiting.IsFilterFocusPending);

		host.Controller.ClearFilter();

		Assert.IsFalse(waiting.IsFilterFocusPending, "A filter that the host clears answers another command.");
	}

	[TestMethod]
	public void TheBox_FollowsTheOptionWhileAFilterIsSet()
	{
		TextBox search = new();
		using ViewTestHost host = new(Tree(), neighbor: search);

		Assert.IsTrue(host.View.IsFilterBoxEnabled, "The box is on by default.");

		host.Controller.SetFilterText("lic");

		Assert.IsTrue(host.View.FilterBox.IsOpen);

		host.View.IsFilterBoxEnabled = false;

		Assert.IsFalse(host.View.FilterBox.IsOpen);
		Assert.AreEqual("lic", host.Controller.FilterText, "The filter outlives the box.");

		host.View.IsFilterBoxEnabled = true;

		Assert.IsTrue(host.View.FilterBox.IsOpen);
		Assert.AreEqual("lic", host.View.FilterBox.FilterBox.Text);
	}
}
