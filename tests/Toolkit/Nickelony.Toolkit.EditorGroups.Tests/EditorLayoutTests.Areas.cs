using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.EditorGroups.Tests;

public sealed partial class EditorLayoutTests
{
	[TestMethod]
	public void ANewLayout_HoldsTheMainAreaAndNoFloatingArea()
	{
		var layout = new EditorLayout();

		Assert.IsFalse(layout.MainArea.IsFloating);
		Assert.IsEmpty(layout.FloatingAreas);
		Assert.AreSame(layout.ActiveGroup, Assert.ContainsSingle(layout.MainArea.Groups));
		Assert.AreSame(layout.MainArea, layout.ActiveGroup.Area);
		Assert.IsFalse(string.IsNullOrEmpty(layout.MainArea.Id));
		Assert.IsFalse(string.IsNullOrEmpty(layout.ActiveGroup.Id));
		Assert.IsNull(layout.MainArea.Bounds);
	}

	[TestMethod]
	public void EveryGroupAndAreaOfALayout_HasItsOwnId_AfterSplitsFloatsAndCloses()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));
		EditorTab right = layout.Split(a, EditorSplitDirection.Right);

		layout.Float(b);
		layout.Remove(right);
		layout.Split(a, EditorSplitDirection.Down);
		layout.Float(a);

		Assert.HasCount(layout.Groups.Count, layout.Groups.Select(group => group.Id).Distinct());

		string[] areaIds = [layout.MainArea.Id, .. layout.FloatingAreas.Select(area => area.Id)];

		Assert.HasCount(areaIds.Length, areaIds.Distinct());
	}

	[TestMethod]
	public void TheMainAreaBounds_AreRejected_AndAFloatingAreaRaisesChangedWhenTheyDiffer()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));

		Assert.ThrowsExactly<InvalidOperationException>(() => layout.MainArea.Bounds = new WindowBounds(X: 0, Y: 0, Width: 10, Height: 10));
		Assert.ThrowsExactly<InvalidOperationException>(() => layout.MainArea.IsMaximized = true);

		EditorArea area = layout.Float(b);
		int changed = 0;

		layout.Changed += (_, _) => changed++;

		area.Bounds = new WindowBounds(X: 10, Y: 20, Width: 300, Height: 200);
		area.Bounds = new WindowBounds(X: 10, Y: 20, Width: 300, Height: 200);
		area.IsMaximized = true;
		area.IsMaximized = true;

		Assert.AreEqual(new WindowBounds(X: 10, Y: 20, Width: 300, Height: 200), area.Bounds);
		Assert.IsTrue(area.IsMaximized);
		Assert.AreEqual(2, changed);
		Assert.IsTrue(a.IsOpen);

		layout.Remove(b);

		int afterRemove = changed;

		area.Bounds = null;

		Assert.AreEqual(afterRemove, changed, "An area that left the layout raises nothing.");
	}

	[TestMethod]
	public void Float_ATabOfAGroupWithOthers_MakesAFloatingAreaThatKeepsPinPreviewAndTag()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab c = layout.Open(Uri("c"), tag: "c", isPreview: true);

		layout.Pin(b);

		var closed = new List<TabClosedEventArgs>();
		int changed = 0;

		layout.TabClosed += (_, e) => closed.Add(e);
		layout.Changed += (_, _) => changed++;

		EditorArea area = layout.Float(b, new WindowBounds(X: 5, Y: 6, Width: 400, Height: 300));

		Assert.IsTrue(area.IsFloating);
		Assert.AreSame(area, Assert.ContainsSingle(layout.FloatingAreas));
		Assert.AreEqual(new WindowBounds(X: 5, Y: 6, Width: 400, Height: 300), area.Bounds);
		Assert.IsFalse(area.IsMaximized);

		EditorGroup floated = Assert.IsInstanceOfType<EditorGroup>(area.Root);

		Assert.AreSame(b, Assert.ContainsSingle(floated.Tabs));
		Assert.AreSame(floated, b.Group);
		Assert.IsTrue(b.IsPinned);
		Assert.AreEqual("b", b.Tag);
		Assert.AreSame(b, floated.ActiveTab);
		Assert.AreSame(floated, layout.ActiveGroup);
		Assert.AreEqual("a c", Names(layout.MainArea.Groups[0]));
		Assert.IsTrue(c.IsPreview);
		Assert.IsEmpty(closed);
		Assert.AreEqual(1, changed);
		Assert.AreSequenceEqual([layout.MainArea.Groups[0], floated], layout.Groups);
		Assert.AreSame(b, layout.FindTab(Uri("b")), "A floated tab is found like any other.");
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public void Float_TheOnlyTabOfAGroup_FloatsTheGroupAndKeepsItsIdentity()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Split(a, EditorSplitDirection.Right, tag: "b");

		EditorGroup group = b.Group!;
		string id = group.Id;

		EditorArea area = layout.Float(b);

		Assert.AreSame(group, area.Root);
		Assert.AreEqual(id, group.Id);
		Assert.AreSame(area, group.Area);
		Assert.AreSame(layout.MainArea, a.Group!.Area);
		Assert.AreSame(a.Group, layout.MainArea.Root, "The group that was left alone takes the room.");
	}

	[TestMethod]
	public void Float_AGroup_KeepsItsTabsItsOrderOfUseAndItsIdentity()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab c = layout.Open(Uri("c"), tag: "c");

		layout.Activate(a);
		layout.Activate(c);

		EditorGroup group = a.Group!;
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right, tag: "beside");

		EditorArea area = layout.Float(group);

		Assert.AreSame(group, area.Root);
		Assert.AreEqual("a b c", Names(group));
		Assert.AreSequenceEqual([c, a, b], group.RecentTabs);
		Assert.AreSame(c, group.ActiveTab);
		Assert.AreSame(beside.Group, layout.MainArea.Root);
		Assert.AreSame(beside.Group, layout.MainArea.Root);
	}

	[TestMethod]
	public void Float_TheOnlyGroupOfTheMainArea_LeavesANewEmptyGroupBehind()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorGroup group = a.Group!;

		EditorArea area = layout.Float(group);

		Assert.AreSame(group, area.Root);

		EditorGroup left = Assert.IsInstanceOfType<EditorGroup>(layout.MainArea.Root);

		Assert.AreNotSame(group, left);
		Assert.IsEmpty(left.Tabs);
		Assert.AreSame(layout.MainArea, left.Area);
		Assert.AreSame(group, layout.ActiveGroup, "The focus goes with the window that was floated.");
	}

	[TestMethod]
	public void Float_AGroupThatIsTheWholeOfAFloatingArea_StaysAndTakesNewBounds()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));

		EditorArea area = layout.Float(b, new WindowBounds(X: 1, Y: 2, Width: 3, Height: 4));
		int changed = 0;

		layout.Changed += (_, _) => changed++;

		Assert.AreSame(area, layout.Float(b));
		Assert.AreSame(area, layout.Float(area.Root as EditorGroup ?? throw new InvalidOperationException()));
		Assert.AreEqual(new WindowBounds(X: 1, Y: 2, Width: 3, Height: 4), area.Bounds);
		Assert.AreEqual(0, changed);

		Assert.AreSame(area, layout.Float(b, new WindowBounds(X: 9, Y: 9, Width: 9, Height: 9)));
		Assert.AreEqual(new WindowBounds(X: 9, Y: 9, Width: 9, Height: 9), area.Bounds);
		Assert.AreEqual(1, changed);
		Assert.HasCount(1, layout.FloatingAreas);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public void Float_AGroupOfAFloatingSplit_MakesAnotherFloatingArea()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));

		EditorArea first = layout.Float(b);
		EditorTab c = layout.Split(b, EditorSplitDirection.Right, tag: "c");

		Assert.AreSame(first, c.Group!.Area, "A floating area splits like the main area.");
		Assert.IsInstanceOfType<EditorSplit>(first.Root);

		EditorArea second = layout.Float(c);

		Assert.AreNotSame(first, second);
		Assert.AreSame(b.Group, first.Root);
		Assert.AreSame(c.Group, second.Root);
		Assert.AreSequenceEqual([first, second], layout.FloatingAreas);
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public void AFloatingArea_ThatLosesItsLastTab_LeavesTheLayout()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));

		EditorArea area = layout.Float(b);

		layout.Remove(b);

		Assert.IsEmpty(layout.FloatingAreas);
		Assert.AreSame(layout.MainArea.Root, layout.ActiveGroup, "The focus falls back to a group that is left.");
		Assert.AreSame(a, layout.ActiveTab);
		Assert.IsNotNull(area);
	}

	[TestMethod]
	public void Move_TheLastTabOfAFloatingGroupToTheMainArea_ClosesTheFloatingArea()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");

		layout.Pin(b);
		layout.Float(b);
		layout.Move(b, a.Group!);

		Assert.IsEmpty(layout.FloatingAreas);
		Assert.AreEqual("b a", Names(a.Group!));
		Assert.IsTrue(b.IsPinned);
		Assert.AreSame(a.Group, layout.ActiveGroup);
	}

	[TestMethod]
	public void Open_AsAPreview_InAFloatingGroup_ReplacesThePreviewOfThatGroupOnly()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab p = layout.Open(Uri("p"), tag: "p", isPreview: true);
		EditorTab q = layout.Open(Uri("q"), tag: "q", isPreview: true);

		Assert.IsFalse(p.IsOpen, "The next preview replaces the preview tab of the group.");

		EditorArea area = layout.Float(q);
		var floated = (EditorGroup)area.Root;

		EditorTab r = layout.Open(documentUri: Uri("r"), tag: "r", group: floated, isPreview: true);
		EditorTab s = layout.Open(documentUri: Uri("s"), tag: "s", group: a.Group, isPreview: true);

		Assert.IsFalse(q.IsOpen);
		Assert.IsTrue(r.IsOpen);
		Assert.IsTrue(s.IsOpen);
		Assert.AreEqual("r", Names(floated));
		Assert.AreEqual("a s", Names(a.Group!));
	}

	[TestMethod]
	public void MoveToNewGroup_MovesTheTabItselfWithItsPinAndTag_AndClosesNothing()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");

		layout.Pin(b);

		var closed = new List<TabClosedEventArgs>();

		layout.TabClosed += (_, e) => closed.Add(e);

		EditorGroup created = layout.MoveToNewGroup(b, a.Group!, EditorSplitDirection.Left);

		Assert.AreSame(b, Assert.ContainsSingle(created.Tabs));
		Assert.AreSame(created, b.Group);
		Assert.IsTrue(b.IsPinned);
		Assert.AreEqual("b", b.Tag);
		Assert.AreSame(created, layout.ActiveGroup);
		Assert.AreSame(b, layout.ActiveTab);
		Assert.IsEmpty(closed);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreEqual(EditorSplitOrientation.Columns, root.Orientation);
		Assert.AreSequenceEqual([created, a.Group], root.Children);
		Assert.AreEqual("a", Names(a.Group!));
	}

	[TestMethod]
	public void MoveToNewGroup_TheOnlyTabOfAGroup_RemovesTheGroupItLeft()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Split(a, EditorSplitDirection.Right);

		EditorGroup source = b.Group!;

		EditorGroup created = layout.MoveToNewGroup(b, a.Group!, EditorSplitDirection.Down);

		Assert.AreNotSame(source, created);
		Assert.AreSequenceEqual([a.Group, created], layout.Groups);
		Assert.AreEqual(EditorSplitOrientation.Rows, Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root).Orientation);
		Assert.AreSame(b, created.ActiveTab);
	}

	[TestMethod]
	public void MoveToNewGroup_TheOnlyTabOfAGroupBesideItsOwnGroup_ChangesNothing()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorGroup group = a.Group!;
		int changed = 0;

		layout.Changed += (_, _) => changed++;

		Assert.AreSame(group, layout.MoveToNewGroup(a, group, EditorSplitDirection.Right));
		Assert.AreSame(group, layout.MainArea.Root);
		Assert.AreEqual(0, changed);
	}

	[TestMethod]
	public void MoveToNewGroup_BesideAGroupOfAFloatingArea_StaysInThatArea()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));

		EditorArea area = layout.Float(b);
		EditorTab c = layout.Open(Uri("c"), tag: "c");

		EditorGroup created = layout.MoveToNewGroup(c, (EditorGroup)area.Root, EditorSplitDirection.Right);

		Assert.AreSame(area, created.Area);
		Assert.AreSame(created, c.Group);
		Assert.IsInstanceOfType<EditorSplit>(area.Root);
		Assert.AreSame(a.Group, layout.MainArea.Root);
	}

	[TestMethod]
	public void MoveGroup_BesideAnotherGroup_KeepsTheTabsAndTheIdentity()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Split(a, EditorSplitDirection.Right, tag: "b");
		EditorTab c = layout.Split(b, EditorSplitDirection.Right, tag: "c");

		EditorGroup moved = a.Group!;
		string id = moved.Id;

		layout.MoveGroup(moved, c.Group!, EditorSplitDirection.Right);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreSequenceEqual([b.Group, c.Group, moved], root.Children);
		Assert.AreEqual(id, moved.Id);
		Assert.AreSame(a, Assert.ContainsSingle(moved.Tabs));
		Assert.AreSame(moved, a.Group);
		Assert.AreEqual(1.0, root.Shares.Sum(), 1e-9);
	}

	[TestMethod]
	public void MoveGroup_ToAnotherArea_AndBack_KeepsTheTabState()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab p = layout.Open(Uri("p"), tag: "p", isPreview: true);

		layout.Pin(a);

		EditorGroup group = a.Group!;
		EditorArea area = layout.Float(b);

		var floated = (EditorGroup)area.Root;

		layout.MoveGroup(floated, group, EditorSplitDirection.Right);

		Assert.IsEmpty(layout.FloatingAreas, "A group that was the whole of a floating area closes the area.");
		Assert.IsEmpty(area.Groups, "An area that left the layout lists no group, though the group it held lives on in another area.");
		Assert.AreSame(floated, b.Group);
		Assert.AreSame(layout.MainArea, floated.Area);
		Assert.AreEqual("a p", Names(group));
		Assert.IsTrue(a.IsPinned);
		Assert.IsTrue(p.IsPreview);
		Assert.AreEqual("b", b.Tag);

		EditorArea again = layout.Float(floated);

		Assert.AreSame(floated, again.Root);
		Assert.AreSame(b, floated.ActiveTab);
		Assert.AreSame(group, layout.MainArea.Root);
	}

	[TestMethod]
	public void MoveGroup_TheOnlyGroupOfTheMainAreaBesideAFloatingGroup_LeavesAnEmptyGroupInTheMainArea()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));

		EditorArea area = layout.Float(b);
		EditorGroup main = a.Group!;

		layout.MoveGroup(main, (EditorGroup)area.Root, EditorSplitDirection.Down);

		Assert.AreSame(area, main.Area);

		EditorGroup left = Assert.IsInstanceOfType<EditorGroup>(layout.MainArea.Root);

		Assert.AreNotSame(main, left);
		Assert.IsEmpty(left.Tabs);
		Assert.AreEqual(EditorSplitOrientation.Rows, Assert.IsInstanceOfType<EditorSplit>(area.Root).Orientation);
	}

	[TestMethod]
	public void MergeGroup_MergesTheTabsByTheRuleOfMove()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab pinned = layout.Open(Uri("x"), tag: "x");

		layout.Pin(pinned);

		EditorTab a2 = layout.Split(a, EditorSplitDirection.Right, tag: "a2");
		EditorTab c = layout.Open(Uri("c"), tag: "c", group: a2.Group);
		EditorTab y = layout.Open(Uri("y"), tag: "y", group: a2.Group);

		layout.Pin(y);

		var closed = new List<TabClosedEventArgs>();

		layout.TabClosed += (_, e) => closed.Add(e);
		layout.Activate(c);

		layout.MergeGroup(a2.Group!, a.Group!);

		Assert.AreSame(layout.MainArea.Root, a.Group, "The group that merged left the layout.");
		Assert.AreEqual("x y a b c", Names(a.Group!));
		Assert.IsFalse(a2.IsOpen, "The tab of a document that the target shows closes.");
		Assert.AreSame(a2, Assert.ContainsSingle(closed).Tab);
		Assert.IsFalse(closed[0].IsLastTabOfDocument);
		Assert.AreSame(c, a.Group!.ActiveTab, "The tab the merged group showed is shown.");
		Assert.AreSame(a.Group, layout.ActiveGroup);
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public void MoveGroup_BesideItself_ChangesNothing()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		int changed = 0;

		layout.Changed += (_, _) => changed++;

		layout.MoveGroup(a.Group!, a.Group!, EditorSplitDirection.Right);
		layout.MergeGroup(a.Group!, a.Group!);

		Assert.AreEqual(0, changed);
		Assert.AreSame(a.Group, layout.MainArea.Root);
	}

	[TestMethod]
	public void Activate_ATabOfAFloatingArea_MakesItsGroupActive()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));

		layout.Float(b);
		layout.Activate(a);

		Assert.AreSame(a.Group, layout.ActiveGroup);

		layout.Activate(b);

		Assert.AreSame(b.Group, layout.ActiveGroup);
		Assert.IsTrue(layout.ActiveGroup.Area.IsFloating);
		Assert.AreSame(b, layout.ActiveTab);
	}

	[TestMethod]
	public void RenameDocument_AndFindTabs_SeeTheTabsOfFloatingAreas()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));
		EditorTab a2 = layout.Split(a, EditorSplitDirection.Right);

		layout.Float(a2);
		layout.RenameDocument(Uri("a"), Uri("renamed"));

		Assert.AreEqual(Uri("renamed"), a.DocumentUri);
		Assert.AreEqual(Uri("renamed"), a2.DocumentUri);
		Assert.AreSequenceEqual([a, a2], layout.FindTabs(Uri("renamed")));
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public void AGroupOrAreaOperation_WithAForeignOrStaleGroup_IsRejected()
	{
		var layout = new EditorLayout();
		var other = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Open(Uri("b"));
		EditorTab foreign = other.Open(Uri("a"));

		EditorGroup stale = layout.Split(a, EditorSplitDirection.Right).Group!;

		layout.Remove(stale.Tabs[0]);

		Assert.ThrowsExactly<ArgumentException>(() => layout.Float(foreign.Group!));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Float(stale));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Float(foreign));
		Assert.ThrowsExactly<ArgumentException>(() => layout.MoveGroup(a.Group!, foreign.Group!, EditorSplitDirection.Right));
		Assert.ThrowsExactly<ArgumentException>(() => layout.MoveGroup(stale, a.Group!, EditorSplitDirection.Right));
		Assert.ThrowsExactly<ArgumentException>(() => layout.MergeGroup(a.Group!, foreign.Group!));
		Assert.ThrowsExactly<ArgumentException>(() => layout.MergeGroup(stale, a.Group!));
		Assert.ThrowsExactly<ArgumentException>(() => layout.MoveToNewGroup(b, foreign.Group!, EditorSplitDirection.Right));
		Assert.ThrowsExactly<ArgumentException>(() => layout.MoveToNewGroup(foreign, a.Group!, EditorSplitDirection.Right));
		Assert.ThrowsExactly<System.ComponentModel.InvalidEnumArgumentException>(() => layout.MoveToNewGroup(b, a.Group!, (EditorSplitDirection)9));
		Assert.ThrowsExactly<System.ComponentModel.InvalidEnumArgumentException>(() => layout.MoveGroup(b.Group!, a.Group!, (EditorSplitDirection)0));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Float((EditorTab)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Float((EditorGroup)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.MoveGroup(null!, a.Group!, EditorSplitDirection.Right));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.MoveGroup(a.Group!, null!, EditorSplitDirection.Right));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.MergeGroup(null!, a.Group!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.MergeGroup(a.Group!, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.MoveToNewGroup(null!, a.Group!, EditorSplitDirection.Right));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.MoveToNewGroup(b, null!, EditorSplitDirection.Right));
	}
}
