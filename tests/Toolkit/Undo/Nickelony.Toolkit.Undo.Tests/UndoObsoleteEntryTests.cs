namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers entries that answer that they can never run again: they leave their step, the others run, and the answer names the
/// part that nothing takes back or does again.
/// </summary>
[TestClass]
public sealed class UndoObsoleteEntryTests
{
	private readonly UndoTracker _tracker = new();
	private readonly UndoHistory _a;
	private readonly UndoHistory _b;

	private readonly Dictionary<string, string> _document = new() { ["room3"] = "flat", ["room4"] = "flat" };
	private readonly List<string> _events = [];

	public UndoObsoleteEntryTests()
	{
		_a = _tracker.CreateHistory("a");
		_b = _tracker.CreateHistory("b");

		_a.StepChanged += (_, change) => _events.Add($"a: {change.Kind} {change.Step.Description} {change.DropKind}".TrimEnd());
		_b.StepChanged += (_, change) => _events.Add($"b: {change.Kind} {change.Step.Description} {change.DropKind}".TrimEnd());
	}

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static RecordingUndoEntry Gone(string description, string? place = null) => new(description)
	{
		Places = PlacesOf(place),
		UndoReadiness = UndoReadiness.Obsolete("The trash was emptied."),
	};

	private static UndoPlaces PlacesOf(string? place) => place is null ? UndoPlaces.Everything : UndoPlaces.Of(place);

	private IUndoEntry Write(string room, string text, string? author = null, bool isPlaced = true, bool isChecking = false)
	{
		string before = _document[room];
		_document[room] = text;

		return UndoEntryFactory.Create(
			text,
			() => _document[room] = before,
			() => _document[room] = text,
			isPlaced ? UndoPlaces.Of(room) : null,
			author,
			isChecking ? () => Expect(text) : null,
			isChecking ? () => Expect(before) : null
		);

		UndoReadiness Expect(string expected) => _document[room] == expected ? UndoReadiness.Ready : UndoReadiness.Blocked($"{room} changed meanwhile.");
	}

	[TestMethod]
	public async Task AnUndo_RunsTheOthers_AndNamesThePartThatNothingUndoes()
	{
		RecordingUndoEntry gone = Gone("delete a texture");

		using (_tracker.BeginGroup("Rework"))
		{
			_a.Record(gone);
			_a.Record(Write("room3", "stairs"));
		}

		UndoStep step = _a.UndoSteps[0];
		UndoResult result = await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(
			"Part of \"Rework\" could not be taken back, because nothing undoes delete a texture. The rest was taken back. "
				+ "delete a texture: The trash was emptied.",
			result.Message
		);

		Assert.AreSame(step, result.Step);
		Assert.AreEqual("flat", _document["room3"]);
		Assert.AreSequenceEqual(["check-undo delete a texture", "dispose delete a texture"], gone.Log);

		// The redo brings back all that the undo took, and the next undo is as incomplete as the first.
		Assert.AreSame(step, _a.NextRedo);
		Assert.AreEqual("delete a texture", step.PartWithoutUndo);
		Assert.AreEqual("room3", step.Places.ToString());

		Assert.AreEqual(UndoOutcome.Applied, (await _a.RedoAsync(Token)).Outcome);
		Assert.AreEqual("stairs", _document["room3"]);

		result = await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual("Part of \"Rework\" could not be taken back, because nothing undoes delete a texture. The rest was taken back.", result.Message);
	}

	[TestMethod]
	public async Task ARedo_RunsTheOthers_AndTheNextUndoTakesBackAllOfIt()
	{
		RecordingUndoEntry gone = new("delete a texture") { Places = UndoPlaces.Of("textures"), RedoReadiness = UndoReadiness.Obsolete("It is gone.") };

		using (_tracker.BeginGroup("Rework"))
		{
			_a.Record(gone);
			_a.Record(Write("room3", "stairs"));
		}

		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);

		UndoResult result = await _a.RedoAsync(Token);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(
			"Part of \"Rework\" could not be done again, because nothing redoes delete a texture. The rest was done again. delete a texture: It is gone.",
			result.Message
		);

		Assert.AreEqual("stairs", _document["room3"]);
		Assert.AreEqual(1, gone.DisposeCount);
		Assert.AreEqual("Rework", UndoTestHost.Show(_a.UndoSteps));
		Assert.AreEqual(1, _a.List.DepthOf(new UndoAuthorKey(null)));
		Assert.IsNull(_a.NextUndo?.PartWithoutUndo);
		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);
	}

	/// <summary>The tint would bring the import back with its undo, so it goes with it, unless its check finds out.</summary>
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ARedo_LeavesOutWhatWasMadeOverAnEntryThatIsGone(bool isGoneAsItRuns)
	{
		using (_tracker.BeginGroup("Import and tint"))
		{
			_a.Record(Import(isGoneAsItRuns));
			_a.Record(Write("room3", "tint"));
			_a.Record(new RecordingUndoEntry("glaze") { Places = UndoPlaces.Of("room3/floor") });
			_a.Record(Write("room4", "stairs"));
			_a.Record(new RecordingUndoEntry("compare") { Places = UndoPlaces.Of("room3"), ChecksContent = true });
		}

		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);

		UndoResult result = await _a.RedoAsync(Token);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(
			"Part of \"Import and tint\" could not be done again, because nothing redoes import, tint, glaze. The rest was done again. "
				+ "import: The file is gone.",
			result.Message
		);

		Assert.AreEqual("flat", _document["room3"]);
		Assert.AreEqual("stairs", _document["room4"]);

		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);
		Assert.AreEqual("flat", _document["room3"], "No undo does what the redo could not do.");
		Assert.AreEqual(UndoOutcome.Applied, (await _a.RedoAsync(Token)).Outcome);
	}

	// The paint would put the flat room back over what the glaze made, which nothing could bring back then.
	[TestMethod]
	[DataRow(false, false)]
	[DataRow(true, false)]
	[DataRow(false, true)]
	[DataRow(true, true)]
	public async Task AnUndo_LeavesOutWhatWasMadeUnderAnEntryThatIsGone(bool isGoneAsItRuns, bool isRevert)
	{
		UndoReadiness gone = UndoReadiness.Obsolete("The brush is gone.");
		UndoGroup group = _tracker.BeginGroup("Rework");

		_a.Record(Write("room3", "paint"));
		_document["room3"] = "glaze";

		_a.Record(
			new RecordingUndoEntry("glaze")
			{
				Places = UndoPlaces.Of("room3"),
				UndoReadiness = isGoneAsItRuns ? UndoReadiness.Ready : gone,
				UndoFailure = isGoneAsItRuns ? new UndoRefusedException(gone) : null,
			}
		);

		_a.Record(Write("room4", "stairs"));

		if (!isRevert)
			group.Dispose();

		UndoResult result = isRevert ? await group.RevertAsync(Token) : await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual("glaze", _document["room3"]);
		Assert.AreEqual("flat", _document["room4"]);

		if (!isRevert)
			Assert.AreEqual("paint, glaze", _a.NextRedo?.PartWithoutUndo);
	}

	// Its check said that it can run once the import did, and the import answers only as it runs that it cannot.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AnEntryThatLooks_LooksAgain_WhenOneBeforeItIsGoneAsItRuns(bool isRedo)
	{
		bool isArmed = false;

		using (_tracker.BeginGroup("Import and tint"))
		{
			Step("import");
			_a.Record(Write("room4", "stairs"));
			Step("tint");
		}

		if (isRedo)
			Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);

		(string room3, string room4) = (_document["room3"], _document["room4"]);
		isArmed = true;

		UndoResult result = isRedo ? await _a.RedoAsync(Token) : await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual($"{(isRedo ? "tint" : "import")}: room3 changed meanwhile.", result.Message);
		Assert.AreEqual((room3, room4), (_document["room3"], _document["room4"]), "What ran before it ran back.");

		isArmed = false;
		Assert.AreEqual(UndoOutcome.Applied, (isRedo ? await _a.RedoAsync(Token) : await _a.UndoAsync(Token)).Outcome);

		void Step(string text)
		{
			string before = _document["room3"];
			_document["room3"] = text;

			_a.Record(
				UndoEntryFactory.Create(
					text,
					() => Turn(before, isGone: !isRedo && text == "tint"),
					() => Turn(text, isGone: isRedo && text == "import"),
					UndoPlaces.Of("room3"),
					author: null,
					() => Expect(text),
					() => Expect(before)
				)
			);
		}

		void Turn(string text, bool isGone)
		{
			if (isArmed && isGone)
				throw new UndoRefusedException(UndoReadiness.Obsolete("It is gone."));

			_document["room3"] = text;
		}

		UndoReadiness Expect(string text) =>
			_tracker.EntriesAhead.Any(entry => entry.Places.Overlaps(UndoPlaces.Of("room3"))) || _document["room3"] == text
				? UndoReadiness.Ready
				: UndoReadiness.Blocked("room3 changed meanwhile.");
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ARedo_RunsWhatLiesUnderAnEntryThatIsGone(bool isGoneAsItRuns)
	{
		using (_tracker.BeginGroup("Paint and import"))
		{
			_a.Record(Write("room3", "paint"));
			_a.Record(Import(isGoneAsItRuns));
			_a.Record(Write("room3", "tint"));
		}

		_ = await _a.UndoAsync(Token);
		UndoResult result = await _a.RedoAsync(Token);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual("paint", _document["room3"]);

		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);
		Assert.AreEqual("flat", _document["room3"]);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task ARedoOfWhichNothingIsLeft_IsRefusedAndDropsTheStep(bool isGoneAsItRuns)
	{
		using (_tracker.BeginGroup("Import and tint"))
		{
			_a.Record(Import(isGoneAsItRuns));
			_a.Record(Write("room3", "tint"));
		}

		_ = await _a.UndoAsync(Token);
		UndoResult result = await _a.RedoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("import: The file is gone.", result.Message);
		Assert.AreEqual("flat", _document["room3"]);
		Assert.IsFalse(_a.CanRedo);
	}

	[TestMethod]
	public async Task ARedoOfAStepThatIsGone_EndsTheRedoOfTheStepsOverIt()
	{
		_a.Record(Import(isGoneAsItRuns: false));
		_a.Record(Write("room4", "stairs"));
		_a.Record(Write("room3", "tint"));
		_a.Record(Write("room3", "glaze"));
		_a.Record(new RecordingUndoEntry("compare") { Places = UndoPlaces.Of("room3"), ChecksContent = true });

		for (int count = 0; count < 5; count++)
			_ = await _a.UndoAsync(Token);

		_events.Clear();

		Assert.AreEqual(UndoOutcome.Refused, (await _a.RedoAsync(Token)).Outcome);
		Assert.AreSequenceEqual(["a: Dropped import Obsolete", "a: Dropped glaze RedoEnded", "a: Dropped tint RedoEnded"], _events);
		Assert.AreEqual("stairs | compare", UndoTestHost.Show(_a.RedoSteps));
	}

	private RecordingUndoEntry Import(bool isGoneAsItRuns)
	{
		UndoReadiness gone = UndoReadiness.Obsolete("The file is gone.");
		string before = _document["room3"];

		_document["room3"] = "import";

		return new RecordingUndoEntry("import")
		{
			Places = UndoPlaces.Of("room3"),
			RedoReadiness = isGoneAsItRuns ? UndoReadiness.Ready : gone,
			RedoFailure = isGoneAsItRuns ? new UndoRefusedException(gone) : null,
			OnUndo = () => _document["room3"] = before,
		};
	}

	/// <summary>
	/// The stairs were built on what the older step made. Taking that back first would lose them, and no step would hold them.
	/// </summary>
	[TestMethod]
	[DataRow("user", "agent", true)]
	[DataRow("user", "user", true)]
	[DataRow("user", "user", false)]
	[DataRow("user", "agent", false)]
	public async Task AStepUnderTheOthers_ComesAfterThem_WhoeverMadeIt(string author, string other, bool isPlaced)
	{
		_a.Record(Write("room3", "floor", author, isPlaced, isChecking: true));

		using (_tracker.BeginGroup("Rework", other))
		{
			_a.Record(Gone("delete a texture", isPlaced ? "textures" : null));
			_a.Record(Write("room3", "stairs", isPlaced: isPlaced));
		}

		UndoResult refused = await _a.UndoAsync(_a.UndoSteps[1], Token);

		Assert.AreEqual("Rework", refused.BlockingStep?.Description);
		Assert.AreEqual(UndoOutcome.Incomplete, (await _a.ForAuthor(other).UndoAsync(Token)).Outcome);
		Assert.AreEqual("floor", _document["room3"]);

		Assert.AreEqual(UndoOutcome.Applied, (await _a.ForAuthor(author).UndoAsync(Token)).Outcome);
		Assert.AreEqual("flat", _document["room3"]);

		Assert.AreEqual(UndoOutcome.Applied, (await _a.RedoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await _a.RedoAsync(Token)).Outcome);
		Assert.AreEqual("stairs", _document["room3"]);
	}

	[TestMethod]
	public async Task AStepWithNothingElse_IsRefusedAndLeavesAlone()
	{
		_a.Record(new RecordingUndoEntry("older") { ChecksContent = true });

		using (_tracker.BeginGroup("Clean up"))
		{
			_a.Record(Gone("delete 1"));
			_a.Record(Gone("delete 2"));
		}

		UndoResult result = await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("delete 2: The trash was emptied.", result.Message, "The first answer in the order of the run gives the reason.");
		Assert.IsFalse(_a.CanRedo);
		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);
	}

	[TestMethod]
	[DataRow(3, "delete 1, delete 2, delete 3")]
	[DataRow(500, "delete 1, delete 2, delete 3 and 497 more")]
	public async Task ManyEntries_AreNotAllNamed(int count, string named)
	{
		using (_tracker.BeginGroup("Clean up"))
		{
			_a.Record(Write("room3", "stairs"));

			for (int index = 1; index <= count; index++)
				_a.Record(Gone($"delete {index}", $"textures/{index}"));
		}

		_ = await _a.UndoAsync(Token);
		Assert.AreEqual(named, _a.NextRedo?.PartWithoutUndo);
	}

	[TestMethod]
	public async Task ABlockedEntry_KeepsTheWholeStep_AlsoTheEntriesThatAreGone()
	{
		RecordingUndoEntry blocked = new("save a file")
		{
			Places = UndoPlaces.Of("files"),
			UndoReadiness = UndoReadiness.Blocked("A program holds the file.")
		};

		RecordingUndoEntry gone = Gone("delete a texture", "textures");

		using (_tracker.BeginGroup("Rework"))
		{
			_a.Record(blocked);
			_a.Record(gone);
		}

		UndoResult result = await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("save a file: A program holds the file.", result.Message);
		Assert.AreEqual("Rework", UndoTestHost.Show(_a.UndoSteps));
		Assert.AreEqual(0, gone.DisposeCount);

		blocked.UndoReadiness = UndoReadiness.Ready;

		Assert.AreEqual(UndoOutcome.Incomplete, (await _a.UndoAsync(Token)).Outcome);
		Assert.Contains("undo save a file", blocked.Log);
	}

	// An entry that refuses in its turn changed nothing, so neither what ran before it nor what comes after it is in doubt.
	[TestMethod]
	[DataRow(0)]
	[DataRow(1)]
	[DataRow(2)]
	public async Task AnEntryThatFindsItInItsTurn_LeavesTheOthersToRun(int place)
	{
		List<string> log = [];
		string[] names = ["one", "two", "three"];

		using (_tracker.BeginGroup("Rework"))
		{
			for (int index = 0; index < names.Length; index++)
			{
				UndoRefusedException? refusal = index == place ? new UndoRefusedException(UndoReadiness.Obsolete("It is gone.")) : null;
				_a.Record(new RecordingUndoEntry(names[index], log) { Places = UndoPlaces.Of(names[index]), UndoFailure = refusal });
			}
		}

		UndoResult result = await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(names[place], _a.NextRedo?.PartWithoutUndo);
		Assert.AreSequenceEqual(["undo three", "undo two", "undo one", $"dispose {names[place]}"], [.. log.Skip(3)]);
		Assert.IsNull(_a.BarrierDescription);

		Assert.AreEqual(UndoOutcome.Applied, (await _a.RedoAsync(Token)).Outcome);
	}

	[TestMethod]
	public async Task AStepWhoseEntriesAllFindItInTheirTurn_IsRefused()
	{
		using (_tracker.BeginGroup("Rework"))
		{
			_a.Record(new RecordingUndoEntry("one") { UndoFailure = new UndoRefusedException(UndoReadiness.Obsolete("Gone.")) });
			_a.Record(Gone("two"));
		}

		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(Token)).Outcome);
		Assert.IsFalse(_a.CanUndo);
		Assert.IsFalse(_a.CanRedo);
	}

	[TestMethod]
	public async Task AStepOverSeveralHistories_LeavesTheOneInWhichNothingOfItIsLeft()
	{
		using (_tracker.BeginGroup("Rework"))
		{
			_a.Record(Gone("delete a texture"));
			_b.Record(Write("room3", "stairs"));
		}

		UndoStep here = _a.UndoSteps[0];
		UndoStep there = _b.UndoSteps[0];
		_events.Clear();

		UndoResult result = await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreSame(here, result.Step);
		Assert.AreSequenceEqual(["a: Dropped Rework Obsolete", "b: Undone Rework"], _events);

		Assert.IsFalse(_a.CanUndo);
		Assert.IsFalse(_a.CanRedo);
		Assert.IsNull(here.FindBlockingStep());
		Assert.AreSame(there, _b.NextRedo);
		Assert.AreEqual("delete a texture", there.PartWithoutUndo);

		Assert.AreEqual(UndoOutcome.NothingToApply, (await _a.RedoAsync(here, Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await _b.RedoAsync(Token)).Outcome);
	}

	[TestMethod]
	public async Task AHistoryThatLosesItsOldestPart_NoLongerEndsAtItsBarrier()
	{
		_a.RecordBarrier("a permanent delete");

		using (_tracker.BeginGroup("Rework"))
		{
			_a.Record(Gone("delete a texture"));
			_b.Record(Write("room3", "stairs"));
		}

		Assert.AreEqual(UndoOutcome.Incomplete, (await _b.UndoAsync(Token)).Outcome);
		Assert.IsEmpty(_a.UndoSteps);
		Assert.IsNull(_a.BarrierDescription, "The list ends at a loss that the barrier did not cause.");
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task AnUndoInOneHistory_DecidesForThatPartAlone(bool isAllGone)
	{
		RecordingUndoEntry there = Gone("there");

		using (_tracker.BeginGroup("Rework"))
		{
			_a.Record(Gone("here"));

			if (!isAllGone)
				_a.Record(Write("room3", "stairs"));

			_b.Record(there);
			_b.Record(Write("room4", "table"));
		}

		UndoResult result = await _a.UndoHereOnlyAsync(_a.UndoSteps[0], Token);

		Assert.AreEqual(isAllGone ? UndoOutcome.Refused : UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual("flat", _document["room3"]);
		Assert.AreEqual("table", _document["room4"]);
		Assert.AreEqual(!isAllGone, _a.CanRedo);

		Assert.AreEqual(0, there.DisposeCount);
		Assert.IsNull(_b.UndoSteps.Single().PartWithoutUndo);
		Assert.AreEqual(UndoOutcome.Incomplete, (await _b.UndoAsync(Token)).Outcome);
		Assert.AreEqual("flat", _document["room4"]);
	}

	[TestMethod]
	public async Task AnEntryOverSeveralHistories_LeavesAllOfThem_AndTheOthersStayOneStep()
	{
		using (_tracker.BeginGroup("Rename"))
		{
			_tracker.RecordSpanning(Gone("move the file"), [_a, _b]);
			_a.Record(Write("room3", "stairs"));
			_b.Record(Write("room4", "table"));
		}

		Assert.AreEqual(UndoOutcome.Incomplete, (await _a.UndoAsync(Token)).Outcome);
		Assert.AreEqual("move the file", _b.NextRedo?.PartWithoutUndo);
		Assert.AreEqual(UndoOutcome.Applied, (await _b.RedoAsync(Token)).Outcome);
		Assert.AreEqual("stairs table", string.Join(" ", _document.Values));
	}

	[TestMethod]
	public async Task ARevertOfAGroup_TakesBackTheOthers()
	{
		UndoGroup group = _tracker.BeginGroup("Rework");
		RecordingUndoEntry gone = Gone("delete a texture");

		_a.Record(gone);
		_a.Record(Write("room3", "stairs"));

		UndoResult result = await group.RevertAsync(Token);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(
			"Part of \"Rework\" could not be taken back, because nothing undoes delete a texture. The rest was taken back. "
				+ "delete a texture: The trash was emptied.",
			result.Message
		);

		Assert.AreEqual("flat", _document["room3"]);
		Assert.AreEqual(1, gone.DisposeCount);
		Assert.IsFalse(_a.CanUndo);
	}

	[TestMethod]
	public async Task ARevertOfAGroupWithNothingElse_IsRefusedAndLeavesNoStep()
	{
		UndoGroup group = _tracker.BeginGroup("Rework");
		RecordingUndoEntry gone = Gone("delete a texture");

		_a.Record(gone);

		UndoResult result = await group.RevertAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual(
			"delete a texture: The trash was emptied. Some or all of \"Rework\" stays in the document with no step to undo, because nothing undoes delete a texture.",
			result.Message
		);

		Assert.AreEqual(1, gone.DisposeCount);
		Assert.IsFalse(_a.CanUndo);
		Assert.AreSequenceEqual(["a: Recorded Rework", "a: Dropped Rework Obsolete"], _events);
	}

	// The capture and the change in its middle cannot stay without each other, so nothing of the step can be left out alone.
	[TestMethod]
	[DataRow(false, false)]
	[DataRow(false, true)]
	[DataRow(true, false)]
	[DataRow(true, true)]
	public async Task AnUndoOfACaptureWithAChangeInItsMiddle_LeavesAllOfItWhenAnEntryIsGone(bool isRevert, bool isGoneElsewhere)
	{
		UndoGroup group = BuildOverACapture(Gone("cut the link", "room4"), isGoneElsewhere ? _b : _a);

		if (!isRevert)
			group.Dispose();

		UndoResult result = isRevert ? await group.RevertAsync(Token) : await _a.UndoAsync(Token);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.Contains("cut the link: The trash was emptied.", result.Message!);
		Assert.AreEqual("dragged linked", string.Join(" ", _document.Values));
		Assert.IsFalse(_a.CanUndo || _a.CanRedo || _b.CanUndo || _b.CanRedo);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AnUndoOfACaptureWithAChangeInItsMiddle_EndsAtAnEntryThatIsGoneAsItRuns(bool isAnyBeforeIt)
	{
		RecordingUndoEntry gone = new("cut the link")
		{
			Places = UndoPlaces.Of("room4"),
			UndoFailure = new UndoRefusedException(UndoReadiness.Obsolete("The trash was emptied.")),
		};

		using (BuildOverACapture(gone, _a))
		{
			if (isAnyBeforeIt)
				_a.Record(new RecordingUndoEntry("play a sound") { Places = UndoPlaces.Of("room5") });
		}

		UndoResult result = await _a.UndoAsync(Token);

		Assert.AreEqual(isAnyBeforeIt ? UndoOutcome.Failed : UndoOutcome.Refused, result.Outcome);
		Assert.Contains("The trash was emptied.", result.Message!);
		Assert.AreEqual("dragged linked", string.Join(" ", _document.Values));
		Assert.AreEqual(!isAnyBeforeIt, _a.CanUndo);
	}

	/// <summary>Opens a group that dragged room 3 with a tint in the middle, and painted room 4 before an entry that is gone.</summary>
	private UndoGroup BuildOverACapture(IUndoEntry gone, UndoHistory history)
	{
		UndoGroup group = _tracker.BeginGroup("Rework");

		UndoCaptureHandle<string> drag = _a.BeginCapture(
			new UndoCaptureRequest<string>
			{
				Description = "drag",
				Places = UndoPlaces.Of("room3"),
				CaptureState = () => _document["room3"],
				ApplyState = state => _document["room3"] = state,
			}
		);

		_a.Record(Write("room3", "tinted"));
		_document["room3"] = "dragged";
		_ = drag.Commit();

		history.Record(Write("room4", "painted"));
		_document["room4"] = "linked";
		history.Record(gone);

		return group;
	}

	[TestMethod]
	public async Task AGroupThatIsOpenUnderTheOthers_CommitsAStepThatCanBeUndone()
	{
		UndoGroup group = _tracker.BeginGroup("user", "user");
		_a.Record(Write("room3", "floor"));

		using (_tracker.BeginGroup("Rework", "agent"))
		{
			_a.Record(Gone("delete a texture", "textures"));
			_a.Record(Write("room3", "stairs"));
		}

		Assert.AreEqual(UndoOutcome.Incomplete, (await _a.UndoAsync(Token)).Outcome);

		group.Dispose();
		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(Token)).Outcome);
		Assert.AreEqual("flat", _document["room3"]);
	}

	/// <summary>
	/// The paint is still there although nothing undoes it, so an undo of what lies under it would write over it without a
	/// word.
	/// </summary>
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task TheStepsUnderAStepThatIsGone_StayOnlyWhenTheyLook(bool isChecking)
	{
		_a.Record(Write("room4", "table"));
		_a.Record(Write("room3", "floor", isChecking: isChecking));
		RecordPaint();

		_events.Clear();
		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(Token)).Outcome);

		string[] left = ["a: Dropped paint Obsolete", .. isChecking ? (string[])[] : ["a: Dropped floor Obsolete"]];
		Assert.AreSequenceEqual(left, _events);
		Assert.AreEqual(isChecking ? "floor | table" : "table", UndoTestHost.Show(_a.UndoSteps));

		if (isChecking)
			Assert.AreEqual("room3 changed meanwhile.", (await _a.UndoAsync(Token)).Message);

		Assert.AreEqual(UndoOutcome.Applied, (await _a.UndoAsync(_a.UndoSteps[^1], Token)).Outcome);
		Assert.AreEqual("paint", _document["room3"]);
		Assert.AreEqual("flat", _document["room4"]);
	}

	/// <summary>A step that goes along keeps its own changes in the document, for which the same holds.</summary>
	[TestMethod]
	public async Task WhatLiesUnderAStepThatLeftWithAGoneOne_StaysOnlyWhenItLooks()
	{
		_a.Record(Write("room4", "shelf"));
		_a.Record(Write("room4", "lamp", isChecking: true));

		using (_tracker.BeginGroup("Rework"))
		{
			_a.Record(Write("room4", "table"));
			_a.Record(Write("room3", "carpet"));
			_b.Record(new RecordingUndoEntry("note"));
		}

		RecordPaint();
		_ = await _a.UndoAsync(Token);

		Assert.AreEqual("lamp", UndoTestHost.Show(_a.UndoSteps));
		Assert.IsFalse(_b.CanUndo);
		Assert.AreEqual("room4 changed meanwhile.", (await _a.UndoAsync(Token)).Message);
		Assert.AreEqual("paint table", string.Join(" ", _document.Values));
	}

	/// <summary>A step leaves as a whole, so what is left of the group leaves when it would become a step.</summary>
	[TestMethod]
	public async Task AnOpenGroupUnderAStepThatIsGone_LosesTheChangeThatDoesNotLook()
	{
		UndoGroup group = _tracker.BeginGroup("Rework");

		_a.Record(Write("room4", "table"), group);
		_a.Record(Write("room3", "floor"), group);

		Task paint;

		using (ExecutionContext.SuppressFlow())
			paint = Task.Run(RecordPaint, Token);

		await paint;
		Assert.AreEqual(UndoOutcome.Refused, (await _a.UndoAsync(Token)).Outcome);

		UndoResult result = await group.RevertAsync(Token);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(
			"Part of \"Rework\" could not be taken back, because nothing undoes paint, so the document still holds that part. The rest was taken back.",
			result.Message
		);

		Assert.AreEqual("paint", _document["room3"]);
		Assert.AreEqual("flat", _document["room4"]);
	}

	private void RecordPaint()
	{
		_document["room3"] = "paint";

		_a.Record(new RecordingUndoEntry("paint")
		{
			Author = "bob",
			Places = UndoPlaces.Of("room3"),
			UndoReadiness = UndoReadiness.Obsolete("The file is gone."),
		});
	}

	/// <summary>
	/// The change of a gone entry stays in the document, and an entry that merged into a step under it would reach under it.
	/// </summary>
	[TestMethod]
	[DataRow("textures", 1, DisplayName = "at another place")]
	[DataRow("room3", 2, DisplayName = "at the same place")]
	public async Task AGoneEntry_EndsTheMergesIntoTheStepsUnderItAlone(string place, int steps)
	{
		RecordingUndoEntry Drag(string description) => new(description) { Author = "ada", Places = UndoPlaces.Of("room3"), ChecksContent = true, MergesWith = _ => true };

		_a.Record(Drag("drag"));
		_a.Record(new RecordingUndoEntry("delete a texture")
		{
			Author = "bob",
			Places = UndoPlaces.Of(place),
			UndoReadiness = UndoReadiness.Obsolete("The trash was emptied."),
		});

		Assert.AreEqual(UndoOutcome.Refused, (await _a.ForAuthor("bob").UndoAsync(Token)).Outcome);
		Assert.IsEmpty(_a.ForAuthor("bob").UndoSteps);

		_a.Record(Drag("drag on"));
		Assert.HasCount(steps, _a.UndoSteps);
	}

	/// <summary>What nothing takes back is still in the document, so only a file without the whole step differs from it.</summary>
	[TestMethod]
	public async Task TheSavedPoint_CountsThePartThatStays()
	{
		_a.MarkSaved();

		using (_tracker.BeginGroup("Rework"))
		{
			_a.Record(Gone("delete a texture", "textures"));
			_a.Record(Write("room3", "stairs"));
		}

		_ = await _a.UndoAsync(Token);
		Assert.IsTrue(_a.IsDirty, "The texture is still gone.");

		_a.MarkSaved();
		_ = await _a.RedoAsync(Token);
		Assert.IsTrue(_a.IsDirty);

		_ = await _a.UndoAsync(Token);
		Assert.IsFalse(_a.IsDirty);
	}

	[TestMethod]
	public async Task TheSizeOfTheHistory_CountsTheOthersAlone()
	{
		RecordingUndoEntry gone = Gone("delete a texture");
		gone.EstimatedBytes = 100;

		using (_tracker.BeginGroup("Rework"))
		{
			_a.Record(gone);
			_a.Record(new RecordingUndoEntry("stairs") { EstimatedBytes = 10 });
		}

		_ = await _a.UndoAsync(Token);
		Assert.AreEqual(10, _a.List.Bytes);
	}
}
