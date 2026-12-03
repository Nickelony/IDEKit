using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.EditorGroups.Tests;

[TestClass]
public sealed partial class EditorLayoutTests
{
	[TestMethod]
	public void ANewLayout_HoldsOneEmptyActiveGroup()
	{
		var layout = new EditorLayout();

		Assert.AreSame(layout.MainArea.Root, layout.ActiveGroup);
		Assert.AreSame(layout.ActiveGroup, Assert.ContainsSingle(layout.Groups));
		Assert.IsNull(layout.ActiveTab);
		Assert.IsEmpty(layout.ActiveGroup.Tabs);
		Assert.IsNull(layout.ActiveGroup.Parent);
	}

	[TestMethod]
	public void Open_AddsAnUnpinnedTabAtTheEndAndShowsIt()
	{
		var layout = new EditorLayout();

		EditorTab first = layout.Open(Uri("a"), tag: "a");
		EditorTab second = layout.Open(Uri("b"), tag: "b");

		Assert.AreEqual("a b", Names(layout.ActiveGroup));
		Assert.AreSame(second, layout.ActiveTab);
		Assert.AreSame(layout.ActiveGroup, first.Group);
		Assert.IsTrue(first.IsOpen);
		Assert.IsFalse(first.IsPinned);
		Assert.AreEqual(Uri("a"), first.DocumentUri);
	}

	[TestMethod]
	public void Open_ADocumentTheGroupShows_KeepsItsTabAndItsTag()
	{
		var layout = new EditorLayout();

		EditorTab first = layout.Open(Uri("a"), tag: "a");
		layout.Open(Uri("b"), tag: "b");

		EditorTab again = layout.Open(Uri("a"), tag: "other");

		Assert.AreSame(first, again);
		Assert.AreEqual("a", again.Tag);
		Assert.AreEqual("a b", Names(layout.ActiveGroup));
		Assert.AreSame(first, layout.ActiveTab);
	}

	[TestMethod]
	public void Open_WithoutActivation_LeavesTheShownTabAlone_ExceptInAnEmptyGroup()
	{
		var layout = new EditorLayout();

		EditorTab first = layout.Open(Uri("a"), tag: "a", activate: false);
		layout.Open(Uri("b"), tag: "b", activate: false);

		Assert.AreSame(first, layout.ActiveTab);
		Assert.AreEqual("a b", Names(layout.ActiveGroup));
		Assert.AreSequenceEqual(["a", "b"], layout.ActiveGroup.RecentTabs.Select(Name));
	}

	[TestMethod]
	public void Open_WithoutActivation_IntoAnEmptyGroupThatIsNotActive_ShowsTheTabAndLeavesTheActiveGroupAlone()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(documentUri: Uri("a"), tag: "a");
		layout.Float(a);

		EditorGroup floating = layout.ActiveGroup;
		EditorGroup main = layout.MainArea.Groups.Single();

		EditorTab b = layout.Open(documentUri: Uri("b"), tag: "b", group: main, activate: false);

		Assert.AreSame(b, main.ActiveTab);
		Assert.AreSame(floating, layout.ActiveGroup);
	}

	[TestMethod]
	public void Open_APreviewWithoutActivation_ReplacingTheOnlyTabOfAGroupThatIsNotActive_LeavesTheActiveGroupAlone()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(documentUri: Uri("a"), tag: "a", isPreview: true);
		EditorTab b = layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: Uri("b"));

		EditorGroup right = b.Group!;
		EditorGroup left = a.Group!;

		EditorTab c = layout.Open(documentUri: Uri("c"), tag: "c", group: left, activate: false, isPreview: true);

		Assert.AreSame(c, left.ActiveTab);
		Assert.AreEqual("c", Names(left));
		Assert.AreSame(right, layout.ActiveGroup);
	}

	[TestMethod]
	public void Open_AtAnIndex_StaysAfterThePinnedTabs()
	{
		var layout = new EditorLayout();

		layout.Pin(layout.Open(Uri("p"), tag: "p"));

		layout.Open(Uri("a"), tag: "a");
		layout.Open(Uri("b"), tag: "b");
		layout.Open(Uri("c"), tag: "c", index: 0);

		Assert.AreEqual("p c a b", Names(layout.ActiveGroup));
	}

	[TestMethod]
	public void Open_InAnotherGroup_GivesTheDocumentASecondTab()
	{
		var layout = new EditorLayout();

		EditorTab first = layout.Open(Uri("a"), tag: "first");
		EditorTab beside = layout.Split(first, EditorSplitDirection.Right, tag: "beside");
		EditorTab again = layout.Open(Uri("a"), tag: "again", group: first.Group);

		Assert.AreSame(first, again);
		Assert.AreSame(first, layout.ActiveTab);
		Assert.HasCount(2, layout.FindTabs(Uri("a")));
		Assert.AreNotSame(first.Group, beside.Group);
	}

	[TestMethod]
	public void Pin_MovesTheTabToTheEndOfThePinnedTabs()
	{
		var layout = new EditorLayout();
		int changes = 0;

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab c = layout.Open(Uri("c"), tag: "c");

		layout.Changed += (_, _) => changes++;

		layout.Pin(c);
		layout.Pin(b);

		Assert.AreEqual("c b a", Names(layout.ActiveGroup));
		Assert.IsTrue(c.IsPinned);
		Assert.IsTrue(b.IsPinned);
		Assert.IsFalse(a.IsPinned);
		Assert.AreEqual(2, layout.ActiveGroup.PinnedCount);
		Assert.AreEqual(2, changes);

		layout.Pin(b);

		Assert.AreEqual(2, changes, "A tab that is pinned already changes nothing.");
	}

	[TestMethod]
	public void Unpin_MovesTheTabToTheFirstPlaceAfterThePinnedTabs()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab c = layout.Open(Uri("c"), tag: "c");

		layout.Pin(a);
		layout.Pin(b);

		layout.Unpin(a);

		Assert.AreEqual("b a c", Names(layout.ActiveGroup));
		Assert.IsFalse(a.IsPinned);
		Assert.IsFalse(c.IsPinned);
		Assert.AreEqual(1, layout.ActiveGroup.PinnedCount);
	}

	[TestMethod]
	public void Move_WithinAGroup_KeepsAPinnedTabAmongThePinnedOnes()
	{
		var layout = new EditorLayout();

		EditorTab p = layout.Open(Uri("p"), tag: "p");
		EditorTab q = layout.Open(Uri("q"), tag: "q");
		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");

		layout.Pin(p);
		layout.Pin(q);

		layout.Move(p, layout.ActiveGroup, index: 3);
		Assert.AreEqual("q p a b", Names(layout.ActiveGroup), "A pinned tab stops at the end of the pinned tabs.");

		layout.Move(b, layout.ActiveGroup, index: 0);
		Assert.AreEqual("q p b a", Names(layout.ActiveGroup), "An unpinned tab stops after the pinned tabs.");

		layout.Move(a, layout.ActiveGroup);
		Assert.AreEqual("q p b a", Names(layout.ActiveGroup));
	}

	[TestMethod]
	public void Move_WithinAGroup_LeavesTheShownTabAlone()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");

		layout.Move(a, layout.ActiveGroup);

		Assert.AreEqual("b a", Names(layout.ActiveGroup));
		Assert.AreSame(b, layout.ActiveTab);
	}

	[TestMethod]
	public void Move_ToAnotherGroup_KeepsTheTabAndItsPinAndShowsIt()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right, tag: "a2");

		layout.Pin(b);
		layout.Move(b, beside.Group!);

		Assert.AreSame(beside.Group, b.Group);
		Assert.IsTrue(b.IsPinned);
		Assert.AreEqual("b a2", Names(beside.Group!));
		Assert.AreEqual("a", Names(a.Group!));
		Assert.AreSame(b, layout.ActiveTab);
		Assert.AreSame(beside.Group, layout.ActiveGroup);
	}

	[TestMethod]
	public void Move_TheLastTabOfAGroup_ClosesTheGroup()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right, tag: "a2");
		EditorTab b = layout.Open(Uri("b"), tag: "b", group: beside.Group);

		layout.Remove(beside);
		layout.Move(b, a.Group!);

		Assert.AreSame(a.Group, layout.MainArea.Root);
		Assert.AreSame(a.Group, Assert.ContainsSingle(layout.Groups));
		Assert.AreEqual("a b", Names(a.Group!));
		Assert.AreSame(a.Group, layout.ActiveGroup);
		Assert.AreSame(b, layout.ActiveTab);
	}

	[TestMethod]
	public void Move_IntoAGroupThatShowsTheDocument_ClosesTheTabAndShowsTheOneThere()
	{
		var layout = new EditorLayout();
		List<TabClosedEventArgs> closed = [];

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		layout.Open(Uri("b"), tag: "b");

		EditorTab beside = layout.Split(a, EditorSplitDirection.Right, tag: "a2");

		layout.TabClosed += (_, e) => closed.Add(e);
		layout.Move(a, beside.Group!);

		Assert.IsFalse(a.IsOpen);
		Assert.AreEqual("b", Names(layout.Groups[0]));
		Assert.AreSame(beside, layout.ActiveTab);
		Assert.AreSame(a, Assert.ContainsSingle(closed).Tab);
		Assert.IsFalse(closed[0].IsLastTabOfDocument);
	}

	[TestMethod]
	public void Split_Right_ShowsTheSameDocumentInANewGroupToTheRight()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "first");
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right, tag: "second");

		EditorSplit split = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreEqual(EditorSplitOrientation.Columns, split.Orientation);
		Assert.AreSequenceEqual([a.Group, beside.Group], split.Children);
		Assert.AreSequenceEqual([0.5, 0.5], split.Shares);
		Assert.AreSame(split, a.Group!.Parent);
		Assert.AreSame(split, beside.Group!.Parent);
		Assert.IsNull(split.Parent);
		Assert.AreEqual(Uri("a"), beside.DocumentUri);
		Assert.AreEqual("second", beside.Tag);
		Assert.AreNotSame(a, beside);
		Assert.AreSame(beside, layout.ActiveTab);
		Assert.AreSame(beside.Group, layout.ActiveGroup);
		Assert.AreSequenceEqual([a.Group, beside.Group], layout.Groups);
	}

	[TestMethod]
	public void Split_Down_ArrangesTheGroupsAsRows()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		layout.Split(a, EditorSplitDirection.Down);

		Assert.AreEqual(EditorSplitOrientation.Rows, Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root).Orientation);
	}

	[TestMethod]
	public void Split_WithADocument_ShowsThatDocumentInTheNewGroup()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab beside = layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "other", documentUri: Uri("b"));

		Assert.AreEqual(Uri("b"), beside.DocumentUri);
		Assert.AreEqual(Uri("a"), a.DocumentUri);
		Assert.IsNull(layout.FindTab(Uri("b"), a.Group));
		Assert.AreSame(beside, layout.FindTab(Uri("b")));
	}

	[TestMethod]
	public void Split_AGroupInASplitOfTheOtherOrientation_NestsANewSplitInItsPlace()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab right = layout.Split(a, EditorSplitDirection.Right, tag: "right");
		EditorTab below = layout.Split(right, EditorSplitDirection.Down, tag: "below");

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);
		EditorSplit nested = Assert.IsInstanceOfType<EditorSplit>(root.Children[1]);

		Assert.AreEqual(EditorSplitOrientation.Columns, root.Orientation);
		Assert.AreSame(a.Group, root.Children[0]);
		Assert.AreEqual(EditorSplitOrientation.Rows, nested.Orientation);
		Assert.AreSequenceEqual([right.Group, below.Group], nested.Children);
		Assert.AreSame(root, nested.Parent);
		Assert.AreSequenceEqual([0.5, 0.5], root.Shares);
		Assert.AreSequenceEqual([0.5, 0.5], nested.Shares);
		Assert.AreSequenceEqual([a.Group, right.Group, below.Group], layout.Groups);
	}

	[TestMethod]
	public void Split_AGroupInASplitOfTheSameOrientation_AddsASiblingThatSharesItsRoom()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Split(a, EditorSplitDirection.Right);
		EditorTab c = layout.Split(a, EditorSplitDirection.Right);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreSequenceEqual([a.Group, c.Group, b.Group], root.Children);
		Assert.AreSequenceEqual([0.25, 0.25, 0.5], root.Shares);
		Assert.AreSequenceEqual([a.Group, c.Group, b.Group], layout.Groups);
	}

	[TestMethod]
	public void Split_ToTheLeftOrUp_PutsTheNewGroupFirst()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab left = layout.Split(a, EditorSplitDirection.Left);
		EditorTab up = layout.Split(a, EditorSplitDirection.Up);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);
		EditorSplit column = Assert.IsInstanceOfType<EditorSplit>(root.Children[1]);

		Assert.AreEqual(EditorSplitOrientation.Columns, root.Orientation);
		Assert.AreSame(left.Group, root.Children[0]);
		Assert.AreEqual(EditorSplitOrientation.Rows, column.Orientation);
		Assert.AreSequenceEqual([up.Group, a.Group], column.Children);
	}

	[TestMethod]
	public void EveryNodeOfTheArrangement_KnowsItsParent_AfterSplitsAndCloses()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab right = layout.Split(a, EditorSplitDirection.Right);
		EditorTab below = layout.Split(right, EditorSplitDirection.Down);

		layout.Split(a, EditorSplitDirection.Down);
		AssertParents(layout.MainArea.Root, parent: null);

		layout.Remove(below);
		AssertParents(layout.MainArea.Root, parent: null);

		static void AssertParents(EditorLayoutNode node, EditorSplit? parent)
		{
			Assert.AreSame(parent, node.Parent);

			if (node is EditorSplit split)
			{
				foreach (EditorLayoutNode child in split.Children)
					AssertParents(child, split);
			}
		}
	}

	[TestMethod]
	public void Split_OfAPinnedTab_GivesTheNewTabNoPin()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));

		layout.Pin(a);

		Assert.IsFalse(layout.Split(a, EditorSplitDirection.Right).IsPinned);
		Assert.IsTrue(a.IsPinned);
	}

	[TestMethod]
	public void Remove_TheShownTab_ShowsTheTabUsedMostRecentlyBeforeIt()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab c = layout.Open(Uri("c"), tag: "c");

		layout.Activate(a);
		layout.Activate(c);

		layout.Remove(c);

		Assert.AreSame(a, layout.ActiveTab);
		Assert.AreSame(a, layout.ActiveGroup.ActiveTab);
		Assert.AreEqual("a b", Names(layout.ActiveGroup));
		Assert.IsFalse(c.IsOpen);
		Assert.IsNull(c.Group);
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public void Remove_ATabThatIsNotShown_KeepsTheShownTab()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");

		layout.Remove(a);

		Assert.AreSame(b, layout.ActiveTab);
		Assert.AreEqual("b", Names(layout.ActiveGroup));
	}

	[TestMethod]
	public void Remove_TheLastTabOfTheOnlyGroup_LeavesAnEmptyGroup()
	{
		var layout = new EditorLayout();

		EditorGroup group = layout.ActiveGroup;

		layout.Remove(layout.Open(Uri("a")));

		Assert.AreSame(group, layout.ActiveGroup);
		Assert.IsNull(layout.ActiveTab);
		Assert.IsEmpty(group.Tabs);
		Assert.IsEmpty(group.RecentTabs);
	}

	[TestMethod]
	public void Remove_TheLastTabOfASplitGroup_ClosesTheGroupAndTheSiblingTakesItsRoom()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab right = layout.Split(a, EditorSplitDirection.Right, tag: "right");
		EditorTab below = layout.Split(right, EditorSplitDirection.Down, tag: "below");

		layout.Remove(below);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreSequenceEqual([a.Group, right.Group], root.Children);
		Assert.AreSame(root, right.Group!.Parent);
		Assert.AreSame(right.Group, layout.ActiveGroup, "The group used most recently takes the focus.");

		layout.Remove(right);

		Assert.AreSame(a.Group, layout.MainArea.Root);
		Assert.IsNull(a.Group!.Parent);
		Assert.AreSame(a.Group, layout.ActiveGroup);
		Assert.AreSame(a, layout.ActiveTab);
	}

	[TestMethod]
	public void Remove_ATabThatIsClosedAlready_IsIgnored()
	{
		var layout = new EditorLayout();
		int closed = 0;

		EditorTab a = layout.Open(Uri("a"));

		layout.Remove(a);
		layout.TabClosed += (_, _) => closed++;
		layout.Remove(a);

		Assert.AreEqual(0, closed);
	}

	[TestMethod]
	public void Remove_ReportsWhetherAnotherGroupStillShowsTheDocument()
	{
		var layout = new EditorLayout();
		List<bool> isLast = [];

		EditorTab a = layout.Open(Uri("a"));
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right);

		layout.TabClosed += (_, e) => isLast.Add(e.IsLastTabOfDocument);

		layout.Remove(a);
		layout.Remove(beside);

		Assert.AreSequenceEqual([false, true], isLast);
	}

	[TestMethod]
	public void AnOperation_RaisesTabClosedBeforeChangedOnce_AndNothingWhenItChangedNothing()
	{
		var layout = new EditorLayout();
		List<string> events = [];

		EditorTab a = layout.Open(Uri("a"));

		layout.Open(Uri("b"));
		layout.Activate(a);

		layout.TabClosed += (_, e) => events.Add("closed " + e.Tab.DocumentUri);
		layout.Changed += (_, _) => events.Add("changed");

		layout.Activate(a);
		Assert.IsEmpty(events, "A tab that is shown already changes nothing.");

		layout.Remove(a);

		Assert.AreEqual(2, events.Count);
		Assert.AreEqual("closed " + Uri("a"), events[0]);
		Assert.AreEqual("changed", events[1]);
	}

	[TestMethod]
	public void AHandlerThatChangesTheLayout_SeesAWholeLayoutAndMayCallItAgain()
	{
		var layout = new EditorLayout();
		List<string> seen = [];

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab c = layout.Open(Uri("c"), tag: "c");

		layout.TabClosed += (_, e) =>
		{
			seen.Add(Names(layout.ActiveGroup));

			if (e.Tab == a)
				layout.Remove(b);
		};

		layout.Remove(a);

		Assert.AreSequenceEqual(["b c", "c"], seen);
		Assert.AreEqual("c", Names(layout.ActiveGroup));
		Assert.AreSame(c, layout.ActiveTab);
	}

	[TestMethod]
	public void ActivateRecent_StepsAlongTheOrderOfUse()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab c = layout.Open(Uri("c"), tag: "c");

		Assert.AreSequenceEqual(["c", "b", "a"], layout.ActiveGroup.RecentTabs.Select(Name));

		Assert.AreSame(b, layout.ActivateRecent(1));
		Assert.AreSame(b, layout.ActiveTab);
		Assert.AreSame(c, layout.ActivateRecent(1), "The next step goes back to the tab that was shown before.");
		Assert.AreSame(a, layout.ActivateRecent(-1), "A negative step counts from the tab used least recently.");
		Assert.AreSequenceEqual(["a", "c", "b"], layout.ActiveGroup.RecentTabs.Select(Name));
	}

	[TestMethod]
	public void ActivateRecent_WithFewerThanTwoTabs_ReturnsNull()
	{
		var layout = new EditorLayout();

		Assert.IsNull(layout.ActivateRecent(1));

		layout.Open(Uri("a"));

		Assert.IsNull(layout.ActivateRecent(1));
	}

	[TestMethod]
	public void GetRecentTab_WrapsAroundBothEnds()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));
		EditorTab c = layout.Open(Uri("c"));

		EditorGroup group = layout.ActiveGroup;

		Assert.AreSame(c, group.GetRecentTab(0));
		Assert.AreSame(a, group.GetRecentTab(2));
		Assert.AreSame(c, group.GetRecentTab(3));
		Assert.AreSame(b, group.GetRecentTab(4));
		Assert.AreSame(a, group.GetRecentTab(-1));
		Assert.AreSame(b, group.GetRecentTab(-2));
	}

	[TestMethod]
	public void Open_AsAPreview_MarksTheTab_AndTheNextPreviewReplacesItInPlace()
	{
		var layout = new EditorLayout();
		List<string> closed = [];

		EditorTab kept = layout.Open(Uri("kept"), tag: "kept");
		EditorTab first = layout.Open(Uri("a"), tag: "a", isPreview: true);
		EditorTab after = layout.Open(Uri("after"), tag: "after");

		layout.TabClosed += (_, e) => closed.Add(Name(e.Tab));

		EditorTab second = layout.Open(Uri("b"), tag: "b", isPreview: true);

		Assert.IsTrue(second.IsPreview);
		Assert.IsFalse(kept.IsPreview);
		Assert.IsFalse(after.IsPreview);
		Assert.IsFalse(first.IsOpen);
		Assert.AreEqual("kept b after", Names(layout.ActiveGroup), "The new preview takes the place of the one it replaced.");
		Assert.AreSequenceEqual(["a"], closed);
		Assert.AreSame(second, layout.ActiveTab);
	}

	[TestMethod]
	public void Open_AsAPreview_ReportsTheReplacedTabBeforeTheChange()
	{
		var layout = new EditorLayout();
		List<string> events = [];

		layout.Open(Uri("a"), tag: "a", isPreview: true);

		layout.TabClosed += (_, e) => events.Add($"closed {Name(e.Tab)} last={e.IsLastTabOfDocument}");
		layout.Changed += (_, _) => events.Add("changed");

		layout.Open(Uri("b"), tag: "b", isPreview: true);

		Assert.AreSequenceEqual(["closed a last=True", "changed"], events);
	}

	[TestMethod]
	public void Open_AsAPreview_WhenThePreviewIsTheOnlyTabOfAGroup_ReplacesItAndKeepsTheGroup()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab beside = layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "p", documentUri: Uri("p"));
		EditorTab preview = layout.Open(documentUri: Uri("q"), tag: "q", group: beside.Group, isPreview: true);

		layout.Remove(beside);

		Assert.AreSame(preview.Group, Assert.ContainsSingle(preview.Group!.Tabs).Group);
		Assert.HasCount(2, layout.Groups);

		EditorTab replacing = layout.Open(documentUri: Uri("r"), tag: "r", group: preview.Group, isPreview: true);

		Assert.HasCount(2, layout.Groups);
		Assert.IsFalse(preview.IsOpen);
		Assert.AreEqual("r", Names(replacing.Group!));
		Assert.AreSame(replacing, layout.ActiveTab);
	}

	[TestMethod]
	public void Open_AsAPreview_OfADocumentTheGroupShows_ChangesNothing()
	{
		var layout = new EditorLayout();

		EditorTab permanent = layout.Open(Uri("a"), tag: "a");
		EditorTab preview = layout.Open(Uri("b"), tag: "b", isPreview: true);

		Assert.AreSame(permanent, layout.Open(Uri("a"), tag: "other", isPreview: true));
		Assert.AreSame(preview, layout.Open(Uri("b"), tag: "other", isPreview: true));

		Assert.IsFalse(permanent.IsPreview, "A tab that is open never becomes a preview.");
		Assert.IsTrue(preview.IsPreview);
		Assert.AreEqual("a b", Names(layout.ActiveGroup));
	}

	[TestMethod]
	public void Open_WithoutThePreviewFlag_KeepsTheTabOfADocumentThatIsAPreview()
	{
		var layout = new EditorLayout();

		EditorTab preview = layout.Open(Uri("a"), tag: "a", isPreview: true);
		int changes = 0;

		layout.Changed += (_, _) => changes++;

		Assert.AreSame(preview, layout.Open(Uri("a")));
		Assert.IsFalse(preview.IsPreview);
		Assert.AreEqual(1, changes);

		EditorTab next = layout.Open(Uri("b"), tag: "b", isPreview: true);

		Assert.IsTrue(preview.IsOpen, "A tab that was kept is not replaced.");
		Assert.AreEqual("a b", Names(layout.ActiveGroup));
		Assert.IsTrue(next.IsPreview);
	}

	[TestMethod]
	public void Open_WithoutThePreviewFlag_NeverReplacesThePreviewTab()
	{
		var layout = new EditorLayout();

		EditorTab preview = layout.Open(Uri("a"), tag: "a", isPreview: true);
		EditorTab other = layout.Open(Uri("b"), tag: "b");

		Assert.IsTrue(preview.IsPreview);
		Assert.IsFalse(other.IsPreview);
		Assert.AreEqual("a b", Names(layout.ActiveGroup));
	}

	[TestMethod]
	public void KeepOpen_MakesThePreviewTabPermanent_AndRaisesChangedOnce()
	{
		var layout = new EditorLayout();
		int changes = 0;

		EditorTab preview = layout.Open(Uri("a"), tag: "a", isPreview: true);

		layout.Changed += (_, _) => changes++;

		layout.KeepOpen(preview);
		layout.KeepOpen(preview);

		Assert.IsFalse(preview.IsPreview);
		Assert.AreEqual(1, changes, "A tab that is no preview changes nothing.");

		EditorTab next = layout.Open(Uri("b"), tag: "b", isPreview: true);

		Assert.IsTrue(preview.IsOpen);
		Assert.AreEqual("a b", Names(layout.ActiveGroup));
		Assert.IsTrue(next.IsPreview);
	}

	[TestMethod]
	public void Pin_OfAPreviewTab_KeepsItOpen()
	{
		var layout = new EditorLayout();

		EditorTab preview = layout.Open(Uri("a"), tag: "a", isPreview: true);

		layout.Pin(preview);

		Assert.IsFalse(preview.IsPreview);

		layout.Open(Uri("b"), tag: "b", isPreview: true);

		Assert.IsTrue(preview.IsOpen);
	}

	[TestMethod]
	public void EachGroupHoldsItsOwnPreviewTab()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a", isPreview: true);
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right, tag: "a2");
		EditorTab other = layout.Open(documentUri: Uri("b"), tag: "b", group: beside.Group, isPreview: true);

		Assert.IsTrue(a.IsPreview);
		Assert.IsFalse(beside.IsPreview, "A split shows the document in a tab to keep.");
		Assert.IsTrue(other.IsPreview);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public void Move_OfAPreviewTabIntoAGroupThatHasOne_KeepsTheTabThatMoved()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right, tag: "a2");
		EditorTab previewA = layout.Open(documentUri: Uri("p"), tag: "p", group: a.Group, isPreview: true);
		EditorTab previewB = layout.Open(documentUri: Uri("q"), tag: "q", group: beside.Group, isPreview: true);

		layout.Move(previewA, beside.Group!);

		Assert.AreSame(beside.Group, previewA.Group);
		Assert.IsFalse(previewA.IsPreview);
		Assert.IsTrue(previewB.IsPreview);
	}

	[TestMethod]
	public void Move_OfAPreviewTabIntoAGroupWithNone_KeepsItAPreview()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right, tag: "a2");
		EditorTab preview = layout.Open(documentUri: Uri("p"), tag: "p", group: a.Group, isPreview: true);

		layout.Move(preview, beside.Group!);

		Assert.IsTrue(preview.IsPreview);
	}

	[TestMethod]
	public void ThePreviewTab_ReplacedWhileShown_LeavesTheNewTabShownOnActivation()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab preview = layout.Open(Uri("p"), tag: "p", isPreview: true);
		EditorTab next = layout.Open(documentUri: Uri("q"), tag: "q", activate: false, isPreview: true);

		Assert.IsFalse(preview.IsOpen);
		Assert.AreEqual("a q", Names(layout.ActiveGroup));
		Assert.AreSame(a, layout.ActiveTab, "A replaced tab that was shown gives the group to the tab used before it when the new one is not shown.");
		Assert.IsTrue(next.IsPreview);
	}

	[TestMethod]
	public void KeepOpen_OfAClosedTabOrANull_Throws()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));

		layout.Remove(a);

		Assert.ThrowsExactly<ArgumentException>(() => layout.KeepOpen(a));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.KeepOpen(null!));
	}

	[TestMethod]
	public void Activate_ATabOfAnotherGroup_MakesThatGroupActive()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right);

		Assert.AreSame(beside.Group, layout.ActiveGroup);

		layout.Activate(a);

		Assert.AreSame(a.Group, layout.ActiveGroup);
		Assert.AreSame(a, layout.ActiveTab);
	}

	[TestMethod]
	public void Select_ATabOfAnotherGroup_ShowsItWithoutActivatingItsGroupOrReorderingTheGroups()
	{
		var layout = new EditorLayout();

		EditorTab a1 = layout.Open(Uri("a1"));
		EditorTab a2 = layout.Open(Uri("a2"));
		EditorTab b = layout.Split(tab: a1, direction: EditorSplitDirection.Right, tag: "b", documentUri: Uri("b"));
		EditorTab c = layout.Split(tab: b, direction: EditorSplitDirection.Right, tag: "c", documentUri: Uri("c"));

		int changed = 0;

		layout.Changed += (_, _) => changed++;
		layout.Select(a1);

		Assert.AreSame(a1, a1.Group!.ActiveTab);
		Assert.AreSame(a1, a1.Group.RecentTabs[0], "The tab is the most recent one of its group.");
		Assert.AreSame(c.Group, layout.ActiveGroup);
		Assert.AreEqual(1, changed);

		layout.Select(a1);

		Assert.AreEqual(1, changed, "A tab that is shown already changes nothing.");

		layout.Remove(c);

		Assert.AreSame(b.Group, layout.ActiveGroup, "The group that was used before the closed one is not the group that was selected in.");
		Assert.IsTrue(a2.IsOpen);
	}

	[TestMethod]
	public void FindTab_LooksInTheActiveGroupFirst()
	{
		var layout = new EditorLayout();

		EditorTab first = layout.Open(Uri("a"), tag: "first");
		EditorTab beside = layout.Split(first, EditorSplitDirection.Right, tag: "beside");

		Assert.AreSame(beside, layout.FindTab(Uri("a")));

		layout.Activate(first);

		Assert.AreSame(first, layout.FindTab(Uri("a")));
		Assert.AreSame(beside, layout.FindTab(Uri("a"), beside.Group));
		Assert.IsNull(layout.FindTab(Uri("b")));
		Assert.AreSequenceEqual([first, beside], layout.FindTabs(Uri("a")));
	}

	[TestMethod]
	public void RenameDocument_RetargetsTheTabsOfEveryGroupInPlace()
	{
		var layout = new EditorLayout();
		int changes = 0;

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right, tag: "a2");

		layout.Changed += (_, _) => changes++;
		layout.RenameDocument(Uri("a"), Uri("renamed"));

		Assert.AreEqual(Uri("renamed"), a.DocumentUri);
		Assert.AreEqual(Uri("renamed"), beside.DocumentUri);
		Assert.AreEqual(Uri("b"), b.DocumentUri);
		Assert.AreEqual("a b", Names(a.Group!));
		Assert.AreEqual(1, changes);

		layout.RenameDocument(Uri("missing"), Uri("other"));

		Assert.AreEqual(1, changes);
	}

	[TestMethod]
	public void TheIdentityPolicy_DecidesWhichSpellingsNameOneDocument()
	{
		var caseInsensitive = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };
		var layout = new EditorLayout(caseInsensitive);

		string folder = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "layout-identity"));

		EditorTab lower = layout.Open(DocumentUri.FromLocalPath(Path.Combine(folder, "file.txt")));
		EditorTab upper = layout.Open(DocumentUri.FromLocalPath(Path.Combine(folder, "FILE.TXT")));

		Assert.AreSame(lower, upper);
		Assert.IsNotNull(layout.FindTab(DocumentUri.FromLocalPath(Path.Combine(folder, "File.Txt"))));
	}

	[TestMethod]
	public void ATabOfAnotherLayoutOrAClosedTab_IsRejected()
	{
		var layout = new EditorLayout();
		var other = new EditorLayout();

		EditorTab mine = layout.Open(Uri("a"));
		EditorTab foreign = other.Open(Uri("a"));

		layout.Remove(layout.Open(Uri("b")));

		Assert.ThrowsExactly<ArgumentException>(() => layout.Activate(foreign));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Select(foreign));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Pin(foreign));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Remove(foreign));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Split(foreign, EditorSplitDirection.Right));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Move(mine, other.ActiveGroup));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Open(Uri("a"), group: other.ActiveGroup));

		EditorTab closed = layout.Open(Uri("c"));

		layout.Remove(closed);

		Assert.ThrowsExactly<ArgumentException>(() => layout.Activate(closed));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Select(closed));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Unpin(closed));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Move(closed, layout.ActiveGroup));
	}

	[TestMethod]
	public void AGroupThatLeftTheLayout_IsRejected()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right);

		EditorGroup gone = beside.Group!;

		layout.Remove(beside);

		Assert.ThrowsExactly<ArgumentException>(() => layout.Open(Uri("b"), group: gone));
		Assert.ThrowsExactly<ArgumentException>(() => layout.FindTab(Uri("a"), gone));
	}

	[TestMethod]
	public void ASplitDirectionThatIsNoMember_IsRejected()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));

		Assert.ThrowsExactly<System.ComponentModel.InvalidEnumArgumentException>(() => layout.Split(a, (EditorSplitDirection)0));
		Assert.HasCount(1, layout.Groups);
	}

	[TestMethod]
	public void NullArguments_Throw()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));

		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Open(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.FindTab(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.FindTabs(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Activate(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Select(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Pin(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Unpin(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Remove(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Split(null!, EditorSplitDirection.Right));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Move(null!, layout.ActiveGroup));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Move(a, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.RenameDocument(null!, Uri("a")));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.RenameDocument(Uri("a"), null!));
	}

	private static DocumentUri Uri(string name) => TestDocumentUris.Of(name);

	private static string Name(EditorTab tab) => (string)tab.Tag!;

	private static string Names(EditorGroup group) => string.Join(' ', group.Tabs.Select(Name));
}
