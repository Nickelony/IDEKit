namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers what stays after <see cref="UndoHistory.ClearOwnEntries"/>: a step next to a change that no step describes any more
/// runs only when its entries compare the content themselves, so nothing is lost without a word.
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
	public async Task AnUndoUnderAForgottenStep_IsRefusedWithAMessage_AndKeepsTheTyping()
	{
		Rename();
		_a.Record(WriteA("new and typed"));
		_a.ClearOwnEntries();

		UndoResult result = await _b.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("'Rename' cannot be undone, because it would write over a later change in 'a.lua' that has no step any more.", result.Message);
		Assert.IsNull(result.BlockingStep);
		Assert.AreEqual("new and typed", _textOfA);
		Assert.AreEqual("new", _textOfB);
		Assert.AreEqual("Rename", UndoTestHost.Show(_b.UndoSteps), "The step stays, so the host can undo the part of the other file.");

		result = await _b.UndoHereOnlyAsync(_b.UndoSteps[0], Token);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("new and typed", _textOfA);
		Assert.AreEqual("old", _textOfB);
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
	public async Task ACheckInOneDirectionOnly_DoesNotAnswerForTheContent()
	{
		_a.Record(new RecordingUndoEntry("base"));
		_tracker.RecordSpanning(UndoEntryFactory.Create("shared", () => { }, () => { }, checkUndo: () => UndoReadiness.Ready), [_a, _b]);
		_a.Record(new RecordingUndoEntry("typed"));
		_a.ClearOwnEntries();

		Assert.AreEqual(UndoOutcome.Refused, (await _b.UndoAsync(Token)).Outcome);
	}

	[TestMethod]
	public async Task AStepAtAnotherPlaceThanTheForgottenOne_RunsAsBefore()
	{
		_tracker.RecordSpanning(new RecordingUndoEntry("shared") { Places = UndoPlaces.Of("r1") }, [_a, _b]);
		_a.Record(new RecordingUndoEntry("own") { Places = UndoPlaces.Of("r2") });
		_a.ClearOwnEntries();

		Assert.AreEqual(UndoOutcome.Applied, (await _b.UndoAsync(Token)).Outcome);
	}

	/// <summary>A host has to tell a refusal that never ends from one that passes, before the call and after it.</summary>
	[TestMethod]
	public async Task ARefusalNextToAForgottenStep_SaysThatItNeverEnds()
	{
		_b.Record(new RecordingUndoEntry("older"));
		Rename();
		_a.Record(WriteA("new and typed"));

		Assert.IsFalse(_b.NextUndo?.IsPermanentlyRefused);
		Assert.IsFalse((await _b.UndoAsync(Token)).IsPermanent, "The typing is only in the way.");

		int changes = 0;
		_b.Changed += (_, _) => changes++;
		_a.ClearOwnEntries();

		Assert.AreEqual(1, changes, "The other history tells that its step changed.");
		Assert.IsTrue(_b.NextUndo?.IsPermanentlyRefused);
		Assert.IsNull(_b.NextUndo?.FindBlockingStep());
		Assert.IsTrue((await _b.UndoAsync(Token)).IsPermanent);

		UndoResult older = await _b.UndoAsync(_b.UndoSteps[1], Token);

		Assert.IsTrue(older.IsPermanent);
		Assert.AreSame(_b.UndoSteps[0], older.BlockingStep);
		Assert.AreEqual(
			"'Rename' came after 'older' and cannot be undone, because it would write over a later change in 'a.lua' that has no step any more.",
			older.Message
		);

		UndoStep rename = _b.UndoSteps[0];
		Assert.IsFalse((await _b.UndoHereOnlyAsync(rename, Token)).IsPermanent);
		Assert.IsFalse(rename.IsPermanentlyRefused);
		Assert.IsFalse(_b.NextUndo?.IsPermanentlyRefused);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AStepThatIsRefusedForGood_NamesNothingToDoFirst(bool isFinished)
	{
		Rename();
		_a.Record(WriteA("new and typed"));
		_a.ClearOwnEntries();

		UndoStep rename = _b.UndoSteps[0];

		// Another author works over the step, and the wait for the end of that work would lead nowhere.
		UndoGroup work = _tracker.BeginGroup("Work", author: "grace");
		_b.Record(new RecordingUndoEntry("write") { Author = "grace" }, work);

		if (isFinished)
			work.Dispose();

		UndoResult result = await _b.UndoAsync(rename, Token);

		Assert.IsTrue(result.IsPermanent);
		Assert.IsNull(result.BlockingStep);
		Assert.IsNull(rename.FindBlockingStep());

		work.Dispose();
	}

	/// <summary>To undo what lies over the step first would not help, so the answer does not send anybody there.</summary>
	[TestMethod]
	public async Task AStepUnderANewerOne_NextToAForgottenOne_NamesTheReasonThatStays()
	{
		_b.Record(new RecordingUndoEntry("older"));
		Rename();
		_a.Record(WriteA("new and typed"));
		_a.ClearOwnEntries();
		_b.Record(new RecordingUndoEntry("newer"));

		UndoResult result = await _b.UndoAsync(_b.UndoSteps[1], Token);

		Assert.IsTrue(result.IsPermanent);
		Assert.IsNull(result.BlockingStep);

		result = await _b.UndoAsync(_b.UndoSteps[2], Token);

		Assert.IsTrue(result.IsPermanent);
		Assert.AreEqual("Rename", result.BlockingStep?.Description);
		Assert.AreEqual("Rename", _b.UndoSteps[2].FindBlockingStep()?.Description);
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
		Assert.IsFalse(host.Level.UndoSteps[0].IsPermanentlyRefused, "An undo for all authors runs it.");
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
	public async Task ARevertOfAGroupUnderAForgottenStep_TakesNothingBack(bool isChecking)
	{
		UndoGroup group = _tracker.BeginGroup("agent", "agent");
		_a.Record(WriteA("agent", isChecking));

		Task typing;

		using (ExecutionContext.SuppressFlow())
			typing = Task.Run(() => _a.Record(WriteA("agent and user")), Token);

		await typing;
		_a.ClearOwnEntries();

		UndoResult result = await group.RevertAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual(!isChecking, result.IsPermanent);
		Assert.AreEqual("agent and user", _textOfA);

		if (!isChecking)
			Assert.StartsWith("Another change reached the history after \"agent\" began", result.Message);

		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(Token)).Outcome, "The group is a step now, and the typing still lies over it.");
	}

	/// <summary>The step over the group never runs, so the message sends nobody there.</summary>
	[TestMethod]
	public async Task ARevertOfAGroupUnderAStepThatIsRefusedForGood_SaysSo()
	{
		UndoTestHost host = new();
		UndoGroup group = host.Open("agent", "agent");

		_ = host.Write("agent", "r1/a", "1", group);
		host.Tracker.RecordSpanning(new RecordingUndoEntry("move") { Author = "bob", Places = UndoPlaces.Of("r1") }, [host.Level, host.Tree]);
		_ = host.Write("bob", "r1/b", "typed");
		host.Level.ClearOwnEntries();

		UndoResult result = await group.RevertAsync(Token);

		Assert.IsTrue(result.IsPermanent);
		Assert.AreEqual(
			"Another change reached the history after \"agent\" began, so taking it back would undo over that change. 'move' by 'bob' came after "
				+ "'agent' and cannot be undone, because it would write over a later change that has no step any more. "
				+ "Nothing was taken back, and the group commits as its disposal would.",
			result.Message
		);
	}

	[TestMethod]
	public async Task ACapture_CannotTellWhatLiesOverIt()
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

		Assert.AreEqual(UndoOutcome.Refused, (await _b.UndoAsync(Token)).Outcome);
		Assert.AreEqual("typed", _textOfA);
	}
}
