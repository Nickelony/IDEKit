using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.CodeKit.Documents.Views.Layout.Tests;

public sealed partial class EditorLayoutTests
{
	[TestMethod]
	public void ArrangeState_PlacesTheOpenTabsAsTheStateSaidAndRecreatesNoTab()
	{
		EditorLayout source = BuildBusyLayout(out EditorArea window);
		EditorLayoutState state = source.Capture();

		EditorLayout target = OpenInOneGroup(["a", "b", "p", "right", "below", "float"], out Dictionary<string, EditorTab> tabs);

		int changed = 0;
		var closed = new List<TabClosedEventArgs>();

		target.Changed += (_, _) => changed++;
		target.TabClosed += (_, e) => closed.Add(e);

		target.Arrange(state);

		Assert.AreEqual(PlainShape(source), Shape(target), "The pins and the preview marks of the source stay with the host.");
		Assert.AreEqual(source.ActiveGroup.Id, target.ActiveGroup.Id);
		Assert.AreEqual(source.ActiveTab?.DocumentUri, target.ActiveTab?.DocumentUri);

		for (int i = 0; i < source.Groups.Count; i++)
		{
			Assert.AreEqual(source.Groups[i].ActiveTab?.DocumentUri, target.Groups[i].ActiveTab?.DocumentUri);
			Assert.AreSequenceEqual(source.Groups[i].RecentTabs.Select(tab => tab.DocumentUri), target.Groups[i].RecentTabs.Select(tab => tab.DocumentUri));
		}

		EditorArea moved = Assert.ContainsSingle(target.FloatingAreas);

		Assert.AreEqual(window.Id, moved.Id);
		Assert.AreEqual(window.Bounds, moved.Bounds);
		Assert.IsTrue(moved.IsMaximized);

		foreach ((string name, EditorTab tab) in tabs)
		{
			Assert.IsTrue(tab.IsOpen, $"The tab '{name}' stays open.");
			Assert.AreSame(tab, target.FindTab(Uri(name)));
			Assert.AreEqual(name, tab.Tag);
		}

		Assert.AreEqual(1, changed);
		Assert.IsEmpty(closed);
	}

	[TestMethod]
	public void ArrangeState_ASavedTabWithoutAnOpenTab_LeavesItsPlaceOut_AndAGroupThatTakesNoTabIsOmitted()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();

		// The window held only "float", and the groups that stand below and beside hold "below" and "right".
		EditorLayout target = OpenInOneGroup(["a", "right"], out Dictionary<string, EditorTab> tabs);

		target.Arrange(state);

		Assert.IsEmpty(target.FloatingAreas);
		Assert.HasCount(2, target.Groups);
		Assert.AreEqual("a", Names(tabs["a"].Group!));
		Assert.AreEqual("right", Names(tabs["right"].Group!));
		Assert.AreNotSame(tabs["a"].Group, tabs["right"].Group);
	}

	[TestMethod]
	public void ArrangeState_AnOpenTabThatTheStateDoesNotName_MergesIntoTheFirstGroupOfTheMainArea()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();

		EditorLayout target = OpenInOneGroup(["a", "right", "extra"], out Dictionary<string, EditorTab> tabs);

		target.Arrange(state);

		Assert.AreSame(target.MainArea.Groups[0], tabs["extra"].Group);
		Assert.AreSame(tabs["a"].Group, tabs["extra"].Group);
		Assert.AreEqual("a extra", Names(tabs["a"].Group!));
		Assert.AreEqual("right", Names(tabs["right"].Group!));
	}

	[TestMethod]
	public void ArrangeState_AnOpenTabThatTheStateDoesNotName_ClosesWhenItMergesIntoAGroupThatShowsItsDocument()
	{
		EditorLayoutState state = TwoColumns([["a"], []]);

		var target = new EditorLayout();

		EditorTab first = target.Open(Uri("a"), tag: "first");
		EditorTab twin = target.Split(first, EditorSplitKind.Right, tag: "twin");

		var closed = new List<TabClosedEventArgs>();

		target.TabClosed += (_, e) => closed.Add(e);

		target.Arrange(state);

		Assert.IsTrue(first.IsOpen);
		Assert.IsFalse(twin.IsOpen);
		Assert.AreSame(twin, Assert.ContainsSingle(closed).Tab);
		Assert.AreEqual("first", Names(first.Group!));
	}

	[TestMethod]
	public void ArrangeState_ASavedGroupIdThatAGroupWithTabsHolds_GivesThePlacedGroupAnotherId()
	{
		var target = new EditorLayout();

		EditorTab other = target.Open(Uri("other"), tag: "other");
		EditorTab a = target.Open(Uri("a"), tag: "a");

		string heldId = other.Group!.Id;

		EditorLayoutState state = new()
		{
			Arrangement = new EditorArrangement { Main = new EditorAreaArrangement { Id = "main", Root = Leaf(heldId) } },
			Groups = [new EditorGroupState { Id = heldId, Tabs = [Saved("a")] }],
		};

		target.Arrange(state);

		Assert.AreNotEqual(heldId, a.Group!.Id);
		Assert.IsTrue(other.IsOpen);
		Assert.AreEqual(target.Groups.Count, target.Groups.Select(group => group.Id).Distinct().Count());
	}

	[TestMethod]
	public void ArrangeState_TwoPreviewTabsThatLandInOneGroup_KeepThePreviewStateOfTheFirstOnly()
	{
		EditorLayoutState state = TwoColumns([["a", "b"], []]);

		var target = new EditorLayout();

		EditorTab a = target.Open(Uri("a"), tag: "a", isPreview: true);
		EditorTab right = target.Split(a, EditorSplitKind.Right, tag: "right", documentUri: Uri("other"));
		EditorTab b = target.Open(Uri("b"), tag: "b", group: right.Group, isPreview: true);

		target.Arrange(state);

		Assert.AreSame(a.Group, b.Group);
		Assert.IsTrue(a.IsPreview);
		Assert.IsFalse(b.IsPreview);
	}

	[TestMethod]
	public void ArrangeState_AMainAreaThatTookNoTab_StaysAsItStandsWithoutTheGroupsThatTheWindowsTook()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();

		var target = new EditorLayout();

		EditorTab other = target.Open(Uri("other"), tag: "other");
		EditorTab floated = target.Open(Uri("float"), tag: "float");

		target.Arrange(state);

		Assert.AreSame(other, target.FindTab(Uri("other")));
		Assert.AreEqual("other", Names(other.Group!));
		Assert.IsFalse(other.Group!.Area.IsFloating);
		Assert.IsTrue(floated.Group!.Area.IsFloating);
		Assert.AreEqual("float", Names(floated.Group));
		Assert.HasCount(1, target.MainArea.Groups);
	}

	[TestMethod]
	public void ArrangeState_ADocumentThatTwoSavedGroupsHold_KeepsItsTabInTheFirstAndAnotherOpenTabFillsTheSecond()
	{
		EditorLayoutState state = TwoColumns([["a"], ["a", "b"]]);

		var target = new EditorLayout();

		EditorTab first = target.Open(Uri("a"), tag: "first");
		EditorTab twin = target.Split(first, EditorSplitKind.Right, tag: "twin");
		EditorTab b = target.Open(Uri("b"), tag: "b", group: twin.Group);

		target.Arrange(state);

		Assert.AreEqual("first", Names(first.Group!));
		Assert.AreEqual("twin b", Names(twin.Group!));
		Assert.AreSame(twin.Group, b.Group);
		Assert.AreEqual("left", first.Group!.Id);
		Assert.AreEqual("right", twin.Group!.Id);
	}

	[TestMethod]
	public void ArrangeState_ASavedDocumentThatOnlyOneTabCanFill_TakesTheTabOnceAndLeavesTheSecondPlaceOut()
	{
		EditorLayoutState state = TwoColumns([["a"], ["a", "b"]]);

		var target = new EditorLayout();

		EditorTab a = target.Open(Uri("a"), tag: "a");
		EditorTab b = target.Open(Uri("b"), tag: "b");

		target.Arrange(state);

		Assert.AreEqual("a", Names(a.Group!));
		Assert.AreEqual("b", Names(b.Group!));
		Assert.AreEqual("left", a.Group!.Id);
		Assert.AreEqual("right", b.Group!.Id);
	}

	[TestMethod]
	public void ArrangeState_LeavesThePinAndThePreviewStateOfEachTabAsTheHostSetThem()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();

		EditorLayout target = OpenInOneGroup(["a", "b", "p", "right", "below", "float"], out Dictionary<string, EditorTab> tabs);

		target.Arrange(state);

		Assert.IsFalse(tabs["b"].IsPinned, "The state pinned the tab, which the host did not.");
		Assert.IsFalse(tabs["p"].IsPreview);
		Assert.AreEqual("b a p", Names(tabs["a"].Group!), "The saved strip order stands, though the host pinned nothing.");
	}

	[TestMethod]
	public void ArrangeState_AFloatingAreaOfTheLayoutThatTheStateNamesById_KeepsItsTagAndTakesTheSavedPlace()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();

		EditorLayout target = OpenInOneGroup(["a", "b", "p", "right", "below", "float"], out Dictionary<string, EditorTab> tabs);

		EditorArea own = target.Float(tabs["float"], new WindowBounds(X: 1, Y: 2, Width: 3, Height: 4));

		own.Tag = "window of the host";

		EditorAreaArrangement saved = state.Arrangement.Floating[0] with { Id = own.Id };

		target.Arrange(state with { Arrangement = state.Arrangement with { Floating = [saved] } });

		EditorArea after = Assert.ContainsSingle(target.FloatingAreas);

		Assert.AreSame(own, after);
		Assert.AreEqual("window of the host", after.Tag);
		Assert.AreEqual(saved.Bounds, after.Bounds);
		Assert.IsTrue(after.IsMaximized);
		Assert.AreSame(after, tabs["float"].Group!.Area);
	}

	[TestMethod]
	public void ArrangeState_ATabOfTheSavedActiveGroup_IsTheActiveTabAndEachGroupShowsItsSavedTab()
	{
		EditorLayoutState state = TwoColumns([["a", "b"], ["c"]]) with
		{
			ActiveGroupId = "left",
			Groups =
			[
				new EditorGroupState
				{
					Id = "left",
					Tabs = [Saved("a"), Saved("b")],
					ActiveDocument = Uri("a").ToString(),
				},
				new EditorGroupState { Id = "right", Tabs = [Saved("c")] },
			],
		};

		EditorLayout target = OpenInOneGroup(["c", "b", "a"], out Dictionary<string, EditorTab> tabs);

		target.Activate(tabs["c"]);
		target.Arrange(state);

		Assert.AreSame(tabs["a"].Group, target.ActiveGroup);
		Assert.AreSame(tabs["a"], target.ActiveTab);
		Assert.AreSame(tabs["a"], tabs["a"].Group!.ActiveTab);
		Assert.AreEqual("a b", Names(tabs["a"].Group!));
	}

	[TestMethod]
	public void ArrangeState_AStateThatTheLayoutAlreadyShows_RaisesNothingAndKeepsItsGroups()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();

		EditorLayout target = OpenInOneGroup(["a", "b", "p", "right", "below", "float"], out _);

		target.Arrange(state);

		EditorGroup[] groups = [.. target.Groups];
		string shape = Shape(target);
		int changed = 0;

		target.Changed += (_, _) => changed++;
		target.Arrange(state);

		Assert.AreEqual(0, changed);
		Assert.AreEqual(shape, Shape(target));
		Assert.AreSequenceEqual(groups, target.Groups);
	}

	[TestMethod]
	public void ArrangeState_AStateThatNoOpenTabMatches_ChangesNothingAndRaisesNothing()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();

		var target = new EditorLayout();

		_ = target.Open(Uri("unrelated"), tag: "unrelated");

		string shape = Shape(target);
		int changed = 0;

		target.Changed += (_, _) => changed++;
		target.Arrange(state);

		Assert.AreEqual(shape, Shape(target));
		Assert.AreEqual(0, changed);
	}

	[TestMethod]
	public void ArrangeState_AStateThatCannotBeRead_ChangesNothing()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();

		EditorLayout target = OpenInOneGroup(["a", "b"], out _);

		string shape = Shape(target);
		int changed = 0;

		target.Changed += (_, _) => changed++;

		Assert.ThrowsExactly<ArgumentNullException>(() => target.Arrange((EditorLayoutState)null!));
		Assert.ThrowsExactly<ArgumentException>(() => target.Arrange(state with { Version = 99 }));
		Assert.ThrowsExactly<ArgumentException>(() => target.Arrange(state with { Groups = [.. state.Groups, new EditorGroupState { Id = "no-such-group" }] }));
		Assert.ThrowsExactly<ArgumentException>(() => target.Arrange(state with { Groups = [.. state.Groups, state.Groups[0]] }));

		Assert.AreEqual(shape, Shape(target));
		Assert.AreEqual(0, changed);
	}

	[TestMethod]
	public void ArrangeState_GivesTheShapeThatRestoreGivesToTheSameState()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();

		var restored = new EditorLayout();

		restored.Restore(state, (tab, _) => EditorTabRestoreDecision.Keep(tab.Document));

		EditorLayout arranged = OpenInOneGroup(["a", "b", "p", "right", "below", "float"], out _);

		arranged.Arrange(state);

		Assert.AreEqual(PlainShape(restored), Shape(arranged));
	}

	private static EditorLayout OpenInOneGroup(string[] names, out Dictionary<string, EditorTab> tabs)
	{
		var layout = new EditorLayout();

		tabs = [];

		foreach (string name in names)
			tabs[name] = layout.Open(Uri(name), tag: name);

		return layout;
	}

	// The places of the groups without the pin and preview marks, which the layout of the state had and the open tabs lack.
	private static string PlainShape(EditorLayout layout) => Shape(layout).Replace("!", string.Empty).Replace("?", string.Empty);

	private static EditorTabState Saved(string name) => new() { Document = Uri(name).ToString() };

	// Two columns, "left" and "right", that hold the named documents in their strips.
	private static EditorLayoutState TwoColumns(string[][] documents)
	{
		return new()
		{
			Arrangement = new EditorArrangement
			{
				Main = new EditorAreaArrangement { Id = "main", Root = Columns([Leaf("left"), Leaf("right")]) },
			},

			Groups =
			[
				new EditorGroupState { Id = "left", Tabs = [.. documents[0].Select(Saved)] },
				new EditorGroupState { Id = "right", Tabs = [.. documents[1].Select(Saved)] },
			],
		};
	}
}
