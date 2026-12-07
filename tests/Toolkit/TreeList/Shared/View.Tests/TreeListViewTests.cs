#if AVALONIA
using Avalonia.Automation;
using Element = Avalonia.Controls.Control;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows.Automation;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the tree list view in its toolkit package: the rows it realizes, its scrolling, clicks, keys,
/// rename box and drag and drop.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TreeListViewTests
{
	private static FakeViewNode[] Flat(int count) => [.. Enumerable.Range(0, count).Select(index => new FakeViewNode($"item{index}"))];

	private static FakeViewNode[] Tree()
	{
		return
		[
			new FakeViewNode("src", new FakeViewNode("a.cs"), new FakeViewNode("b.cs")),
			new FakeViewNode("docs", new FakeViewNode("readme")),
			new FakeViewNode("license"),
		];
	}

	[TestMethod]
	public void Constructor_NullController_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new TreeListView(null!));

	[TestMethod]
	public void ALongList_RealizesOnlyTheRowsOfTheViewport()
	{
		using ViewTestHost host = new(Flat(100_000));

		Assert.IsLessThanOrEqualTo(7, host.View.RealizedRowCount);
		Assert.AreEqual(0, host.View.FirstVisibleRow);
		Assert.AreEqual(5, host.View.VisibleRowCount);
	}

	[TestMethod]
	public void TheWheel_ScrollsByThreeRowsAndStopsAtTheEnds()
	{
		using ViewTestHost host = new(Flat(40));

		host.View.HandleWheel(1);

		Assert.AreEqual(3 * ViewTestHost.RowHeight, host.View.ScrollOffset);
		Assert.AreEqual(3, host.View.FirstVisibleRow);

		host.View.HandleWheel(-5);
		Assert.AreEqual(0.0, host.View.ScrollOffset);

		host.View.HandleWheel(1000);
		Assert.AreEqual((40 * ViewTestHost.RowHeight) - 110.0, host.View.ScrollOffset);
	}

	[TestMethod]
	public void APress_OnARow_SelectsItAndMakesItCurrent()
	{
		using ViewTestHost host = new(Flat(10));

		host.Press(2);
		host.Release(2);

		Assert.AreEqual(1, host.Controller.SelectedCount);
		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void ASecondaryPress_OnAnUnselectedRow_SelectsIt_AndOnASelectedRowKeepsTheSelection()
	{
		using ViewTestHost host = new(Flat(10));

		host.Press(1);
		host.Release(1);
		host.Press(3, InputModifiers.Primary);
		host.Release(3, InputModifiers.Primary);

		host.View.HandlePressed(
			new TreeListPointerInput(X: 100.0, Y: ViewTestHost.RowY(1), Modifiers: InputModifiers.None, IsPrimary: false, ClickCount: 1, Source: null)
		);

		Assert.AreSequenceEqual(
			["item1", "item3"],
			[.. host.Controller.SelectedKeys],
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);

		host.View.HandlePressed(
			new TreeListPointerInput(X: 100.0, Y: ViewTestHost.RowY(5), Modifiers: InputModifiers.None, IsPrimary: false, ClickCount: 1, Source: null)
		);

		Assert.AreSequenceEqual(["item5"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void APress_WithPrimary_TogglesARow()
	{
		using ViewTestHost host = new(Flat(10));
		host.Press(1);
		host.Release(1);

		host.Press(3, InputModifiers.Primary);
		host.Release(3, InputModifiers.Primary);
		host.Press(1, InputModifiers.Primary);
		host.Release(1, InputModifiers.Primary);

		Assert.AreSequenceEqual(["item3"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void APress_OnEmptySpace_ClearsTheSelection()
	{
		using ViewTestHost host = new(Flat(2));
		host.Press(0);
		host.Release(0);

		host.View.HandlePressed(ViewTestHost.Pointer(100.0, ViewTestHost.RowY(4)));

		Assert.AreEqual(0, host.Controller.SelectedCount);
	}

	[TestMethod]
	public void APress_OnTheExpander_TogglesTheRowWithoutSelectingIt()
	{
		using ViewTestHost host = new(Tree());

		host.Press(0, x: 5.0);
		host.Release(0);

		Assert.AreEqual(5, host.Controller.RowCount);
		Assert.AreEqual(0, host.Controller.SelectedCount);
	}

	[TestMethod]
	public void ADoublePress_OnARow_ActivatesIt()
	{
		using ViewTestHost host = new(Tree());
		List<string> activated = [];
		host.Controller.ItemsActivated += (object? _, ItemsActivatedEventArgs<string> args) => activated.AddRange(args.Keys);

		host.Press(2, clicks: 2);

		Assert.AreSequenceEqual(["license"], activated);
	}

	[TestMethod]
	public void TheDownKey_MovesTheCurrentRowAndScrollsItIntoView()
	{
		using ViewTestHost host = new(Flat(40));
		host.Press(0);
		host.Release(0);

		for (int step = 0; step < 8; step++)
			Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Down, Text: null, InputModifiers.None)));

		Assert.AreEqual(8, host.Controller.CurrentRowIndex);
		Assert.IsGreaterThan(0.0, host.View.ScrollOffset);
		Assert.IsLessThanOrEqualTo(9, host.View.FirstVisibleRow + host.View.VisibleRowCount);
	}

	[TestMethod]
	public void ExpandingAFolder_KeepsTheViewWhereItIs_WhileTheCurrentRowStaysOutsideIt()
	{
		FakeViewNode[] roots = [new FakeViewNode("src", new FakeViewNode("a.cs"), new FakeViewNode("b.cs"), new FakeViewNode("c.cs")), .. Flat(40)];

		using ViewTestHost host = new(roots);

		host.Controller.SelectRow(31, InputModifiers.None);
		host.View.HandleWheel(-1000);

		Assert.AreEqual(0.0, host.View.ScrollOffset);
		Assert.AreEqual(31, host.Controller.CurrentRowIndex);

		host.Controller.ToggleRow(0);

		Assert.AreEqual(34, host.Controller.CurrentRowIndex, "The rows of the folder lie above the current row.");
		Assert.AreEqual(0.0, host.View.ScrollOffset, "A row that moved with the rows above it is no reason to scroll.");
	}

	[TestMethod]
	public void TypedText_JumpsToTheMatchingRow()
	{
		using ViewTestHost host = new(Tree());

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(Key: null, "l", InputModifiers.None)));

		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void TheRenameKey_OpensTheBoxOverTheCurrentRowAndCancelClosesIt()
	{
		using ViewTestHost host = new(Tree());
		host.Press(2);
		host.Release(2);

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Rename, Text: null, InputModifiers.None)));
		Assert.IsTrue(host.View.IsRenameOpen);
		Assert.AreEqual(2, host.Controller.Edit?.RowIndex);

		host.Controller.CancelEdit();

		Assert.IsFalse(host.View.IsRenameOpen);
	}

	// The text a person finishes with an input method editor, spelled without a literal so the file stays plain ASCII.
	private static readonly string Finished = char.ConvertFromUtf32(0x4F60) + char.ConvertFromUtf32(0x597D);

	// A toolkit may raise the change of the text after the call that set it, so a test that waits for a validation pumps the dispatcher.
	private static void Type(ViewTestHost host, string text) => host.View.RenameBox.EditBox.Text = text;

	private static void OpenRename(ViewTestHost host, int row)
	{
		host.Press(row);
		host.Release(row);

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Rename, Text: null, InputModifiers.None)));
		host.EditPolicy.Validated.Clear();
	}

	[TestMethod]
	public void TheRenameBox_ValidatesWhatIsTyped_ButNotTheUnfinishedTextOfAComposition()
	{
		using ViewTestHost host = new(Tree());
		OpenRename(host, 2);

		Type(host, "lic");
		DispatcherTestHelpers.PumpUntil(() => host.EditPolicy.Validated.Contains("lic"));
		host.EditPolicy.Validated.Clear();

		host.View.RenameBox.HandleCompositionChanged(true);

		Type(host, "n");
		Type(host, "ni");

		Assert.IsTrue(host.View.RenameBox.IsComposing);
		Assert.IsEmpty(host.EditPolicy.Validated);
		Assert.AreEqual("lic", host.Controller.Edit?.Text);

		Type(host, Finished);
		host.View.RenameBox.HandleCompositionChanged(false);
		DispatcherTestHelpers.PumpUntil(() => host.Controller.Edit?.Text == Finished);

		Assert.AreSequenceEqual([Finished], [.. host.EditPolicy.Validated.Distinct()]);
		Assert.IsFalse(host.View.RenameBox.IsComposing);
	}

	[TestMethod]
	public void EnterEscapeAndTheSelectionKey_DuringAComposition_ReachTheInputMethodEditorAndChangeNothing()
	{
		using ViewTestHost host = new(Tree());
		OpenRename(host, 2);

		NameSelectionRange selection = host.Controller.Edit!.Selection;

		host.View.RenameBox.HandleCompositionChanged(true);

		Assert.IsFalse(host.View.RenameBox.HandleKey(TreeListEditBoxKind.Enter));
		Assert.IsFalse(host.View.RenameBox.HandleKey(TreeListEditBoxKind.Escape));
		Assert.IsFalse(host.View.RenameBox.HandleKey(TreeListEditBoxKind.CycleSelection));

		Assert.IsTrue(host.View.IsRenameOpen);
		Assert.IsEmpty(host.EditPolicy.Committed);
		Assert.AreEqual(selection, host.Controller.Edit!.Selection);
	}

	[TestMethod]
	public void Enter_AfterAComposition_CommitsTheFinishedTextOnly()
	{
		using ViewTestHost host = new(Tree());
		OpenRename(host, 2);

		host.View.RenameBox.HandleCompositionChanged(true);

		Type(host, "ni");
		Type(host, Finished);

		host.View.RenameBox.HandleCompositionChanged(false);

		Assert.IsTrue(host.View.RenameBox.HandleKey(TreeListEditBoxKind.Enter));
		DispatcherTestHelpers.PumpUntil(() => host.EditPolicy.Committed.Count == 1);

		Assert.AreSequenceEqual([Finished], host.EditPolicy.Committed);
		Assert.IsFalse(host.View.IsRenameOpen);
	}

	[TestMethod]
	public void ACompositionThatEndsWithTheBoxClosed_LeavesNoCompositionForTheNextRename()
	{
		using ViewTestHost host = new(Tree());
		OpenRename(host, 2);

		host.View.RenameBox.HandleCompositionChanged(true);
		host.Controller.CancelEdit();

		Assert.IsFalse(host.View.RenameBox.IsComposing);

		OpenRename(host, 1);

		Assert.IsTrue(host.View.RenameBox.HandleKey(TreeListEditBoxKind.Escape));
		Assert.IsFalse(host.View.IsRenameOpen);
	}

	[TestMethod]
	public void TheFilterKey_ShowsTheBox_AndTheTextOfTheBoxFiltersTheRows()
	{
		using ViewTestHost host = new(Tree());

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Filter, Text: null, InputModifiers.Primary)));
		Assert.IsTrue(host.View.FilterBox.IsOpen);
		Assert.AreEqual(string.Empty, host.Controller.FilterText);

		host.View.FilterBox.FilterBox.Text = "readme";
		DispatcherTestHelpers.PumpUntil(() => host.Controller.FilterText == "readme");

		Assert.AreEqual(2, host.Controller.RowCount);
		Assert.AreEqual(2, host.View.RealizedRowCount);
	}

	[TestMethod]
	public void TheNamesOfTheListAndOfTheFilterBox_AreTheOptionsOfTheController()
	{
		using ViewTestHost defaults = new(Tree());

		Assert.AreEqual("Tree list", ReadName(defaults.View));
		Assert.AreEqual("Filter", ReadName(defaults.View.FilterBox.FilterBox));

		using ViewTestHost named = new(
			Tree(),

			options: TreeListControllerOptions.Default with
			{
				AccessibleName = "Baum",
				FilterAccessibleName = "Suche",
			}
		);

		Assert.AreEqual("Baum", ReadName(named.View));
		Assert.AreEqual("Suche", ReadName(named.View.FilterBox.FilterBox));
	}

	private static string? ReadName(Element element) => AutomationProperties.GetName(element);

	[TestMethod]
	public void EscapeInTheFilterBox_ClosesItAndShowsEveryRowAgain()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.SetFilterText("readme");

		Assert.IsTrue(host.View.FilterBox.IsOpen);
		Assert.IsTrue(host.View.FilterBox.HandleKey(TreeListEditBoxKind.Escape));
		Assert.IsFalse(host.View.FilterBox.IsOpen);
		Assert.IsNull(host.Controller.FilterText);
		Assert.AreEqual(3, host.Controller.RowCount);
	}

	[TestMethod]
	public void AFilterTheControllerSets_ShowsItsTextInTheBox()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.SetFilterText("lic");

		Assert.IsTrue(host.View.FilterBox.IsOpen);
		Assert.AreEqual("lic", host.View.FilterBox.FilterBox.Text);
	}

	[TestMethod]
	public void TheOpenFilterBox_TakesABandAboveTheRows_SoNoRowHidesBehindItInANarrowList()
	{
		using ViewTestHost host = new(Flat(10), width: 120.0);
		Element canvas = host.View.CanvasPart!;

		Assert.AreEqual(0.0, host.TopOf(canvas));

		host.Controller.BeginFilter();
		host.UpdateLayout();
		host.View.Refresh();

		Element box = host.View.FilterBox.FilterBox;
		double boxBottom = host.TopOf(box) + ViewTestHost.HeightOf(box);

		Assert.IsTrue(host.View.FilterBox.IsOpen);
		Assert.IsGreaterThanOrEqualTo(ViewTestHost.RowHeight, ViewTestHost.HeightOf(box));
		Assert.IsGreaterThanOrEqualTo(boxBottom, host.TopOf(canvas));
		Assert.IsGreaterThanOrEqualTo(boxBottom, host.TopOf(host.View.RealizedRows.First()));
		Assert.IsLessThanOrEqualTo(120.0, host.RightOf(box));

		host.Press(row: 0);

		Assert.AreEqual(1, host.Controller.SelectedCount);
		Assert.AreEqual(0, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void TheFilterBox_GivesTheBandBackWhenItCloses()
	{
		using ViewTestHost host = new(Flat(10), width: 120.0);

		host.Controller.BeginFilter();
		host.UpdateLayout();
		host.View.Refresh();

		Assert.IsGreaterThan(0.0, host.TopOf(host.View.CanvasPart!));

		host.Controller.ClearFilter();
		host.UpdateLayout();
		host.View.Refresh();

		Assert.AreEqual(0.0, host.TopOf(host.View.CanvasPart!));
		Assert.AreEqual(0.0, host.TopOf(host.View.RealizedRows.First()));
	}

	[TestMethod]
	public void TheFilterBox_HoldsTheFilterBackWhileACompositionRuns()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.BeginFilter();
		host.View.FilterBox.HandleCompositionChanged(true);

		host.View.FilterBox.FilterBox.Text = "l";
		host.View.FilterBox.FilterBox.Text = "li";

		Assert.AreEqual(string.Empty, host.Controller.FilterText);

		host.View.FilterBox.FilterBox.Text = "lic";
		host.View.FilterBox.HandleCompositionChanged(false);

		Assert.AreEqual("lic", host.Controller.FilterText);
		Assert.AreEqual(1, host.Controller.RowCount);
	}

	[TestMethod]
	public void EscapeAndEnterInTheFilterBox_DuringAComposition_ReachTheInputMethodEditor()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.SetFilterText("lic");
		host.View.FilterBox.HandleCompositionChanged(true);

		Assert.IsFalse(host.View.FilterBox.HandleKey(TreeListEditBoxKind.Escape));
		Assert.IsFalse(host.View.FilterBox.HandleKey(TreeListEditBoxKind.Enter));
		Assert.AreEqual("lic", host.Controller.FilterText);
	}

	[TestMethod]
	public void AKeyPress_WhileTheRenameBoxIsOpen_IsLeftToTheBox()
	{
		using ViewTestHost host = new(Tree());
		host.Press(2);
		host.Release(2);
		_ = host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Rename, Text: null, InputModifiers.None));

		Assert.IsFalse(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Down, Text: null, InputModifiers.None)));
	}

	[TestMethod]
	public void ADrag_PastTheThreshold_StartsTheDragOfTheSystemWithTheSelectedRows()
	{
		SystemDragRequest? seen = null;

		using ViewTestHost host = new(
			Flat(10),

			startDragAsync: request =>
			{
				seen = request;
				return Task.FromResult(TransferEffects.None);
			}
		);

		host.Press(3);
		host.View.HandleMoved(ViewTestHost.Pointer(100.0, ViewTestHost.RowY(3) + 40.0));

		Assert.IsNotNull(seen);
		Assert.AreSequenceEqual(["item3"], [.. seen.Session.Keys]);

		// The drag ended at once, so the hub reads the descriptor as one of a session that is over.
		Assert.AreEqual("view-nodes", host.Hub.ReadPayload(seen.DescriptorText, [], null).ForeignSourceKind);
	}

	[TestMethod]
	public void ADisposedView_StartsNoDrag_AndReportsNoFault()
	{
		bool started = false;

		using ViewTestHost host = new(
			Flat(10),

			startDragAsync: _ =>
			{
				started = true;
				return Task.FromResult(TransferEffects.None);
			}
		);

		host.Press(3);
		host.View.Dispose();
		host.View.HandleMoved(ViewTestHost.Pointer(100.0, ViewTestHost.RowY(3) + 40.0));

		Assert.IsFalse(started);
		Assert.IsEmpty(host.Faults);
		Assert.IsNull(host.Hub.Active, "A view that was disposed begins no session.");
	}

	[TestMethod]
	public void AMove_WithinTheThreshold_StartsNoDrag()
	{
		bool started = false;

		using ViewTestHost host = new(
			Flat(10),

			startDragAsync: _ =>
			{
				started = true;
				return Task.FromResult(TransferEffects.None);
			}
		);

		host.Press(3);
		host.View.HandleMoved(ViewTestHost.Pointer(101.0, ViewTestHost.RowY(3) + 1.0));

		Assert.IsFalse(started);
	}

	[TestMethod]
	public void ADragFromOneViewToAnother_DropsTheItemsAndTellsTheSourceTheResult()
	{
		DragHub hub = new();
		ViewTestHost? source = null;
		ViewTestHost target = new([new FakeViewNode("existing")], hub);
		Task<TransferResult>? completion = null;

		source = new ViewTestHost(
			Flat(5),
			hub,

			startDragAsync: request =>
			{
				completion = request.Session.Completion;

				DropInput over = new(
					DescriptorText: request.DescriptorText,
					FilePaths: [],
					Text: null,
					X: 100.0,
					Y: ViewTestHost.RowY(0),
					Modifiers: InputModifiers.None,
					AllowedEffects: TransferEffects.Move | TransferEffects.Copy
				);

				TransferEffects effect = target.View.HandleDragOver(over);
				TransferEffects dropped = target.View.HandleDrop(over);

				Assert.AreEqual(TransferEffects.Move, effect);
				return Task.FromResult(dropped);
			}
		);

		using (source)
		using (target)
		{
			source.Press(2);
			source.View.HandleMoved(ViewTestHost.Pointer(100.0, ViewTestHost.RowY(2) + 50.0));

			DispatcherTestHelpers.PumpUntil(() => target.Policy.Dropped.Count == 1 || source.Faults.Count > 0 || target.Faults.Count > 0);

			Assert.IsEmpty(
				source.Faults.Concat(target.Faults),
				string.Join("; ", source.Faults.Concat(target.Faults).Select(fault => fault.Message))
			);

			DispatcherTestHelpers.PumpUntil(() => completion!.IsCompleted);

			TransferResult result = completion!.Result;

			Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
			Assert.HasCount(1, target.Policy.Dropped);
			Assert.AreEqual("item2", target.Policy.Dropped[0].Payload.Session?.Keys[0]);
			Assert.HasCount(1, source.Policy.Completed);
			Assert.IsEmpty(source.Faults);
		}
	}

	[TestMethod]
	public void ADragOver_ShowsTheDropIndicatorOfTheCoordinator()
	{
		using ViewTestHost host = new(Tree());

		DropInput over = new(
			DescriptorText: null,
			FilePaths: ["C:\\x.txt"],
			Text: null,
			X: 100.0,
			Y: ViewTestHost.RowY(0),
			Modifiers: InputModifiers.None,
			AllowedEffects: TransferEffects.Move | TransferEffects.Copy
		);

		TransferEffects effect = host.View.HandleDragOver(over);

		Assert.AreEqual(TransferEffects.Move, effect & TransferEffects.Move);
		Assert.AreEqual(DropIndicatorKind.Item, host.Coordinator.State.Indicator);
		Assert.AreEqual(0, host.Coordinator.State.IndicatorIndex);

		host.View.HandleDragLeave();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(DropState.Idle, host.Coordinator.State);
	}

	[TestMethod]
	public void ADragOverTheLowerHalfOfALastChild_PicksTheLevelFromTheHorizontalPositionOfThePointer()
	{
		using ViewTestHost host = new(Tree(), zonePolicy: DropZonePolicy.Reorderable);

		// Rows: src(0), docs(1), readme(2), license(3). The readme ends docs, so a drop below it can land beside docs.
		host.Controller.ToggleRow(1);

		static DropInput Over(double x)
		{
			return new(
				DescriptorText: null,
				FilePaths: ["C:\\x.txt"],
				Text: null,
				x,
				Y: (2 * ViewTestHost.RowHeight) + 18.0,
				Modifiers: InputModifiers.None,
				AllowedEffects: TransferEffects.Move | TransferEffects.Copy
			);
		}

		_ = host.View.HandleDragOver(Over(x: 5.0));

		Assert.AreEqual(DropIndicatorKind.Line, host.Coordinator.State.Indicator);
		Assert.AreEqual(2, host.Coordinator.State.IndicatorIndex);
		Assert.AreEqual(0, host.Coordinator.State.IndicatorLevel);

		_ = host.View.HandleDragOver(Over(x: 150.0));

		Assert.AreEqual(2, host.Coordinator.State.IndicatorIndex);
		Assert.AreEqual(1, host.Coordinator.State.IndicatorLevel);
	}

	[TestMethod]
	public void FilesFromTheSystem_ReachThePolicyAsAnExternalPayload()
	{
		using ViewTestHost host = new(Tree());

		DropInput drop = new(
			DescriptorText: null,
			FilePaths: ["C:\\a.txt", "C:\\b.txt"],
			Text: null,
			X: 100.0,
			Y: ViewTestHost.RowY(0),
			Modifiers: InputModifiers.None,
			AllowedEffects: TransferEffects.Move | TransferEffects.Copy
		);

		TransferEffects effect = host.View.HandleDrop(drop);
		DispatcherTestHelpers.PumpUntil(() => host.Policy.Dropped.Count == 1);

		Assert.AreEqual(TransferEffects.Move, effect);
		Assert.HasCount(1, host.Policy.Dropped);
		Assert.IsTrue(host.Policy.Dropped[0].Payload.IsExternal);

		Assert.AreSequenceEqual(["C:\\a.txt", "C:\\b.txt"], [.. host.Policy.Dropped[0].Payload.FilePaths]);
	}

	[TestMethod]
	public void GetIconGlyph_DrawsTheGlyphsOfTheRowsOfTheViewport()
	{
		using ViewTestHost host = new(Flat(3));
		string?[] keys = [];

		host.View.GetIconGlyph = key =>
		{
			keys = [.. keys, key];
			return "\u25A0";
		};

		Assert.IsNotEmpty(keys);
	}

	[TestMethod]
	public void GetIconGlyph_GivesTheIconTextOfEveryRealizedRow()
	{
		using ViewTestHost host = new(Flat(3));

		host.View.GetIconGlyph = _ => "■";

		Assert.IsNotEmpty(host.View.RealizedRows);
		Assert.IsTrue(host.View.RealizedRows.All(row => Equals("■", row.IconPart!.Content)));
	}

	[TestMethod]
	public void IconFactory_ReceivesTheRowsOfTheViewportAndItsContentIsTheIcon()
	{
		using ViewTestHost host = new(Flat(3));
		List<TreeListRow> received = [];

		host.View.IconFactory = row =>
		{
			received.Add(row);
			return "icon of " + row.Key;
		};

		Assert.IsNotEmpty(received);
		Assert.IsTrue(received.All(row => row.Key is string key && key.StartsWith("item", StringComparison.Ordinal)));
		Assert.AreEqual(3, host.View.RealizedRows.Count());
		Assert.IsTrue(host.View.RealizedRows.All(row => Equals("icon of " + row.Row!.Key, row.IconPart!.Content)));
	}

	[TestMethod]
	public void IconFactory_ReturningAnElement_PutsThatElementInTheIconPart()
	{
		using ViewTestHost host = new(Flat(1));
		Element icon = new();

		host.View.IconFactory = _ => icon;

		Assert.AreSame(icon, host.View.RealizedRows.Single().IconPart!.Content);
	}

	[TestMethod]
	public void IconFactory_WinsOverTheGlyphsAndReturningNullFallsBackToThem()
	{
		using ViewTestHost host = new(Flat(3));

		host.View.GetIconGlyph = _ => "glyph";
		host.View.IconFactory = row => Equals(row.Key, "item1") ? "factory" : null;

		string?[] contents = [.. host.View.RealizedRows.OrderBy(row => row.RowIndex).Select(row => row.IconPart!.Content as string)];

		Assert.AreSequenceEqual<string?>(["glyph", "factory", "glyph"], contents);
	}

	[TestMethod]
	public void IconFactory_ReturningNullWithNoGlyphs_DrawsNoIcon()
	{
		using ViewTestHost host = new(Flat(2));

		host.View.IconFactory = _ => null;

		Assert.IsTrue(host.View.RealizedRows.All(row => Equals(string.Empty, row.IconPart!.Content)));
	}

	[TestMethod]
	public void IconFactory_SetToNull_ReturnsTheRowsToTheGlyphs()
	{
		using ViewTestHost host = new(Flat(2));

		host.View.GetIconGlyph = _ => "glyph";
		host.View.IconFactory = _ => "factory";
		host.View.IconFactory = null;

		Assert.IsNull(host.View.IconFactory);
		Assert.IsTrue(host.View.RealizedRows.All(row => Equals("glyph", row.IconPart!.Content)));
	}

	[TestMethod]
	public void IconFactory_ARefreshThatChangesNoRow_DoesNotCallTheFactoryAgain()
	{
		using ViewTestHost host = new(Flat(40));
		int calls = 0;

		host.View.IconFactory = row =>
		{
			calls++;
			return "icon of " + row.Key;
		};

		int callsAfterTheFirstDraw = calls;

		host.View.Refresh();
		host.View.Refresh();

		Assert.IsGreaterThan(0, callsAfterTheFirstDraw);
		Assert.AreEqual(callsAfterTheFirstDraw, calls);
	}

	[TestMethod]
	public void IconFactory_AWheelStep_CallsTheFactoryOnlyForTheRowsThatComeIntoView()
	{
		using ViewTestHost host = new(Flat(40));
		List<string?> asked = [];

		host.View.IconFactory = row =>
		{
			asked.Add(row.Key as string);
			return "icon of " + row.Key;
		};

		string?[] shownBefore = [.. host.View.RealizedRows.OrderBy(row => row.RowIndex).Select(row => row.Row!.Key as string)];

		asked.Clear();
		host.View.HandleWheel(1);

		string?[] shownAfter = [.. host.View.RealizedRows.OrderBy(row => row.RowIndex).Select(row => row.Row!.Key as string)];
		string?[] arrived = [.. shownAfter.Except(shownBefore)];

		Assert.IsNotEmpty(arrived);
		Assert.IsNotEmpty(shownAfter.Intersect(shownBefore), "A wheel step keeps some rows on screen.");

		// The factory runs for each row that came into view, and for no other row.
		Assert.AreSequenceEqual(arrived, [.. asked]);
		Assert.IsTrue(host.View.RealizedRows.All(row => Equals("icon of " + row.Row!.Key, row.IconPart!.Content)));
	}

	[TestMethod]
	public void IconFactory_AFolderThatExpands_AsksAgainForTheFolderAndTheRowsThatArrive()
	{
		FakeViewNode[] roots = [new FakeViewNode("src", new FakeViewNode("a.cs"), new FakeViewNode("b.cs"), new FakeViewNode("c.cs")), .. Flat(10)];

		using ViewTestHost host = new(roots);
		List<string?> asked = [];

		host.View.IconFactory = row =>
		{
			asked.Add(row.Key as string);
			return "icon of " + row.Key;
		};

		asked.Clear();
		host.Controller.ToggleRow(0);

		Assert.AreSequenceEqual<string?>(["a.cs", "b.cs", "c.cs", "src"], [.. asked.Order(StringComparer.Ordinal)]);
		Assert.IsTrue(host.View.RealizedRows.All(row => Equals("icon of " + row.Row!.Key, row.IconPart!.Content)));
	}

	[TestMethod]
	public void IconFactory_AnElementCachedPerKey_FollowsItsRowToAnotherPlace()
	{
		using ViewTestHost host = new(Flat(40));
		Dictionary<object, Element> cache = [];

		host.View.IconFactory = row =>
		{
			if (!cache.TryGetValue(row.Key!, out Element? icon))
				cache[row.Key!] = icon = new Element { Width = 12.0, Height = 12.0 };

			return icon;
		};

		host.UpdateLayout();

		// A wheel step moves a row to another place, and that place takes the element while the place that showed it still holds it.
		host.View.HandleWheel(1);
		host.UpdateLayout();

		host.View.HandleWheel(-1);
		host.UpdateLayout();

		Assert.IsTrue(host.View.RealizedRows.All(row => ReferenceEquals(cache[row.Row!.Key!], row.IconPart!.Content)));

		Assert.IsTrue(
			host.View.RealizedRows.All(row => TestHost.FindVisualDescendants<Element>(row.IconPart!).Contains(cache[row.Row!.Key!])),
			"Each element is drawn by the place of its own row."
		);
	}

	[TestMethod]
	public void IconFactory_APlaceThatTheListHides_LetsGoOfItsElementSoAnotherPlaceMayShowIt()
	{
		FakeViewNode[] roots = [new FakeViewNode("src", new FakeViewNode("a.cs"), new FakeViewNode("b.cs"), new FakeViewNode("c.cs"))];

		using ViewTestHost host = new(roots);
		Dictionary<object, Element> cache = [];

		host.View.IconFactory = row =>
		{
			if (!cache.TryGetValue(row.Key!, out Element? icon))
				cache[row.Key!] = icon = new Element { Width = 12.0, Height = 12.0 };

			return icon;
		};

		host.Controller.ToggleRow(0);
		host.UpdateLayout();

		TreeListRowElement[] places = [.. host.View.RealizedRows];

		host.Controller.ToggleRow(0);
		host.UpdateLayout();

		TreeListRowElement[] hidden = [.. places.Where(place => place.RowIndex < 0)];

		Assert.HasCount(3, hidden);
		Assert.IsTrue(hidden.All(place => Equals(string.Empty, place.IconPart!.Content)));

		host.Controller.ToggleRow(0);
		host.UpdateLayout();

		Assert.AreEqual(4, host.View.RealizedRowCount);
		Assert.IsTrue(host.View.RealizedRows.All(row => ReferenceEquals(cache[row.Row!.Key!], row.IconPart!.Content)));
	}
}
