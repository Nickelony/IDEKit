namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerKeyboardTests
{
	private static TreeListTestHost CreateHost(TimeProvider? timeProvider = null)
	{
		return new(
			[
				TreeListTestHost.Folder("alpha", TreeListTestHost.File("one"), TreeListTestHost.Folder("deep", TreeListTestHost.File("leaf"))),
				TreeListTestHost.File("apple"),
				TreeListTestHost.File("banana"),
				TreeListTestHost.File("cherry"),
			],

			timeProvider: timeProvider,
			editPolicy: new ScriptedEditPolicy()
		);
	}

	[TestMethod]
	public void Down_WithoutACurrentRow_SelectsTheFirstRow()
	{
		using TreeListTestHost host = CreateHost();

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Down, InputModifiers.None, 10));

		Assert.AreEqual(0, host.Controller.CurrentRowIndex);
		Assert.AreSequenceEqual(["alpha"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void Up_WithoutACurrentRow_SelectsTheLastRow()
	{
		using TreeListTestHost host = CreateHost();

		_ = host.Controller.HandleKey(TreeListKeyKind.Up, InputModifiers.None, 10);

		Assert.AreEqual(3, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void DownAndUp_MoveTheSelectionByOneRow()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		_ = host.Controller.HandleKey(TreeListKeyKind.Down, InputModifiers.None, 10);
		Assert.AreEqual(2, host.Controller.CurrentRowIndex);

		_ = host.Controller.HandleKey(TreeListKeyKind.Up, InputModifiers.None, 10);
		_ = host.Controller.HandleKey(TreeListKeyKind.Up, InputModifiers.None, 10);

		Assert.AreEqual(0, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void Down_AtTheLastRow_StaysThere()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(3, InputModifiers.None);

		_ = host.Controller.HandleKey(TreeListKeyKind.Down, InputModifiers.None, 10);

		Assert.AreEqual(3, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void HomeEndAndPages_JumpByTheGivenPageSize()
	{
		using TreeListTestHost host = CreateHost();

		_ = host.Controller.HandleKey(TreeListKeyKind.End, InputModifiers.None, 2);
		Assert.AreEqual(3, host.Controller.CurrentRowIndex);

		_ = host.Controller.HandleKey(TreeListKeyKind.PageUp, InputModifiers.None, 2);
		Assert.AreEqual(1, host.Controller.CurrentRowIndex);

		_ = host.Controller.HandleKey(TreeListKeyKind.PageDown, InputModifiers.None, 5);
		Assert.AreEqual(3, host.Controller.CurrentRowIndex);

		_ = host.Controller.HandleKey(TreeListKeyKind.Home, InputModifiers.None, 2);
		Assert.AreEqual(0, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void ShiftDown_ExtendsTheSelectionFromTheAnchor()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		_ = host.Controller.HandleKey(TreeListKeyKind.Down, InputModifiers.Shift, 10);
		_ = host.Controller.HandleKey(TreeListKeyKind.Down, InputModifiers.Shift, 10);

		Assert.AreSequenceEqual(["apple", "banana", "cherry"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void ControlDown_MovesTheCurrentRowAndKeepsTheSelection()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		_ = host.Controller.HandleKey(TreeListKeyKind.Down, InputModifiers.Primary, 10);

		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
		Assert.AreSequenceEqual(["apple"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void ControlSpace_TogglesTheSelectionOfTheCurrentRow()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);
		_ = host.Controller.HandleKey(TreeListKeyKind.Down, InputModifiers.Primary, 10);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Space, InputModifiers.Primary, 10));

		Assert.AreSequenceEqual(["apple", "banana"], [.. host.Controller.SelectedKeys]);
		Assert.IsFalse(host.Controller.HandleKey(TreeListKeyKind.Space, InputModifiers.None, 10));
	}

	[TestMethod]
	public async Task Right_ExpandsACollapsedRowThenMovesToItsFirstChild()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(0, InputModifiers.None);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Right, InputModifiers.None, 10));
		await host.Controller.ExpandAsync("alpha");

		Assert.AreEqual(0, host.Controller.CurrentRowIndex);
		Assert.AreEqual(6, host.Controller.RowCount);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Right, InputModifiers.None, 10));
		Assert.AreEqual(1, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public async Task Left_CollapsesAnExpandedRowThenMovesToTheParent()
	{
		using TreeListTestHost host = CreateHost();
		await host.Controller.ExpandAsync("alpha");
		host.Controller.SelectRow(1, InputModifiers.None);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Left, InputModifiers.None, 10));
		Assert.AreEqual(0, host.Controller.CurrentRowIndex);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Left, InputModifiers.None, 10));
		Assert.AreEqual(4, host.Controller.RowCount);
		Assert.IsFalse(host.Controller.HandleKey(TreeListKeyKind.Left, InputModifiers.None, 10));
	}

	[TestMethod]
	public async Task ExpandSubtree_OpensEveryLevelBelowTheCurrentRow()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(0, InputModifiers.None);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.ExpandSubtree, InputModifiers.None, 10));
		await host.Controller.ExpandSubtreeAsync("alpha");

		Assert.AreEqual(7, host.Controller.RowCount);
	}

	[TestMethod]
	public void SelectAll_SelectsEveryVisibleRow()
	{
		using TreeListTestHost host = CreateHost();

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.SelectAll, InputModifiers.Primary, 10));

		Assert.AreEqual(4, host.Controller.SelectedCount);
	}

	[TestMethod]
	public void Enter_RaisesActivatedWithTheSelectedKeys()
	{
		using TreeListTestHost host = CreateHost();
		List<string> activated = [];
		host.Controller.ItemsActivated += (object? _, ItemsActivatedEventArgs<string> args) => activated.AddRange(args.Keys);

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.Shift);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Enter, InputModifiers.None, 10));

		Assert.AreSequenceEqual(["apple", "banana"], activated);
	}

	[TestMethod]
	public void ActivateRow_RaisesActivatedForThatRow()
	{
		using TreeListTestHost host = CreateHost();
		List<string> activated = [];
		host.Controller.ItemsActivated += (object? _, ItemsActivatedEventArgs<string> args) => activated.AddRange(args.Keys);

		host.Controller.ActivateRow(2);

		Assert.AreSequenceEqual(["banana"], activated);
	}

	[TestMethod]
	public async Task Delete_RaisesDeleteRequestedWithoutTheDescendantsOfASelectedItem()
	{
		using TreeListTestHost host = CreateHost();
		await host.Controller.ExpandAsync("alpha");
		List<string> requested = [];
		host.Controller.DeleteRequested += (object? _, DeleteRequestedEventArgs<string> args) => requested.AddRange(args.Keys);

		host.Controller.SelectRow(0, InputModifiers.None);
		host.Controller.SelectRow(1, InputModifiers.Primary);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Delete, InputModifiers.None, 10));

		Assert.AreSequenceEqual(["alpha"], requested);
	}

	[TestMethod]
	public void Rename_BeginsTheEditOfTheCurrentRow()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Rename, InputModifiers.None, 10));

		Assert.AreEqual(1, host.Controller.Edit?.RowIndex);
	}

	[TestMethod]
	public void Escape_CancelsTheEditAndOtherwiseIsNotUsed()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);
		Assert.IsFalse(host.Controller.HandleKey(TreeListKeyKind.Escape, InputModifiers.None, 10));
		_ = host.Controller.HandleKey(TreeListKeyKind.Rename, InputModifiers.None, 10);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Escape, InputModifiers.None, 10));

		Assert.IsNull(host.Controller.Edit);
	}

	[TestMethod]
	public void TypeAhead_JumpsToTheNextRowThatStartsWithTheText()
	{
		using TreeListTestHost host = CreateHost();

		Assert.IsTrue(host.Controller.HandleTextInput("b"));

		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void TypeAhead_RepeatingOneCharacter_CyclesThroughTheMatches()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(0, InputModifiers.None);

		_ = host.Controller.HandleTextInput("a");
		Assert.AreEqual(1, host.Controller.CurrentRowIndex);

		_ = host.Controller.HandleTextInput("a");
		Assert.AreEqual(0, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void TypeAhead_ALongerPrefix_NarrowsTheMatch()
	{
		using TreeListTestHost host = CreateHost();

		_ = host.Controller.HandleTextInput("a");
		_ = host.Controller.HandleTextInput("p");

		Assert.AreEqual(1, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void TypeAhead_AfterAPause_StartsANewPrefix()
	{
		FakeTimeProvider clock = new();
		using TreeListTestHost host = CreateHost(clock);

		_ = host.Controller.HandleTextInput("b");
		clock.Advance(TimeSpan.FromSeconds(2));
		_ = host.Controller.HandleTextInput("c");

		Assert.AreEqual(3, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void TypeAhead_WithoutAMatch_ReturnsFalse()
	{
		using TreeListTestHost host = CreateHost();
		Assert.IsFalse(host.Controller.HandleTextInput("z"));
	}
}
