using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Editor.Tests.NavigationHistoryTestHost;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class NavigationHistoryAnchoringTests
{
	[TestMethod]
	public void Back_AfterTextWasInsertedAbovePlace_ReturnsToTheMovedText()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 50);
		host.MoveTo(a, 150);

		host.Insert(a, offset: 0, "inserted\n");

		// A raw offset would point nine characters into the text that was above the place.
		Assert.AreEqual(AtOffset(a, (50 * LineWidth) + 9), host.GoBack(At(a, 150)));
	}

	[TestMethod]
	public void Back_AfterTextWasRemovedAbovePlace_ReturnsToTheMovedText()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 50);
		host.MoveTo(a, 150);

		host.Remove(a, offset: 0, length: 2 * LineWidth);

		Assert.AreEqual(At(a, 48), host.GoBack(At(a, 148)));
	}

	[TestMethod]
	public void Back_AfterTextWasInsertedBelowPlace_ReturnsToTheSameOffset()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 50);
		host.MoveTo(a, 150);

		host.Insert(a, 160 * LineWidth, "inserted\n");

		Assert.AreEqual(At(a, 50), host.GoBack(At(a, 150)));
	}

	[TestMethod]
	public void Back_AfterTextWasTypedAtThePlace_ReturnsToTheTextThatFollowedIt()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 50, column: 4);
		host.MoveTo(a, 150);

		host.Insert(a, (50 * LineWidth) + 4, "abc");

		Assert.AreEqual(At(a, 50, column: 7), host.GoBack(At(a, 150)));
	}

	[TestMethod]
	public void Back_AfterTheTextAroundThePlaceWasReplaced_ReturnsToTheEndOfTheNewText()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 50, column: 4);
		host.MoveTo(a, 150);

		// A rename replaced the whole word the place was inside with a longer one.
		host.History.HandleTextChanged(a, new TextChange(Offset: 50 * LineWidth, RemovedLength: 8, InsertedLength: 12));

		Assert.AreEqual(At(a, 50, column: 12), host.GoBack(At(a, 150)));
	}

	[TestMethod]
	public void Back_AfterTheTextOfThePlaceWasDeleted_ReturnsToWhereItWas()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 50, column: 4);
		host.MoveTo(a, 150);

		host.Remove(a, 50 * LineWidth, 2 * LineWidth);

		Assert.AreEqual(At(a, 50), host.GoBack(At(a, 148)));
	}

	[TestMethod]
	public void Back_AfterAnEditInAnotherDocument_ReturnsToTheSameOffset()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.MoveTo(a, 50);
		host.MoveTo(a, 150);

		host.Insert(b, offset: 0, "inserted\n");

		Assert.AreEqual(At(a, 50), host.GoBack(At(a, 150)));
	}

	[TestMethod]
	public void Back_AfterABatchOfChanges_AppliesEachOneToTheTextTheOnesBeforeItLeft()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 50);
		host.MoveTo(a, 150);

		// The second change addresses the text after the first: both land above the place.
		host.History.HandleTextChanged(a, new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 10));
		host.History.HandleTextChanged(a, new TextChange(Offset: 3, RemovedLength: 2, InsertedLength: 0));

		Assert.AreEqual(AtOffset(a, (50 * LineWidth) + 8), host.GoBack(At(a, 150)));
	}

	[TestMethod]
	public void Back_CarriesTheSelectionOfThePlaceAlong()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		int start = (50 * LineWidth) + 2;

		host.History.Observe(
			new NavigationLocation(DocumentUri: a, CaretOffset: start + 4, Selection: new TextRange(start, 4), PreferredDocumentLine: null),
			host.Snapshot(a)
		);

		host.MoveTo(a, 150);
		host.Insert(a, offset: 0, "abc");

		NavigationLocation? target = host.GoBack(At(a, 150));

		Assert.AreEqual(new TextRange(start + 3, 4), target?.Selection);
		Assert.AreEqual(start + 7, target?.CaretOffset);
	}

	[TestMethod]
	public void Back_KeepsThePreferredLineWhileNothingMovedThePlace()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		int offset = 50 * LineWidth;

		host.History.Observe(
			new NavigationLocation(DocumentUri: a, CaretOffset: offset, Selection: new TextRange(offset, 0), PreferredDocumentLine: 40),
			host.Snapshot(a)
		);

		host.MoveTo(a, 150);

		// A change below the place leaves the view where it was.
		host.Insert(a, 160 * LineWidth, "inserted\n");

		Assert.AreEqual(40, host.GoBack(At(a, 150))?.PreferredDocumentLine);
	}

	[TestMethod]
	public void Back_DropsThePreferredLineOfAPlaceThatAChangeMoved()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		int offset = 50 * LineWidth;

		host.History.Observe(
			new NavigationLocation(DocumentUri: a, CaretOffset: offset, Selection: new TextRange(offset, 0), PreferredDocumentLine: 40),
			host.Snapshot(a)
		);

		host.MoveTo(a, 150);
		host.Insert(a, offset: 0, "inserted\n");

		Assert.IsNull(host.GoBack(At(a, 150))?.PreferredDocumentLine);
	}

	[TestMethod]
	public void Forward_ReturnsToThePlaceThatAnEditMoved()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 50);
		host.MoveTo(a, 150);

		host.GoBack(At(a, 150));

		host.Insert(a, offset: 0, "inserted\n");

		Assert.AreEqual(AtOffset(a, (150 * LineWidth) + 9), host.GoForward(AtOffset(a, (50 * LineWidth) + 9)));
	}

	[TestMethod]
	public void Observe_FollowsTheCaretThroughTypingBeforeIt()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 50);

		// Typing at the caret moves the place the history holds for it, and the caret reports the same spot, so nothing is recorded.
		host.Insert(a, 50 * LineWidth, "ab");
		host.MoveToOffset(a, (50 * LineWidth) + 2);

		Assert.IsFalse(host.History.CanGoBack);
	}
}
