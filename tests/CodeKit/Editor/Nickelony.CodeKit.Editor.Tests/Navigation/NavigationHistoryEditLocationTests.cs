using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Editor.Tests.NavigationHistoryTestHost;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class NavigationHistoryEditLocationTests
{
	[TestMethod]
	public void PreviousEdit_GoesToTheLatestEditAwayFromTheCaret()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 30);
		host.Edit(a, 70);

		Assert.AreEqual(AtOffset(a, (70 * LineWidth) + 1), host.GoToPreviousEdit(At(a, 150)));
	}

	[TestMethod]
	public void PreviousEdit_StepsBackThroughOlderEditsAndNextEditStepsForward()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 30);
		host.Edit(a, 70);
		host.Edit(a, 110);

		NavigationLocation here = At(a, 190);

		NavigationLocation? first = host.GoToPreviousEdit(here);
		NavigationLocation? second = host.GoToPreviousEdit(first!.Value);
		NavigationLocation? third = host.GoToPreviousEdit(second!.Value);

		Assert.AreEqual(AtOffset(a, (110 * LineWidth) + 1), first);
		Assert.AreEqual(AtOffset(a, (70 * LineWidth) + 1), second);
		Assert.AreEqual(AtOffset(a, (30 * LineWidth) + 1), third);
		Assert.IsNull(host.GoToPreviousEdit(third!.Value));

		Assert.AreEqual(AtOffset(a, (70 * LineWidth) + 1), host.GoToNextEdit(third.Value));
		Assert.AreEqual(AtOffset(a, (110 * LineWidth) + 1), host.GoToNextEdit(second.Value));
		Assert.IsNull(host.GoToNextEdit(first.Value));
	}

	[TestMethod]
	public void RecordEdit_AnEditWithinTheMergeDistanceReplacesTheLastEditPlace()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 30);
		host.Edit(a, 33);
		host.Edit(a, 37);

		NavigationLocation? latest = host.GoToPreviousEdit(At(a, 150));

		Assert.AreEqual(37, latest?.CaretOffset / LineWidth);

		// The three edits are one place, so there is no older one.
		Assert.IsNull(host.GoToPreviousEdit(latest!.Value));
	}

	[TestMethod]
	public void RecordEdit_AnEditPastTheMergeDistanceIsAPlaceOfItsOwn()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 30);
		host.Edit(a, 40);

		NavigationLocation? latest = host.GoToPreviousEdit(At(a, 150));

		Assert.IsNotNull(host.GoToPreviousEdit(latest!.Value));
	}

	[TestMethod]
	public void RecordEdit_StartsTheStepsFromTheLatestEditAgain()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 30);
		host.Edit(a, 70);

		NavigationLocation? stepped = host.GoToPreviousEdit(At(a, 150));
		host.GoToPreviousEdit(stepped!.Value);

		host.Edit(a, 120);

		Assert.AreEqual(AtOffset(a, (120 * LineWidth) + 1), host.GoToPreviousEdit(At(a, 190)));
	}

	[TestMethod]
	public void PreviousEdit_PassesOverEditPlacesNearTheCaret()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 30);
		host.Edit(a, 70);

		// The person is at the latest edit, so the step goes to the one before it.
		Assert.AreEqual(AtOffset(a, (30 * LineWidth) + 1), host.GoToPreviousEdit(AtOffset(a, (70 * LineWidth) + 1)));
	}

	[TestMethod]
	public void PreviousEdit_PutsTheCaretPlaceOnTheBackList()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 30);
		host.MoveTo(a, 140);

		NavigationLocation? edit = host.GoToPreviousEdit(At(a, 140));

		Assert.IsNotNull(edit);
		Assert.AreEqual(At(a, 140), host.GoBack(edit.Value));
	}

	[TestMethod]
	public void PreviousEdit_DisposedWithoutCompleting_ChangesNothing()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 30);
		host.Edit(a, 70);

		using (NavigationStep? step = host.History.BeginPreviousEdit(At(a, 150), host.Snapshot(a)))
			Assert.IsNotNull(step);

		Assert.IsFalse(host.History.CanGoBack);
		Assert.IsFalse(host.History.CanGoToNextEdit);
		Assert.AreEqual(AtOffset(a, (70 * LineWidth) + 1), host.GoToPreviousEdit(At(a, 150)));
	}

	[TestMethod]
	public void PreviousEdit_WithoutAnEdit_BeginsNothing()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		Assert.IsNull(host.GoToPreviousEdit(At(a, 150)));
		Assert.IsNull(host.GoToNextEdit(At(a, 150)));
		Assert.IsFalse(host.History.CanGoToPreviousEdit);
		Assert.IsFalse(host.History.CanGoToNextEdit);
	}

	[TestMethod]
	public void RecordEdit_ABoundedListKeepsTheNewestEdits()
	{
		var host = new NavigationHistoryTestHost(new NavigationHistoryOptions { MaxPlaces = 3 });
		DocumentUri a = host.Open("a.lua", lineCount: 300);

		foreach (int line in new[] { 10, 30, 50, 70, 90 })
			host.Edit(a, line);

		NavigationLocation here = At(a, 250);
		List<int> lines = [];

		while (host.GoToPreviousEdit(here) is { } place)
		{
			lines.Add(place.CaretOffset / LineWidth);
			here = place;
		}

		Assert.AreSequenceEqual([90, 70, 50], lines);
	}

	[TestMethod]
	public void PreviousEdit_ReturnsToTheTextThatAnEditAboveMoved()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 70);
		host.Insert(a, offset: 0, "inserted\n");

		Assert.AreEqual(AtOffset(a, (70 * LineWidth) + 1 + 9), host.GoToPreviousEdit(At(a, 190)));
	}

	[TestMethod]
	public void AvailabilityChanged_IsRaisedWhenTheEditStepsBecomeAvailable()
	{
		var host = new NavigationHistoryTestHost();
		DocumentUri a = host.Open("a.lua");

		host.Edit(a, 30);

		Assert.IsTrue(host.History.CanGoToPreviousEdit);
		Assert.IsFalse(host.History.CanGoToNextEdit);
		Assert.AreEqual(1, host.AvailabilityChangedCount);

		host.Edit(a, 70);
		host.GoToPreviousEdit(At(a, 150));

		Assert.IsTrue(host.History.CanGoToPreviousEdit);
		Assert.IsFalse(host.History.CanGoToNextEdit);

		host.GoToPreviousEdit(AtOffset(a, (70 * LineWidth) + 1));

		Assert.IsFalse(host.History.CanGoToPreviousEdit);
		Assert.IsTrue(host.History.CanGoToNextEdit);
	}

	[TestMethod]
	public void RecordEdit_InAnotherDocumentIsAPlaceOfItsOwn()
	{
		var host = new NavigationHistoryTestHost();

		DocumentUri a = host.Open("a.lua");
		DocumentUri b = host.Open("b.lua");

		host.Edit(a, 30);
		host.Edit(b, 30);

		NavigationLocation? latest = host.GoToPreviousEdit(At(a, 150));
		NavigationLocation? older = host.GoToPreviousEdit(latest!.Value);

		Assert.AreEqual(b, latest.Value.DocumentUri);
		Assert.AreEqual(a, older?.DocumentUri);
	}
}
