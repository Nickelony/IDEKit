using System.Diagnostics;

namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerFilterTests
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

	[TestMethod]
	public void AText_KeepsTheRowsThatMatchAndTheirAncestors_ExpandedToShowThem()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("a.");

		Assert.AreSequenceEqual(["src", "  core", "    a.cs", "  tests", "    a.test.cs"], host.Layout());

		TreeListRow[] rows = [.. host.Controller.GetRows(0, host.Controller.RowCount)];

		Assert.IsTrue(rows[0].IsExpandable && rows[0].IsExpanded);
		Assert.IsTrue(rows[1].IsExpandable && rows[1].IsExpanded);
		Assert.IsFalse(rows[2].IsExpandable);
	}

	[TestMethod]
	public void TheMatch_IgnoresCase_AndFindsTheTextAnywhereInTheLabel()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("EADM");

		Assert.AreSequenceEqual(["docs", "  readme"], host.Layout());
	}

	[TestMethod]
	public void AMatchingFolder_ShowsOnlyTheDescendantsThatMatchToo()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("docs");

		Assert.AreSequenceEqual(["docs"], host.Layout());
		Assert.IsFalse(host.Controller.GetRows(0, 1)[0].IsExpandable);
	}

	[TestMethod]
	public void TheFilter_LooksIntoFoldersThatWereNeverExpanded()
	{
		using TreeListTestHost host = CreateHost();

		Assert.AreEqual(3, host.Controller.RowCount);

		host.Controller.SetFilterText("b.cs");

		Assert.AreSequenceEqual(["src", "  core", "    b.cs"], host.Layout());
	}

	[TestMethod]
	public async Task ClearingTheFilter_RestoresTheExpandStateAndTheSelectionFromBefore()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("docs");
		host.Controller.SelectKeys(["readme"]);

		string[] before = host.Layout();

		host.Controller.SetFilterText("a.cs");

		Assert.AreSequenceEqual(["src", "  core", "    a.cs"], host.Layout());
		Assert.AreEqual(0, host.Controller.SelectedCount);

		host.Controller.ClearFilter();

		Assert.AreSequenceEqual(before, host.Layout());
		Assert.AreSequenceEqual(["readme"], [.. host.Controller.SelectedKeys]);

		Assert.IsNull(host.Controller.FilterText);
	}

	[TestMethod]
	public void AnEmptyText_KeepsEveryRowAndTheBoxOpen()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("core");
		host.Controller.SetFilterText(string.Empty);

		Assert.AreSequenceEqual(["src", "docs", "license"], host.Layout());
		Assert.AreEqual(string.Empty, host.Controller.FilterText);
	}

	[TestMethod]
	public void ATextWithNoMatch_LeavesNoRows()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("zzz");

		Assert.AreEqual(0, host.Controller.RowCount);
		Assert.IsEmpty(host.Controller.GetRows(0, 10));
		Assert.IsFalse(host.Controller.HandleKey(TreeListKeyKind.Down, InputModifiers.None, pageSize: 5));
	}

	[TestMethod]
	public void TheFilterKey_OpensTheBox_AndEscapeClosesItAndShowsEveryRow()
	{
		using TreeListTestHost host = CreateHost();

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Filter, InputModifiers.Primary, pageSize: 5));
		Assert.AreEqual(string.Empty, host.Controller.FilterText);

		host.Controller.SetFilterText("readme");

		Assert.AreEqual(2, host.Controller.RowCount);
		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Escape, InputModifiers.None, pageSize: 5));
		Assert.IsNull(host.Controller.FilterText);
		Assert.AreEqual(3, host.Controller.RowCount);
	}

	[TestMethod]
	public void Escape_WithNoFilterAndNoEdit_IsNotUsed()
	{
		using TreeListTestHost host = CreateHost();
		Assert.IsFalse(host.Controller.HandleKey(TreeListKeyKind.Escape, InputModifiers.None, pageSize: 5));
	}

	[TestMethod]
	public void TheKeys_WalkTheFilteredRows_AndTheArrowsKeepTheExpandedLook()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("a.");
		host.Controller.SelectRow(0, InputModifiers.None);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Right, InputModifiers.None, pageSize: 5));
		Assert.AreEqual(1, host.Controller.CurrentRowIndex);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Down, InputModifiers.None, pageSize: 5));
		Assert.AreEqual(2, host.Controller.CurrentRowIndex);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Left, InputModifiers.None, pageSize: 5));
		Assert.AreEqual(1, host.Controller.CurrentRowIndex);

		// A node with kept descendants is shown expanded, so the left key walks to the parent instead of collapsing it.
		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Left, InputModifiers.None, pageSize: 5));
		Assert.AreEqual(0, host.Controller.CurrentRowIndex);
		Assert.AreEqual(5, host.Controller.RowCount);
	}

	[TestMethod]
	public void ToggleRow_AndTheSubtreeKey_ChangeNothingWhileTheFilterShows()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("a.");
		host.Controller.ToggleRow(1);
		_ = host.Controller.HandleKey(TreeListKeyKind.ExpandSubtree, InputModifiers.None, pageSize: 5);

		Assert.AreEqual(5, host.Controller.RowCount);

		host.Controller.ClearFilter();

		Assert.AreSequenceEqual(["src", "docs", "license"], host.Layout());
	}

	[TestMethod]
	public void SelectAll_AndRangeSelection_TakeOnlyTheVisibleRows()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("a.");

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.SelectAll, InputModifiers.Primary, pageSize: 5));
		Assert.AreSequenceEqual(["src", "core", "a.cs", "tests", "a.test.cs"], [.. host.Controller.SelectedKeys]);

		host.Controller.ClearFilter();

		Assert.AreEqual(1, host.Controller.SelectedCount);
		Assert.AreSequenceEqual(["src"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void ASelectedRowTheFilterHides_IsNeitherCountedNorDeleted()
	{
		using TreeListTestHost host = CreateHost();
		List<string> deleted = [];

		host.Controller.DeleteRequested += (_, args) => deleted.AddRange(args.Keys);
		host.Controller.SelectKeys(["license"]);
		host.Controller.SetFilterText("readme");

		Assert.AreEqual(0, host.Controller.SelectedCount);
		Assert.IsEmpty(host.Controller.GetSelectedRows());

		host.Controller.SelectRow(1, InputModifiers.None);
		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Delete, InputModifiers.None, pageSize: 5));

		Assert.AreSequenceEqual(["readme"], deleted);
	}

	[TestMethod]
	public void TheCurrentRow_MovesToTheFirstMatch_WhenTheFilterHidesIt_WithoutChangingTheSelection()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(2, InputModifiers.None);
		host.Controller.SetFilterText("readme");

		// Rows: docs(0), readme(1). The first match is the readme and not the folder above it.
		Assert.AreEqual(1, host.Controller.CurrentRowIndex);
		Assert.AreEqual(0, host.Controller.SelectedCount);

		host.Controller.ClearFilter();

		Assert.AreSequenceEqual(["license"], [.. host.Controller.SelectedKeys]);
		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void TheCurrentRow_StaysWhereTheUserMovedItInTheFilter_AndItsFoldersOpenWhenTheFilterClears()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(2, InputModifiers.None);
		host.Controller.SetFilterText("a.");

		// Rows: src(0), core(1), a.cs(2), tests(3), a.test.cs(4). The first match, a.cs, took the focus; Down moves it to tests.
		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Down, InputModifiers.None, pageSize: 5));

		host.Controller.ClearFilter();

		Assert.AreEqual(host.Controller.FindRowIndex("tests"), host.Controller.CurrentRowIndex);
		Assert.IsGreaterThanOrEqualTo(0, host.Controller.CurrentRowIndex);

		Assert.Contains("tests", host.Labels());
		Assert.DoesNotContain("a.cs", host.Labels());
	}

	[TestMethod]
	public void TypeAhead_JumpsWithinTheFilteredRows()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("a.");

		Assert.IsTrue(host.Controller.HandleTextInput("t"));
		Assert.AreEqual(3, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void ARename_InTheFilteredRows_OpensTheBoxOnTheRowAsFiltered()
	{
		using TreeListTestHost host = CreateHost(new ScriptedEditPolicy());

		host.Controller.SetFilterText("readme");
		host.Controller.SelectRow(1, InputModifiers.None);

		Assert.IsTrue(host.Controller.BeginRename());
		Assert.AreEqual(1, host.Controller.Edit?.RowIndex);
	}

	[TestMethod]
	public async Task ANewItem_ClearsTheFilter_BecauseTheNewRowSitsInTheUnfilteredTree()
	{
		using TreeListTestHost host = CreateHost(new ScriptedEditPolicy());

		host.Controller.SetFilterText("readme");

		Assert.IsTrue(await host.Controller.BeginCreateAsync("docs", isContainer: false));

		Assert.IsNull(host.Controller.FilterText);
		Assert.IsNotNull(host.Controller.Edit);
	}

	[TestMethod]
	public void AChangeOfTheSource_ShowsInTheFilteredRows()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("readme");

		host.Roots[1].Children.Add(new FakeNode("readme2"));
		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>("docs"));

		Assert.AreSequenceEqual(["docs", "  readme", "  readme2"], host.Layout());
	}

	[TestMethod]
	public void ARenamedItem_FallsOutOfTheFilter_WhenItsNewNameNoLongerMatches()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("readme");

		host.Roots[1].Children[0].Name = "notes";
		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>("docs"));

		Assert.AreEqual(0, host.Controller.RowCount);
	}

	[TestMethod]
	public void TheSubtreeRowCount_AndTheEndingAncestors_ReadTheFilteredRows()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SetFilterText("a.");

		Assert.AreEqual(5, host.Controller.GetSubtreeRowCount(0));
		Assert.AreEqual(2, host.Controller.GetSubtreeRowCount(1));

		Assert.AreSequenceEqual(["tests", "src"], [.. host.Controller.GetEndingAncestors(4).Select(ancestor => (string)ancestor.Key)]);
	}

	[TestMethod]
	public void EveryStateChange_IsAnnounced()
	{
		using TreeListTestHost host = CreateHost();
		int before = host.StateChangedCount;

		host.Controller.BeginFilter();
		host.Controller.SetFilterText("a");
		host.Controller.ClearFilter();

		Assert.IsGreaterThanOrEqualTo(before + 3, host.StateChangedCount);
	}

	[TestMethod]
	public void SetFilterText_Null_Throws()
	{
		using TreeListTestHost host = CreateHost();
		Assert.ThrowsExactly<ArgumentNullException>(() => host.Controller.SetFilterText(null!));
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public void AFilter_OverATenThousandRowTree_AnswersWithinAFrame()
	{
		FakeNode[] folders =
		[
			.. Enumerable
				.Range(0, 100)
				.Select(folder =>
					TreeListTestHost.Folder(
						$"folder{folder}",
						[.. Enumerable.Range(0, 99).Select(file => TreeListTestHost.File($"file{folder}-{file}"))]
					)
				),
		];

		using TreeListTestHost host = new(folders);

		// The first text reads every folder into the tree; the later ones filter what is loaded.
		host.Controller.SetFilterText("file7-");

		Assert.AreEqual(100, host.Controller.RowCount);

		TimeSpan best = TimeSpan.MaxValue;

		for (int run = 0; run < 5; run++)
		{
			var watch = Stopwatch.StartNew();

			host.Controller.SetFilterText($"file{run}-5");
			int count = host.Controller.GetRows(0, 30).Count;

			watch.Stop();

			Assert.IsGreaterThan(0, count);
			best = watch.Elapsed < best ? watch.Elapsed : best;
		}

		Assert.IsLessThan(TimeSpan.FromMilliseconds(16.0), best, $"A filter answers in {best.TotalMilliseconds:F1} ms.");
	}
}
