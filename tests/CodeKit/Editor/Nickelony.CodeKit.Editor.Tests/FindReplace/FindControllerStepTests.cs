namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class FindControllerStepTests
{
	private static FindController Create(string text, string find) => new() { Text = text, Query = new FindQuery(find) };

	[TestMethod]
	public void HasNext_AMatchFollowsTheSelection_IsTrue()
	{
		FindController controller = Create("one two one", "one");

		Assert.IsTrue(controller.HasNext(new TextRange(0, 0)));
		Assert.IsTrue(controller.HasNext(new TextRange(1, 0)));
	}

	[TestMethod]
	public void HasNext_NoMatchFollowsTheSelection_IsFalseWhereMoveToNextWouldWrap()
	{
		FindController controller = Create("one two one", "one");

		Assert.IsFalse(controller.HasNext(new TextRange(9, 0)));
		Assert.IsFalse(controller.HasNext(new TextRange(8, 3)));
		Assert.AreEqual(new TextRange(0, 3), controller.MoveToNext(new TextRange(8, 3)));
	}

	[TestMethod]
	public void HasNext_TheCurrentMatchIsTheSelection_LooksPastIt()
	{
		FindController controller = Create("one two one", "one");

		controller.MoveToNearest(0);

		Assert.IsTrue(controller.HasNext(new TextRange(0, 3)));

		controller.MoveToNext(new TextRange(0, 3));

		Assert.IsFalse(controller.HasNext(new TextRange(8, 3)));
	}

	[TestMethod]
	public void HasNext_NoMatchAtAll_IsFalse() => Assert.IsFalse(Create("one", "two").HasNext(new TextRange(0, 0)));

	[TestMethod]
	public void HasPrevious_AMatchPrecedesTheSelection_IsTrue()
	{
		FindController controller = Create("one two one", "one");

		Assert.IsTrue(controller.HasPrevious(new TextRange(11, 0)));
		Assert.IsTrue(controller.HasPrevious(new TextRange(8, 3)));
	}

	[TestMethod]
	public void HasPrevious_NoMatchPrecedesTheSelection_IsFalseWhereMoveToPreviousWouldWrap()
	{
		FindController controller = Create("one two one", "one");

		Assert.IsFalse(controller.HasPrevious(new TextRange(0, 0)));
		Assert.IsFalse(controller.HasPrevious(new TextRange(0, 3)));
		Assert.AreEqual(new TextRange(8, 3), controller.MoveToPrevious(new TextRange(0, 3)));
	}

	[TestMethod]
	public void HasPrevious_NoMatchAtAll_IsFalse() => Assert.IsFalse(Create("one", "two").HasPrevious(new TextRange(3, 0)));
}
