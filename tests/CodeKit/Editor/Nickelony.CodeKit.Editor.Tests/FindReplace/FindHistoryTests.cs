namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class FindHistoryTests
{
	[TestMethod]
	public void Add_PutsTheNewestTextFirst()
	{
		var history = new FindHistory();

		Assert.IsTrue(history.Add("one"));
		Assert.IsTrue(history.Add("two"));
		Assert.IsTrue(history.Add("three"));

		Assert.AreSequenceEqual(["three", "two", "one"], history.Items);
	}

	[TestMethod]
	public void Add_ATextThatIsHeld_MovesToTheFrontAndIsHeldOnce()
	{
		var history = new FindHistory();

		history.Add("one");
		history.Add("two");
		history.Add("three");

		Assert.IsTrue(history.Add("one"));
		Assert.AreSequenceEqual(["one", "three", "two"], history.Items);
		Assert.IsFalse(history.Add("one"));
	}

	[TestMethod]
	public void Add_TheComparisonIsOrdinal()
	{
		var history = new FindHistory();

		history.Add("Total");
		history.Add("total");

		Assert.AreSequenceEqual(["total", "Total"], history.Items);
	}

	[TestMethod]
	public void Add_ABlankText_IsIgnored()
	{
		var history = new FindHistory();
		int raised = 0;

		history.Changed += (_, _) => raised++;

		Assert.IsFalse(history.Add(string.Empty));
		Assert.IsFalse(history.Add("  \t"));
		Assert.IsEmpty(history.Items);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Add_PastTheCapacity_DropsTheOldestTexts()
	{
		var history = new FindHistory();

		for (int i = 1; i <= 25; i++)
			history.Add("text " + i);

		Assert.AreEqual(20, FindHistory.DefaultMaxItems);
		Assert.HasCount(20, history.Items);
		Assert.AreEqual("text 25", history.Items[0]);
		Assert.AreEqual("text 6", history.Items[^1]);
	}

	[TestMethod]
	public void Add_RaisesChangedOncePerChange()
	{
		var history = new FindHistory();
		int raised = 0;

		history.Changed += (_, _) => raised++;

		history.Add("one");
		history.Add("one");
		history.Add("two");

		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public void Restore_ReplacesTheTextsInTheOrderGivenAndKeepsTheCapacity()
	{
		var history = new FindHistory(maxItems: 3);

		history.Add("old");
		history.Restore(["a", "b", "a", " ", "c", "d"]);

		Assert.AreSequenceEqual(["a", "b", "c"], history.Items);
	}

	[TestMethod]
	public void Restore_TheSameTexts_RaisesNothing()
	{
		var history = new FindHistory();
		int raised = 0;

		history.Restore(["a", "b"]);

		history.Changed += (_, _) => raised++;

		history.Restore(["a", "b"]);

		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Clear_ForgetsEveryText()
	{
		var history = new FindHistory();

		history.Add("one");
		history.Clear();

		Assert.IsEmpty(history.Items);
	}

	[TestMethod]
	public void Constructor_ACapacityBelowOne_Throws() => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FindHistory(maxItems: 0));
}
