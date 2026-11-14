using Nickelony.CodeKit.Documents.Views.Tabs;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class EditorLayoutTests
{
	[TestMethod]
	public void Split_ThreeColumns_AreOneSplitOfThreeChildren()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab c = layout.Split(a, EditorSplitKind.Right, tag: "c");
		EditorTab b = layout.Split(a, EditorSplitKind.Right, tag: "b");

		var root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreEqual(EditorSplitOrientation.Columns, root.Orientation);
		Assert.AreSequenceEqual(new[] { a.Group, b.Group, c.Group }, root.Children);
		Assert.IsTrue(root.Children.All(child => ReferenceEquals(child.Parent, root)));
	}

	[TestMethod]
	public void Remove_AChildOfASplitOfThree_GivesItsShareToTheOthersInProportion()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab c = layout.Split(a, EditorSplitKind.Right);
		EditorTab b = layout.Split(a, EditorSplitKind.Right);

		var root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreSequenceEqual(new[] { 0.25, 0.25, 0.5 }, root.Sizes);

		layout.Remove(a);

		Assert.AreSequenceEqual(new[] { b.Group, c.Group }, root.Children);
		Assert.AreEqual(2, root.Sizes.Count);
		Assert.AreEqual(1.0 / 3, root.Sizes[0], 1e-9);
		Assert.AreEqual(2.0 / 3, root.Sizes[1], 1e-9);
	}

	[TestMethod]
	public void Remove_TheOtherChildOfANestedSplit_JoinsTheRemainingSplitIntoItsParent()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Split(a, EditorSplitKind.Right);
		EditorTab c = layout.Split(b, EditorSplitKind.Down);
		EditorTab d = layout.Split(c, EditorSplitKind.Right);

		// Columns [a, rows [b, columns [c, d]]].
		var root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		layout.Remove(b);

		// The rows split is left with the columns [c, d], which joins the root of the same orientation.
		Assert.AreSame(layout.MainArea.Root, root);
		Assert.AreSequenceEqual(new[] { a.Group, c.Group, d.Group }, root.Children);
		Assert.AreEqual(0.5, root.Sizes[0], 1e-9);
		Assert.AreEqual(0.25, root.Sizes[1], 1e-9);
		Assert.AreEqual(0.25, root.Sizes[2], 1e-9);
		Assert.IsTrue(root.Children.All(child => ReferenceEquals(child.Parent, root)));
	}

	[TestMethod]
	public void SetSizes_ScalesTheSharesToOne_AndRaisesChangedOnce()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));

		layout.Split(a, EditorSplitKind.Right);

		var root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);
		int changed = 0;

		layout.Changed += (_, _) => changed++;
		layout.SetSizes(root, [1, 3]);

		Assert.AreSequenceEqual(new[] { 0.25, 0.75 }, root.Sizes);
		Assert.AreEqual(1, changed);
	}

	[TestMethod]
	public void SetSizes_AChangeUnderAMillionth_ChangesNothingAndRaisesNothing()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));

		layout.Split(a, EditorSplitKind.Right);

		var root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);
		int changed = 0;

		layout.Changed += (_, _) => changed++;
		layout.SetSizes(root, [0.5 + 1e-7, 0.5 - 1e-7]);

		Assert.AreSequenceEqual(new[] { 0.5, 0.5 }, root.Sizes);
		Assert.AreEqual(0, changed);
	}

	[TestMethod]
	public void SetSizes_AnUnreadableSize_ThrowsAndChangesNothing()
	{
		var layout = new EditorLayout();
		var other = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab beside = layout.Split(a, EditorSplitKind.Right);

		other.Split(other.Open(Uri("a")), EditorSplitKind.Right);

		var root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.ThrowsExactly<ArgumentException>(() => layout.SetSizes(root, [1]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetSizes(root, [1, 2, 3]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetSizes(root, [1, 0]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetSizes(root, [1, -1]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetSizes(root, [1, double.NaN]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetSizes(root, [1, double.PositiveInfinity]));
		Assert.ThrowsExactly<ArgumentException>(() => layout.SetSizes(Assert.IsInstanceOfType<EditorSplit>(other.MainArea.Root), [1, 1]));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.SetSizes(null!, [1, 1]));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.SetSizes(root, null!));
		Assert.AreSequenceEqual(new[] { 0.5, 0.5 }, root.Sizes);

		layout.Remove(beside);

		Assert.ThrowsExactly<ArgumentException>(() => layout.SetSizes(root, [1, 1]), "A split that the layout replaced is no part of it.");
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
