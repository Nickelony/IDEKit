namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers what stays after <see cref="UndoHistory.ClearOwnEntries"/> and after an obsolete step: a step next to a change that
/// no step describes any more runs only when its entries compare the content themselves, so nothing is lost without a word.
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

	/// <summary>
	/// One author who names no places loses one object. The overlap of the steps says nothing about them then, and one lost
	/// object must not end every step under it.
	/// </summary>
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AStepUnderAnObsoleteOne_OfAnAuthorWhoNamesNoPlaces_RunsAsBefore(bool isGroup)
	{
		_a.Record(new RecordingUndoEntry("older"));

		using (isGroup ? _tracker.BeginGroup("batch") : null)
		{
			_a.Record(Obsolete("gone"));

			if (isGroup)
				_a.Record(new RecordingUndoEntry("newer"));
		}

		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);
	}

	/// <summary>
	/// An agent deletes a texture into the trash and builds stairs on the floor of the user, and the trash is emptied. The
	/// stairs stay in the document without a step, so the undo of the floor would take them away without a word.
	/// </summary>
	[TestMethod]
	[DataRow("user", "agent", "room3", UndoOutcome.Refused, DisplayName = "the work of another author")]
	[DataRow("user", "agent", null, UndoOutcome.Refused, DisplayName = "the work of another author who names no places")]
	[DataRow("user", "user", "room3", UndoOutcome.Refused, DisplayName = "the work of the same author at the same place")]
	[DataRow("user", "user", null, UndoOutcome.Applied, DisplayName = "the work of the same author who names no places")]
	[DataRow("user", "agent", "room4", UndoOutcome.Applied, DisplayName = "the work of another author at another place")]
	public async Task AStepUnderWhatAnObsoleteStepLeftInTheDocument_IsRefusedWhereItWouldWriteOverIt(
		string author,
		string other,
		string? place,
		UndoOutcome expected
	)
	{
		_a.Record(new RecordingUndoEntry("floor") { Author = author, Places = PlacesOf(place is null ? null : "room3") });

		using (_tracker.BeginGroup("Rework", other))
		{
			_a.Record(Obsolete("delete a texture", place is null ? null : "textures"));
			_a.Record(new RecordingUndoEntry("stairs") { Places = PlacesOf(place) });
		}

		Assert.AreEqual(UndoOutcome.Refused, (await _a.ForAuthor(other).UndoAsync(Token)).Outcome);
		Assert.AreEqual("floor", UndoTestHost.Show(_a.UndoSteps));

		UndoResult result = await _a.ForAuthor(author).UndoAsync(Token);

		Assert.AreEqual(expected, result.Outcome);

		if (expected == UndoOutcome.Applied)
			return;

		Assert.AreEqual("'floor' cannot be undone, because it would write over a later change that has no step any more.", result.Message);

		// The host can still give the step up.
		_a.Discard(_a.UndoSteps[0], "the floor");
		Assert.IsFalse(_a.CanUndo);
	}

	[TestMethod]
	public async Task EveryObsoleteEntryOfAStep_CountsAsGoneFromTheDocument()
	{
		_a.Record(new RecordingUndoEntry("first") { Places = UndoPlaces.Of("textures/1") });
		_a.Record(new RecordingUndoEntry("second") { Places = UndoPlaces.Of("textures/2") });

		RecordingUndoEntry broken = new("broken") { Places = UndoPlaces.Of("textures/3"), CheckFailure = new InvalidOperationException("No answer.") };

		using (_tracker.BeginGroup("delete all", "agent"))
		{
			_a.Record(broken);
			_a.Record(Obsolete("delete 1", "textures/1"));
			_a.Record(Obsolete("delete 2", "textures/2"));
		}

		UndoResult result = await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("delete 2: The trash was emptied.", result.Message, "The first answer in the order of the run gives the reason.");

		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);
	}

	[TestMethod]
	public async Task AnEntryThatFindsInItsTurnThatItIsObsolete_CountsAsGone_AndTheOthersStay()
	{
		_a.Record(new RecordingUndoEntry("texture") { Author = "user", Places = UndoPlaces.Of("textures") });
		_a.Record(new RecordingUndoEntry("floor") { Author = "user", Places = UndoPlaces.Of("room3") });

		using (_tracker.BeginGroup("Rework", "agent"))
		{
			_a.Record(new RecordingUndoEntry("stairs") { Places = UndoPlaces.Of("room3") });
			_a.Record(new RecordingUndoEntry("delete a texture")
			{
				Places = UndoPlaces.Of("textures"),
				UndoFailure = new UndoRefusedException(UndoReadiness.Obsolete("The trash was emptied.")),
			});
		}

		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(_a.UndoSteps[0], Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(_a.UndoSteps[1], Token)).Outcome);
	}

	[TestMethod]
	public async Task AGroupThatIsOpenUnderWhatAnObsoleteStepLeft_IsRefusedToo()
	{
		UndoGroup group = _tracker.BeginGroup("user", "user");
		_a.Record(new RecordingUndoEntry("floor") { Places = UndoPlaces.Of("room3") });

		using (_tracker.BeginGroup("Rework", "agent"))
		{
			_a.Record(Obsolete("delete a texture", "textures"));
			_a.Record(new RecordingUndoEntry("stairs") { Places = UndoPlaces.Of("room3") });
		}

		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(Token)).Outcome);
		Assert.IsEmpty(_a.UndoSteps);

		group.Dispose();
		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(Token)).Outcome);
	}

	/// <summary>
	/// The redo of an agent finds that one of its entries can never run again, so the other one stays out of the document,
	/// and the step of the user was made for a state that holds it.
	/// </summary>
	[TestMethod]
	[DataRow("agent")]
	[DataRow("user")]
	public async Task AnUndoneStepOverWhatAnObsoleteOneKeptOut_IsRefused(string other)
	{
		using (_tracker.BeginGroup("Rework", other))
		{
			_a.Record(new RecordingUndoEntry("delete a texture") { Places = UndoPlaces.Of("textures"), RedoReadiness = UndoReadiness.Obsolete("It is gone.") });
			_a.Record(new RecordingUndoEntry("stairs") { Places = UndoPlaces.Of("room3") });
		}

		_a.Record(new RecordingUndoEntry("rail") { Author = "user", Places = UndoPlaces.Of("room3") });

		_ = await _a.UndoAsync(Token);
		_ = await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, (await _a.RedoAsync(Token)).Outcome);
		Assert.AreEqual("rail", UndoTestHost.Show(_a.RedoSteps));
		Assert.AreEqual(UndoOutcome.Refused, (await _a.RedoAsync(Token)).Outcome);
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
			"Undo 'Rename' first; it came after 'older'. 'Rename' cannot be undone, because it would write over a later change in 'a.lua' that has no step any more.",
			older.Message
		);

		UndoStep rename = _b.UndoSteps[0];
		Assert.IsFalse((await _b.UndoHereOnlyAsync(rename, Token)).IsPermanent);
		Assert.IsFalse(rename.IsPermanentlyRefused);
		Assert.IsFalse(_b.NextUndo?.IsPermanentlyRefused);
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
	public async Task ARedoNextToAForgottenStep_SaysThatItNeverEnds()
	{
		_a.Record(WriteA("typed"));
		Rename();

		_ = await _a.UndoAsync(Token);
		_ = await _a.UndoAsync(Token);
		_a.ClearOwnEntries();

		Assert.IsTrue(_b.NextRedo?.IsPermanentlyRefused);
		Assert.IsTrue((await _b.RedoAsync(Token)).IsPermanent);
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

		_a.Record(Obsolete("gone"));
		Assert.IsFalse((await _a.UndoAsync(Token)).IsPermanent);
	}

	private static RecordingUndoEntry Obsolete(string description, string? place = null) => new(description)
	{
		Places = PlacesOf(place),
		UndoReadiness = UndoReadiness.Obsolete("The trash was emptied."),
	};

	private static UndoPlaces PlacesOf(string? place) => place is null ? UndoPlaces.Everything : UndoPlaces.Of(place);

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
