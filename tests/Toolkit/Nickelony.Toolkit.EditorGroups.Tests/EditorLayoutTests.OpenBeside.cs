namespace Nickelony.Toolkit.EditorGroups.Tests;

public sealed partial class EditorLayoutTests
{
	[TestMethod]
	public void OpenBeside_AsAPreview_LeavesThePreviewTabOfEveryOtherGroupOpen()
	{
		var layout = new EditorLayout();

		EditorTab code = layout.Open(Uri("code"), tag: "code", isPreview: true);
		var closed = new List<TabClosedEventArgs>();

		layout.TabClosed += (_, e) => closed.Add(e);

		EditorTab lookup = layout.OpenBeside(documentUri: Uri("lookup"), beside: code.Group!, direction: EditorSplitDirection.Right, tag: "lookup", isPreview: true);

		Assert.IsTrue(code.IsOpen);
		Assert.IsTrue(code.IsPreview);
		Assert.IsTrue(lookup.IsPreview);
		Assert.AreNotSame(code.Group, lookup.Group);
		Assert.AreSame(lookup, Assert.ContainsSingle(lookup.Group!.Tabs));
		Assert.AreEqual("lookup", lookup.Tag);
		Assert.IsEmpty(closed);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreEqual(EditorSplitOrientation.Columns, root.Orientation);
		Assert.AreSequenceEqual([code.Group, lookup.Group], root.Children);
	}

	[TestMethod]
	public void OpenBeside_ThenOpenAsAPreviewInTheNewGroup_ReplacesOnlyThePreviewOfThatGroup()
	{
		var layout = new EditorLayout();

		EditorTab code = layout.Open(Uri("code"), isPreview: true);
		EditorTab first = layout.OpenBeside(documentUri: Uri("first"), beside: code.Group!, direction: EditorSplitDirection.Down, isPreview: true);
		EditorTab second = layout.Open(Uri("second"), group: first.Group, isPreview: true);

		Assert.IsTrue(code.IsOpen);
		Assert.IsFalse(first.IsOpen);
		Assert.AreSame(second, Assert.ContainsSingle(second.Group!.Tabs));
		Assert.AreEqual(EditorSplitOrientation.Rows, Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root).Orientation);
	}

	[TestMethod]
	public void OpenBeside_WithoutAPreviewFlag_OpensAnOrdinaryTab()
	{
		var layout = new EditorLayout();

		EditorTab code = layout.Open(Uri("code"));
		EditorTab beside = layout.OpenBeside(documentUri: Uri("beside"), beside: code.Group!, direction: EditorSplitDirection.Left);

		Assert.IsFalse(beside.IsPreview);
		Assert.IsFalse(beside.IsPinned);
		Assert.AreSequenceEqual([beside.Group, code.Group], layout.MainArea.Groups);
	}

	[TestMethod]
	public void OpenBeside_ByDefault_MakesTheNewTabTheActiveTab()
	{
		var layout = new EditorLayout();

		EditorTab code = layout.Open(Uri("code"));
		EditorTab beside = layout.OpenBeside(documentUri: Uri("beside"), beside: code.Group!, direction: EditorSplitDirection.Right);

		Assert.AreSame(beside.Group, layout.ActiveGroup);
		Assert.AreSame(beside, layout.ActiveTab);
		Assert.AreSame(beside, beside.Group!.ActiveTab);
	}

	[TestMethod]
	public void OpenBeside_WithoutActivation_KeepsTheActiveGroupAndStillShowsTheTabInItsGroup()
	{
		var layout = new EditorLayout();

		EditorTab code = layout.Open(Uri("code"));
		EditorGroup codeGroup = code.Group!;

		EditorTab beside = layout.OpenBeside(documentUri: Uri("beside"), beside: codeGroup, direction: EditorSplitDirection.Right, activate: false);

		Assert.AreSame(codeGroup, layout.ActiveGroup);
		Assert.AreSame(code, layout.ActiveTab);
		Assert.AreSame(beside, beside.Group!.ActiveTab);
		Assert.AreSequenceEqual([codeGroup, beside.Group], layout.MainArea.Groups);
	}

	[TestMethod]
	public void OpenBeside_ADocumentThatAnotherGroupShows_GetsATabOfItsOwn()
	{
		var layout = new EditorLayout();

		EditorTab code = layout.Open(Uri("a"), tag: "code");
		EditorTab beside = layout.OpenBeside(documentUri: Uri("a"), beside: code.Group!, direction: EditorSplitDirection.Right, tag: "beside");

		Assert.AreNotSame(code, beside);
		Assert.AreEqual(2, layout.FindTabs(Uri("a")).Count);
		Assert.AreEqual("code", code.Tag);
	}

	[TestMethod]
	public void OpenBeside_BesideAGroupOfAFloatingArea_StaysInThatArea()
	{
		var layout = new EditorLayout();

		layout.Open(Uri("a"));

		EditorTab b = layout.Open(Uri("b"));
		EditorArea area = layout.Float(b);
		EditorTab c = layout.OpenBeside(documentUri: Uri("c"), beside: (EditorGroup)area.Root, direction: EditorSplitDirection.Right);

		Assert.AreSame(area, c.Group!.Area);
		Assert.IsInstanceOfType<EditorSplit>(area.Root);
	}

	[TestMethod]
	public void OpenBeside_RaisesChangedOnce()
	{
		var layout = new EditorLayout();

		EditorTab code = layout.Open(Uri("code"));
		int changed = 0;

		layout.Changed += (_, _) => changed++;

		layout.OpenBeside(documentUri: Uri("beside"), beside: code.Group!, direction: EditorSplitDirection.Right, isPreview: true);

		Assert.AreEqual(1, changed);
	}

	[TestMethod]
	public void OpenBeside_WithAForeignOrStaleGroupOrABadDirection_IsRejected()
	{
		var layout = new EditorLayout();
		var other = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab foreign = other.Open(Uri("a"));

		EditorGroup stale = layout.Split(a, EditorSplitDirection.Right).Group!;

		layout.Remove(stale.Tabs[0]);

		Assert.ThrowsExactly<ArgumentException>(() => layout.OpenBeside(Uri("b"), foreign.Group!, EditorSplitDirection.Right));
		Assert.ThrowsExactly<ArgumentException>(() => layout.OpenBeside(Uri("b"), stale, EditorSplitDirection.Right));
		Assert.ThrowsExactly<System.ComponentModel.InvalidEnumArgumentException>(() => layout.OpenBeside(Uri("b"), a.Group!, (EditorSplitDirection)9));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.OpenBeside(null!, a.Group!, EditorSplitDirection.Right));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.OpenBeside(Uri("b"), null!, EditorSplitDirection.Right));
		Assert.AreSequenceEqual([a.Group], layout.Groups);
	}
}
