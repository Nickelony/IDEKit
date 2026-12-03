namespace Nickelony.Toolkit.EditorGroups.Tests;

public sealed partial class EditorLayoutTests
{
	[TestMethod]
	public void Split_ThreeColumns_AreOneSplitOfThreeChildren()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab c = layout.Split(a, EditorSplitDirection.Right, tag: "c");
		EditorTab b = layout.Split(a, EditorSplitDirection.Right, tag: "b");

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreEqual(EditorSplitOrientation.Columns, root.Orientation);
		Assert.AreSequenceEqual([a.Group, b.Group, c.Group], root.Children);
		Assert.IsTrue(root.Children.All(child => ReferenceEquals(child.Parent, root)));
	}

	[TestMethod]
	public void Remove_AChildOfASplitOfThree_GivesItsShareToTheOthersInProportion()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab c = layout.Split(a, EditorSplitDirection.Right);
		EditorTab b = layout.Split(a, EditorSplitDirection.Right);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreSequenceEqual([0.25, 0.25, 0.5], root.Shares);

		layout.Remove(a);

		Assert.AreSequenceEqual([b.Group, c.Group], root.Children);
		Assert.AreEqual(2, root.Shares.Count);
		Assert.AreEqual(1.0 / 3, root.Shares[0], 1e-9);
		Assert.AreEqual(2.0 / 3, root.Shares[1], 1e-9);
	}

	[TestMethod]
	public void Remove_TheOtherChildOfANestedSplit_JoinsTheRemainingSplitIntoItsParent()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Split(a, EditorSplitDirection.Right);
		EditorTab c = layout.Split(b, EditorSplitDirection.Down);
		EditorTab d = layout.Split(c, EditorSplitDirection.Right);

		// Columns [a, rows [b, columns [c, d]]].
		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		layout.Remove(b);

		// The rows split is left with the columns [c, d], which joins the root of the same orientation.
		Assert.AreSame(layout.MainArea.Root, root);
		Assert.AreSequenceEqual([a.Group, c.Group, d.Group], root.Children);
		Assert.AreEqual(0.5, root.Shares[0], 1e-9);
		Assert.AreEqual(0.25, root.Shares[1], 1e-9);
		Assert.AreEqual(0.25, root.Shares[2], 1e-9);
		Assert.IsTrue(root.Children.All(child => ReferenceEquals(child.Parent, root)));
	}

	[TestMethod]
	public void SetShares_ScalesTheSharesToOne_AndRaisesChangedOnce()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));

		layout.Split(a, EditorSplitDirection.Right);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);
		int changed = 0;

		layout.Changed += (_, _) => changed++;
		layout.SetShares(root, [1, 3]);

		Assert.AreSequenceEqual([0.25, 0.75], root.Shares);
		Assert.AreEqual(1, changed);
	}

	[TestMethod]
	public void SetShares_AChangeUnderAMillionth_ChangesNothingAndRaisesNothing()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));

		layout.Split(a, EditorSplitDirection.Right);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);
		int changed = 0;

		layout.Changed += (_, _) => changed++;
		layout.SetShares(root, [0.5 + 1e-7, 0.5 - 1e-7]);

		Assert.AreSequenceEqual([0.5, 0.5], root.Shares);
		Assert.AreEqual(0, changed);
	}

	[TestMethod]
	public void SetShares_AnUnreadableShare_ThrowsAndChangesNothing()
	{
		var layout = new EditorLayout();
		var other = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab beside = layout.Split(a, EditorSplitDirection.Right);

		other.Split(other.Open(Uri("a")), EditorSplitDirection.Right);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.ThrowsExactly<ArgumentException>(() => layout.SetShares(root, [1]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetShares(root, [1, 2, 3]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetShares(root, [1, 0]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetShares(root, [1, -1]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetShares(root, [1, double.NaN]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetShares(root, [1, double.PositiveInfinity]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetShares(Assert.IsInstanceOfType<EditorSplit>(other.MainArea.Root), [1, 1]));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.SetShares(null!, [1, 1]));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.SetShares(root, null!));
		Assert.AreSequenceEqual([0.5, 0.5], root.Shares);

		layout.Remove(beside);

		Assert.ThrowsExactly<ArgumentException>(() => layout.SetShares(root, [1, 1]), "A split that the layout replaced is no part of it.");
	}

	[TestMethod]
	public void SetTag_StoresTheTagAndRaisesChangedOnce()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "first");
		int changed = 0;

		layout.Changed += (_, _) => changed++;

		layout.SetTag(a, "second");
		layout.SetTag(a, "second");

		Assert.AreEqual("second", a.Tag);
		Assert.AreEqual(1, changed);

		layout.SetTag(a, null);

		Assert.IsNull(a.Tag);
		Assert.AreEqual(2, changed);
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.SetTag(null!, "x"));

		layout.Remove(a);

		Assert.ThrowsExactly<ArgumentException>(() => layout.SetTag(a, "x"));
	}
}
