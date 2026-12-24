namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers the rules and the lists on their own, with no tracker, history or run around them.
/// </summary>
[TestClass]
public sealed class UndoTimelineTests
{
	private readonly UndoTimeline _timeline = new();
	private readonly UndoChangeSet _changes = new();
	private readonly UndoStepList _list = new(UndoHistoryOptions.Default, sequence: 1);

	private static string Show(IEnumerable<UndoNode> steps) => string.Join(" | ", steps.Select(step => step.Description));

	private static UndoChange Change(string description, string? author, string place, long bytes = 0, params UndoStepList[] lists) =>
		new(
			new RecordingUndoEntry(description) { Author = author, Places = UndoPlaces.Of(place), EstimatedBytes = bytes },
			lists,
			exception => Assert.Fail(exception.Message)
		);

	private void Record(string description, string author, string place, params UndoStepList[] lists) =>
		_ = _timeline.Record(
			Change(description, author, place, lists: lists.Length > 0 ? lists : [_list]),
			group: null,
			capture: null,
			_changes
		);

	private void RecordInto(UndoOpenChange group, string place) =>
		_ = _timeline.Record(Change(group.Description, group.Author, place, lists: _list), group, capture: null, _changes);

	private UndoOpenChange OpenGroup(string description, string author)
	{
		UndoOpenChange group = new(description, author);
		_timeline.Activity.Open(group);

		return group;
	}

	private void Undo(string author) => Move(_list.Choose(redo: false, new UndoAuthorKey(author)) ?? throw new AssertFailedException("No step."));

	private void Move(UndoNode step)
	{
		UndoPlayback run = new(new UndoRun(new UndoTracker(), UndoCallContext.Outsider), step, isRedo: !step.IsDone) { Step = step };

		_timeline.Begin(run);
		_timeline.Move(run, gone: new HashSet<UndoChange>(), canRedo: true, _changes);
	}

	[TestMethod]
	public void ADoneStep_IsFreeWhenNoLaterChangeOverlapsIt()
	{
		Record("floor", "ada", "r1/a");
		Record("wall", "grace", "r1/b");
		Record("room", "linus", "r1");
		Record("other room", "linus", "r2");

		Assert.IsNull(_timeline.FindBlockingStep(_list.Done[3], UndoCallContext.Outsider));
		Assert.AreEqual("room", _timeline.FindBlockingStep(_list.Done[1], UndoCallContext.Outsider)?.Description);
		Assert.IsNull(_timeline.FindBlockingStep(_list.Done[2], UndoCallContext.Outsider));
	}

	// A record ends every undone step that it overlaps, so only a list that another rule left like this holds one under a done step.
	[TestMethod]
	public void AnUndoneStep_IsNotFree_WhileADoneStepLiesOverIt()
	{
		Record("under", "ada", "r1/a");
		Undo("ada");

		UndoChange over = Change("over", "grace", "r1/a", lists: _list);
		over.First = over.Last = 100;
		_list.Add(new UndoNode(over));

		Assert.AreEqual("over", _timeline.FindBlockingStep(_list.Undone[0], UndoCallContext.Outsider)?.Description);
	}

	[TestMethod]
	public void AnUndoneStep_IsNotFree_WhileItLiesOverAnotherUndoneStep()
	{
		Record("under", "ada", "r1/a");
		Record("over", "grace", "r1");
		Undo("grace");
		Undo("ada");

		Assert.AreEqual("over | under", Show(_list.Undone));
		Assert.AreEqual("under", _timeline.FindBlockingStep(_list.Undone[0], UndoCallContext.Outsider)?.Description);
		Assert.IsNull(_timeline.FindBlockingStep(_list.Undone[1], UndoCallContext.Outsider));
	}

	[TestMethod]
	public void TheDoneSteps_AreSortedByTheirLastChange_AndTheUndoFollowsWhatLiesOver()
	{
		UndoOpenChange group = OpenGroup("group", "linus");

		RecordInto(group, "r1/a");
		Record("single", "ada", "r1/a");
		RecordInto(group, "r2/a");

		_timeline.Commit(group, _changes);

		Assert.AreEqual("single | group", Show(_list.Done), "The last change of the group came last.");
		Assert.AreEqual("single", _list.Choose(redo: false, author: null)?.Description, "It lies over the group.");
		Assert.AreEqual("single | group", Show(_list.List(redo: false, author: null)));
	}

	[TestMethod]
	public void ACircleOfSteps_JoinsWhenItsLastStepEnters()
	{
		UndoOpenChange group = OpenGroup("group", "linus");

		RecordInto(group, "r1/a");
		Record("one", "ada", "r1");
		Record("two", "grace", "r1/b");
		Record("apart", "grace", "r2/a");
		RecordInto(group, "r1/b");

		_timeline.Commit(group, _changes);

		Assert.HasCount(2, _list.Done);
		Assert.AreEqual("group, one, two", _list.Done[1].Description);
		Assert.AreSequenceEqual(["linus", "ada", "grace"], _list.Done[1].Authors);
		Assert.HasCount(4, _list.Done[1].Changes);
	}

	[TestMethod]
	public void AStepThatLeaves_TakesEverythingUnderIt_InEachHistoryItIsOn()
	{
		UndoStepList other = new(UndoHistoryOptions.Default, sequence: 2);

		Record("under in the other", "ada", "r1/a", other);
		Record("apart in the other", "ada", "r2/a", other);
		Record("under", "grace", "r1/b");
		Record("both", "linus", "r1", _list, other);
		Record("over", "linus", "r1/a");

		_timeline.Discard(_list.Done[1], "a test", _changes);

		Assert.AreEqual("over", Show(_list.Done));
		Assert.AreEqual("apart in the other", Show(other.Done));
	}

	[TestMethod]
	public void TheBytes_AreThoseOfTheStepsOnTheList()
	{
		UndoStepList list = new(new UndoHistoryOptions { MaxEstimatedBytes = 20 }, sequence: 3);

		foreach (string description in new[] { "1", "2", "3" })
			_ = _timeline.Record(Change(description, author: null, description, bytes: 10, list), group: null, capture: null, _changes);

		Assert.AreEqual("2 | 3", Show(list.Done));
		Assert.AreEqual(20, list.Bytes);
	}

	[TestMethod]
	public void TheSavedPoint_IsTheSetOfTheDoneChanges()
	{
		Record("one", "ada", "r1/a");
		Record("two", "grace", "r1/b");
		_timeline.Save(_list, _changes);

		Undo("ada");
		Undo("grace");

		Assert.IsTrue(_list.IsDirty);

		Move(_list.Undone[0]);

		Assert.IsTrue(_list.IsDirty);

		Move(_list.Undone[0]);

		Assert.IsFalse(_list.IsDirty, "Both are done again, in another order.");
	}
}
