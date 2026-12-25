namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers what stays after <see cref="UndoHistory.ClearOwnEntries"/>: a step next to a change that no step describes any more
/// stays only when its entries compare the content themselves, so nothing is lost without a word.
/// </summary>
[TestClass]
public sealed class UndoForgottenStepTests
{
	private readonly UndoTracker _tracker = new();
	private readonly UndoHistory _a;
	private readonly UndoHistory _b;

	private string _textOfA = "old";
	private string _textOfB = "old";

	public UndoForgottenStepTests()
	{
		_a = _tracker.CreateHistory("a.lua");
		_b = _tracker.CreateHistory("b.lua");
		_a.DisplayName = "a.lua";
	}

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private IUndoEntry WriteA(string after, bool isChecking = false)
	{
		string before = _textOfA;
		_textOfA = after;

		return UndoEntryFactory.Create(
			$"a: {after}",
			() => _textOfA = before,
			() => _textOfA = after,
			checkUndo: isChecking ? () => Expect(after) : null,
			checkRedo: isChecking ? () => Expect(before) : null
		);
	}

	private UndoReadiness Expect(string text) =>
		_textOfA == text ? UndoReadiness.Ready : UndoReadiness.Blocked("a.lua changed meanwhile.");

	private void Rename(bool isChecking = false)
	{
		using (_tracker.BeginGroup("Rename"))
		{
			_a.Record(WriteA("new", isChecking));

			_textOfB = "new";
			_b.Record(UndoEntryFactory.Create("b", () => _textOfB = "old", () => _textOfB = "new"));
		}
	}

	[TestMethod]
	public async Task AStepUnderAForgottenOne_LeavesAllOfItsHistories_AndKeepsTheTyping()
	{
		Rename();
		_a.Record(WriteA("new and typed"));

		List<string> events = [];
		int changes = 0;

		_b.StepChanged += (_, args) => events.Add($"{args.Kind} {args.Step.Description} {args.DropKind}");
		_b.Changed += (_, _) => changes++;

		_a.ClearOwnEntries();

		Assert.AreSequenceEqual(["Dropped Rename Cleared"], events);
		Assert.AreEqual(1, changes);
		Assert.IsFalse(_a.CanUndo);
		Assert.AreEqual(UndoOutcome.NothingToApply, (await _b.UndoAsync(Token)).Outcome);
		Assert.AreEqual("new and typed", _textOfA);
		Assert.AreEqual("new", _textOfB);
	}

	/// <summary>No call could ever run such a step, and it would hold up the redo of everything after it.</summary>
	[TestMethod]
	public async Task ARedoOverAForgottenStep_LeavesWithIt_AndTheNextOneIsFree()
	{
		_a.Record(WriteA("typed"));

		using (_tracker.BeginGroup("Rename"))
		{
			_a.Record(WriteA("new"));
			_b.Record(new RecordingUndoEntry("b") { Places = UndoPlaces.Of("r1") });
		}

		_b.Record(new RecordingUndoEntry("over the rename") { Places = UndoPlaces.Of("r1") });
		_b.Record(new RecordingUndoEntry("elsewhere") { Author = "bob", Places = UndoPlaces.Of("r2") });

		for (int step = 0; step < 3; step++)
			_ = await _b.UndoAsync(Token);

		_ = await _a.UndoAsync(Token);

		List<string> events = [];
		_b.StepChanged += (_, args) => events.Add($"{args.Kind} {args.Step.Description} {args.DropKind}");
		_a.ClearOwnEntries();

		Assert.AreSequenceEqual(["Dropped Rename Cleared", "Dropped over the rename Cleared"], events);
		Assert.AreEqual("elsewhere", UndoTestHost.Show(_b.RedoSteps));
		Assert.AreEqual(UndoOutcome.Applied, (await _b.RedoAsync(Token)).Outcome);
		Assert.AreEqual("old", _textOfA);
	}

	[TestMethod]
	public async Task AnEntryThatChecksTheContent_IsAskedInstead()
	{
		Rename(isChecking: true);
		_a.Record(WriteA("new and typed"));
		_a.ClearOwnEntries();

		UndoResult result = await _b.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("a: new: a.lua changed meanwhile.", result.Message);

		_textOfA = "new";
		Assert.AreEqual(UndoOutcome.Applied, (await _b.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await _b.RedoAsync(Token)).Outcome);
		Assert.AreEqual("new", _textOfA);
	}

	[TestMethod]
	public async Task AnUndoneStepWhoseEntriesCheckTheContent_IsAskedInsteadOverAForgottenOne()
	{
		_a.Record(WriteA("typed"));
		Rename(isChecking: true);

		_ = await _a.UndoAsync(Token);
		_ = await _a.UndoAsync(Token);
		_a.ClearOwnEntries();

		Assert.AreEqual("a: new: a.lua changed meanwhile.", (await _b.RedoAsync(Token)).Message);

		_textOfA = "typed";
		Assert.AreEqual(UndoOutcome.Applied, (await _b.RedoAsync(Token)).Outcome);
	}

	[TestMethod]
	public void ACheckInOneDirectionOnly_DoesNotAnswerForTheContent()
	{
		_a.Record(new RecordingUndoEntry("base"));
		_tracker.RecordSpanning(UndoEntryFactory.Create("shared", () => { }, () => { }, checkUndo: () => UndoReadiness.Ready), [_a, _b]);
		_a.Record(new RecordingUndoEntry("typed"));
		_a.ClearOwnEntries();

		Assert.IsFalse(_b.CanUndo);
	}

	[TestMethod]
	public async Task AStepAtAnotherPlaceThanTheForgottenOne_RunsAsBefore()
	{
		_tracker.RecordSpanning(new RecordingUndoEntry("shared") { Places = UndoPlaces.Of("r1") }, [_a, _b]);
		_a.Record(new RecordingUndoEntry("own") { Places = UndoPlaces.Of("r2") });
		_a.ClearOwnEntries();

		Assert.AreEqual(UndoOutcome.Applied, (await _b.UndoAsync(Token)).Outcome);
	}

	[TestMethod]
	public async Task ACallThatTheStepDoesNotAllow_SaysThatItNeverEnds()
	{
		_tracker.RecordSpanning(new RecordingUndoEntry("move"), [_a, _b]);
		Assert.IsTrue((await _a.UndoHereOnlyAsync(_a.UndoSteps[0], Token)).IsPermanent);

		// The group lies under the step and over it, so the two become one.
		UndoTestHost host = new();
		UndoGroup group = host.Open("batch", "bob");

		_ = host.Write("bob", place: null, "1", group);
		_ = host.Write("ada", place: null, "2");
		_ = host.Write("bob", place: null, "3", group);
		group.Dispose();

		Assert.HasCount(2, host.Level.UndoSteps[0].Authors);
		Assert.IsTrue((await host.Level.ForAuthor("ada").UndoAsync(Token)).IsPermanent);
	}

	[TestMethod]
	public async Task ARefusalThatCanPass_OrThatDroppedTheStep_IsNotPermanent()
	{
		_a.Record(new RecordingUndoEntry("blocked") { UndoReadiness = UndoReadiness.Blocked("Not now.") });
		Assert.IsFalse((await _a.UndoAsync(Token)).IsPermanent);

		_a.Record(new RecordingUndoEntry("gone") { UndoReadiness = UndoReadiness.Obsolete("The trash was emptied.") });
		Assert.IsFalse((await _a.UndoAsync(Token)).IsPermanent);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ARevertOfAGroupUnderAForgottenStep_KeepsTheTyping(bool isChecking)
	{
		UndoGroup group = _tracker.BeginGroup("agent", "agent");
		_a.Record(WriteA("agent", isChecking));

		Task typing;

		using (ExecutionContext.SuppressFlow())
			typing = Task.Run(() => _a.Record(WriteA("agent and user")), Token);

		await typing;
		_a.ClearOwnEntries();

		UndoResult result = await group.RevertAsync(Token);

		Assert.AreEqual(isChecking ? UndoOutcome.Refused : UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(
			isChecking
				? "a: agent: a.lua changed meanwhile."
				: "\"agent\" could not be taken back, because a history forgot its own steps, so the document still holds its changes.",
			result.Message
		);

		Assert.AreEqual("agent and user", _textOfA);
		Assert.AreEqual(isChecking, _a.CanUndo, "A group whose entries look is a step now, and is asked again.");
	}

	/// <summary>The move that goes along keeps its own change in the document, which lies over the group.</summary>
	[TestMethod]
	public async Task ARevertOfAGroupUnderAStepThatLeftWithAForgottenOne_KeepsWhatThatOneDid()
	{
		UndoTestHost host = new();
		UndoGroup group = host.Open("agent", "agent");

		_ = host.Write("agent", "r1/a", "1", group);
		host.Tracker.RecordSpanning(new RecordingUndoEntry("move") { Author = "bob", Places = UndoPlaces.Of("r1") }, [host.Level, host.Tree]);
		_ = host.Write("bob", "r1/b", "typed");
		host.Level.ClearOwnEntries();

		Assert.IsFalse(host.Tree.CanUndo);
		Assert.AreEqual(UndoOutcome.Incomplete, (await group.RevertAsync(Token)).Outcome);
		Assert.AreEqual("1", host["r1/a"]);
	}

	[TestMethod]
	public void ACapture_CannotTellWhatLiesOverIt()
	{
		_a.Record(new RecordingUndoEntry("base"));

		using (_tracker.BeginGroup("Rename"))
		{
			using UndoCaptureHandle<string> capture = _a.BeginCapture(new UndoCaptureRequest<string>
			{
				Description = "capture",
				CaptureState = () => _textOfA,
				ApplyState = text => _textOfA = text,
				CheckState = _ => UndoReadiness.Ready,
			});

			_textOfA = "new";
			_ = capture.Commit();
			_b.Record(new RecordingUndoEntry("b"));
		}

		_a.Record(WriteA("typed"));
		_a.ClearOwnEntries();

		Assert.IsFalse(_b.CanUndo);
	}
}
