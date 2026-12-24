namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers what stays after <see cref="UndoHistory.ClearOwnEntries"/>: a step next to a forgotten one runs only when its
/// entries compare the content themselves, so no text is lost without a word.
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

	[TestMethod]
	public async Task ARedoOverAForgottenStep_IsRefusedWithAMessage_AndDoesNotBringItsChangeBack()
	{
		_a.Record(WriteA("typed"));
		Rename();

		_ = await _a.UndoAsync(Token);
		_ = await _a.UndoAsync(Token);
		_a.ClearOwnEntries();

		UndoResult result = await _b.RedoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("'Rename' cannot be redone, because it was made after a change in 'a.lua' that has no step any more.", result.Message);
		Assert.AreEqual("old", _textOfA);
		Assert.AreEqual("old", _textOfB);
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

	// The entry answered that its change is gone, so nothing of it is in the document that an older entry could write over.
	[TestMethod]
	public async Task AStepUnderAnObsoleteOne_RunsAsBefore()
	{
		_a.Record(new RecordingUndoEntry("older"));
		_a.Record(new RecordingUndoEntry("gone") { UndoReadiness = UndoReadiness.Obsolete("The room is gone.") });

		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);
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
		Assert.AreEqual("agent and user", _textOfA);

		if (!isChecking)
			Assert.StartsWith("Another change reached the history after \"agent\" began", result.Message);

		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(Token)).Outcome, "The group is a step now, and the typing still lies over it.");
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
