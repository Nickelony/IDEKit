using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Editor.Tests.NavigationHistoryTestHost;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class NavigationHistoryBackForwardTests
{
	[TestMethod]
	public void Back_ReturnsToThePlaceThatAFarMoveLeft()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 120);

		Assert.AreEqual(At(a, 5), host.GoBack(At(a, 120)));
	}

	[TestMethod]
	public void Forward_ReturnsToThePlaceThatBackLeft()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 120);

		host.GoBack(At(a, 120));

		Assert.AreEqual(At(a, 120), host.GoForward(At(a, 5)));
		Assert.IsNull(host.GoForward(At(a, 120)));
	}

	[TestMethod]
	public void Back_StepsThroughEveryPlaceInOrder()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 60);
		host.MoveTo(b, 10);
		host.MoveTo(b, 90);

		List<NavigationLocation> places = host.GoBackToTheEnd(At(b, 90));

		Assert.AreSequenceEqual([At(b, 10), At(a, 60), At(a, 5)], places);
	}

	[TestMethod]
	public void Back_WithNothingBehind_ReturnsNull()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);

		Assert.IsNull(host.GoBack(At(a, 5)));
		Assert.IsNull(host.GoForward(At(a, 5)));
	}

	[TestMethod]
	public void Observe_AFarMoveEmptiesTheForwardList()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 60);

		host.GoBack(At(a, 60));

		Assert.IsTrue(host.History.CanGoForward);

		host.MoveTo(a, 150);

		Assert.IsFalse(host.History.CanGoForward);
	}

	[TestMethod]
	public void Observe_ANearMoveKeepsTheForwardList()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 60);

		host.GoBack(At(a, 60));
		host.MoveTo(a, 7);

		Assert.IsTrue(host.History.CanGoForward);
	}

	[TestMethod]
	public void Back_PassesOverAPlaceThatEqualsTheCaret()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 60);

		// A jump that ended where it began leaves the place under the caret, which would show nothing.
		using (NavigationStep? jump = host.History.BeginJump(At(a, 60)))
			jump?.Complete();

		Assert.AreEqual(At(a, 5), host.GoBack(At(a, 60)));
		Assert.IsNull(host.GoBack(At(a, 5)));
	}

	[TestMethod]
	public void Observe_AMoveWithinTheMergeDistanceRecordsNothing()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 20);
		host.MoveTo(a, 29);
		host.MoveTo(a, 22);

		Assert.IsFalse(host.History.CanGoBack);
	}

	[TestMethod]
	public void Observe_AMoveOfExactlyTheMergeDistanceIsFar()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 20);
		host.MoveTo(a, 30);

		Assert.IsTrue(host.History.CanGoBack);
	}

	[TestMethod]
	public void Observe_ANearMoveTakesThePlaceAlong()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 20);
		host.MoveTo(a, 60);
		host.MoveTo(a, 65);
		host.MoveTo(a, 71);
		host.MoveTo(a, 78);
		host.MoveTo(a, 150);

		// The caret wandered from line 60 to line 78 in near moves, so Back returns to where it stopped, not to where it began.
		Assert.AreEqual(At(a, 78), host.GoBack(At(a, 150)));
	}

	[TestMethod]
	public void Observe_ALongMoveWithinFewLinesIsNoJump()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 20);
		host.MoveTo(a, 24);

		// Four lines are 36 characters apart, which a character threshold of 32 would call a jump.
		Assert.IsFalse(host.History.CanGoBack);
	}

	[TestMethod]
	public void Observe_ALongMoveAlongOneLineIsNoJump()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.OpenLongLine("long.lua", length: 5000);

		host.MoveToOffset(a, 10);
		host.MoveToOffset(a, 4000);

		Assert.IsFalse(host.History.CanGoBack);
	}

	[TestMethod]
	public void Observe_ALocationWithoutADocumentIsIgnored()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 20);

		host.History.Observe(
			new NavigationLocation(DocumentUri: null, CaretOffset: 0, Selection: default, PreferredLineNumber: null),
			host.Snapshot(a)
		);

		Assert.IsFalse(host.History.CanGoBack);
	}

	[TestMethod]
	public void Observe_ABoundedListKeepsTheNewestPlaces()
	{
		var host = new NavigationHistoryTestHost(new NavigationHistoryOptions { MaxPlaces = 5 });
		DocumentUri a = host.Open("a.lua", lineCount: 400);

		for (int line = 0; line <= 380; line += 20)
			host.MoveTo(a, line);

		List<NavigationLocation> places = host.GoBackToTheEnd(At(a, 380));

		// Nineteen places were left, and the five newest remain.
		Assert.AreSequenceEqual([At(a, 360), At(a, 340), At(a, 320), At(a, 300), At(a, 280)], places);
	}

	[TestMethod]
	public void Step_DisposedWithoutCompleting_LeavesTheListsAsTheyWere()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 0);
		host.MoveTo(a, 50);
		host.MoveTo(a, 100);

		using (NavigationStep? step = host.History.BeginBack(At(a, 100)))
		{
			Assert.AreEqual(At(a, 50), step?.Target);
			// The host failed to open the target, so it ends the step without completing it.
		}

		Assert.IsFalse(host.History.CanGoForward);
		Assert.AreEqual(At(a, 50), host.GoBack(At(a, 100)));
		Assert.AreEqual(At(a, 0), host.GoBack(At(a, 50)));
	}

	[TestMethod]
	public void Step_CompletedAfterTheTargetIsShown_PutsTheCaretPlaceOnTheOtherList()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 0);
		host.MoveTo(a, 50);

		using NavigationStep? step = host.History.BeginBack(At(a, 50));

		Assert.IsNotNull(step);
		Assert.IsFalse(host.History.CanGoForward);

		step.Complete();

		Assert.IsTrue(host.History.CanGoForward);
		Assert.IsFalse(host.History.CanGoBack);
	}

	[TestMethod]
	public void Step_WhileAnotherIsPending_BeginsNothing()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 0);
		host.MoveTo(a, 50);
		host.MoveTo(a, 100);

		using NavigationStep? first = host.History.BeginBack(At(a, 100));

		Assert.IsNotNull(first);
		Assert.IsNull(host.History.BeginBack(At(a, 100)));
		Assert.IsNull(host.History.BeginForward(At(a, 100)));
		Assert.IsNull(host.History.BeginJump(At(a, 100)));
	}

	[TestMethod]
	public void Step_CompletedTwice_Throws()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 0);
		host.MoveTo(a, 50);

		using NavigationStep? step = host.History.BeginBack(At(a, 50));

		Assert.IsNotNull(step);
		step.Complete();

		Assert.Throws<InvalidOperationException>(step.Complete);
	}

	[TestMethod]
	public void Step_DisposedAfterCompleting_ChangesNothing()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 0);
		host.MoveTo(a, 50);

		NavigationStep? step = host.History.BeginBack(At(a, 50));

		Assert.IsNotNull(step);
		step.Complete();
		step.Dispose();

		Assert.IsTrue(host.History.CanGoForward);
		Assert.IsNull(host.History.BeginBack(At(a, 0)));
	}

	[TestMethod]
	public void Step_TheCaretMovesOfTheStepAreNoNavigation()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.MoveTo(a, 20);
		host.MoveTo(b, 40);

		using (NavigationStep? step = host.History.BeginBack(At(b, 40)))
		{
			Assert.IsNotNull(step);

			// Showing the target switches to another tab and moves its caret, and the binding reports both.
			host.MoveTo(a, 0);
			host.MoveTo(a, 20);

			step.Complete();
		}

		// The report of the caret at the top of the document left no place behind.
		Assert.IsFalse(host.History.CanGoBack);
		Assert.AreEqual(At(b, 40), host.GoForward(At(a, 20)));
	}

	[TestMethod]
	public void Step_WithoutAReportDuringIt_StartsFromTheTarget()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 0);
		host.MoveTo(a, 80);

		host.GoBack(At(a, 80));

		// The caret is at the target now, so a move within a few lines of it takes the place along and records nothing.
		host.MoveTo(a, 3);

		Assert.IsFalse(host.History.CanGoBack);
		Assert.IsTrue(host.History.CanGoForward);
	}

	[TestMethod]
	public void Jump_Completed_PutsTheOriginOnTheBackListAndEmptiesTheForwardList()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.MoveTo(a, 5);
		host.MoveTo(a, 60);

		host.GoBack(At(a, 60));

		Assert.IsTrue(host.History.CanGoForward);

		using (NavigationStep? jump = host.History.BeginJump(At(a, 5)))
		{
			Assert.IsNotNull(jump);
			Assert.IsNull(jump.Target);

			host.MoveTo(b, 0);
			host.MoveTo(b, 150);

			jump.Complete();
		}

		Assert.IsFalse(host.History.CanGoForward);
		Assert.AreEqual(At(a, 5), host.GoBack(At(b, 150)));
		Assert.IsNull(host.GoBack(At(a, 5)));
	}

	[TestMethod]
	public void Jump_DisposedWithoutCompleting_RecordsNothing()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);

		using (NavigationStep? jump = host.History.BeginJump(At(a, 5)))
		{
			Assert.IsNotNull(jump);
			// The target document could not be opened.
		}

		Assert.IsFalse(host.History.CanGoBack);
	}

	[TestMethod]
	public void Jump_FromALocationWithoutADocument_BeginsNothing()
	{
		var host = new NavigationHistoryTestHost();

		Assert.IsNull(
			host.History.BeginJump(new NavigationLocation(DocumentUri: null, CaretOffset: 0, Selection: default, PreferredLineNumber: null))
		);
	}

	[TestMethod]
	public void UntitledDocuments_HavePlacesLikeFiles()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri untitled = host.OpenUntitled("Untitled-1");
		DocumentUri file = host.Open("a.lua");

		host.MoveTo(untitled, 30);
		host.MoveTo(file, 5);

		Assert.AreEqual(At(untitled, 30), host.GoBack(At(file, 5)));
		Assert.AreEqual(At(file, 5), host.GoForward(At(untitled, 30)));
	}

	[TestMethod]
	public void AvailabilityChanged_IsRaisedWhenAnAvailabilityChanges()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.MoveTo(a, 5);
		Assert.AreEqual(0, host.AvailabilityChangedCount);

		host.MoveTo(a, 60);
		Assert.AreEqual(1, host.AvailabilityChangedCount, "Back became available.");

		host.MoveTo(a, 120);
		Assert.AreEqual(1, host.AvailabilityChangedCount, "Back stayed available.");

		host.MoveTo(a, 123);
		Assert.AreEqual(1, host.AvailabilityChangedCount, "A near move changed nothing.");

		host.GoBack(At(a, 123));
		Assert.AreEqual(2, host.AvailabilityChangedCount, "Forward became available.");

		host.GoBack(At(a, 60));
		Assert.AreEqual(3, host.AvailabilityChangedCount, "Back ran out.");

		host.GoForward(At(a, 5));
		Assert.AreEqual(4, host.AvailabilityChangedCount, "Back became available again.");

		host.GoForward(At(a, 60));
		Assert.AreEqual(5, host.AvailabilityChangedCount, "Forward ran out.");

		Assert.IsFalse(host.History.CanGoForward);
		Assert.IsTrue(host.History.CanGoBack);
	}

	[TestMethod]
	public void AvailabilityChanged_IsRaisedOnTheThreadOfTheCall()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		int raisedOn = -1;
		host.History.AvailabilityChanged += (_, _) => raisedOn = Environment.CurrentManagedThreadId;

		host.MoveTo(a, 5);
		host.MoveTo(a, 60);

		Assert.AreEqual(Environment.CurrentManagedThreadId, raisedOn);
	}

	[TestMethod]
	public void Begin_WithANullTextSnapshot_Throws()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		Assert.Throws<ArgumentNullException>(() => host.History.Observe(At(a, 1), snapshot: null!));
		Assert.Throws<ArgumentNullException>(() => host.History.RecordEdit(At(a, 1), snapshot: null!));
		Assert.Throws<ArgumentNullException>(() => host.History.BeginPreviousEdit(At(a, 1), snapshot: null!));
		Assert.Throws<ArgumentNullException>(() => host.History.BeginNextEdit(At(a, 1), snapshot: null!));
	}
}
