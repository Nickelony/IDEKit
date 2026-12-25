namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoCaptureTests
{
	[TestMethod]
	public async Task Commit_RecordsOneEntryThatSwapsTheStateInBothDirections()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 1 };

		using UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Move slider"));

		slider.Value = 2;

		Assert.AreEqual(UndoCaptureOutcome.Recorded, capture.Commit());

		Assert.AreEqual("Move slider", history.NextUndo?.Description);

		_ = await history.UndoAsync();
		Assert.AreEqual(1, slider.Value);

		slider.Value = 5;
		Assert.IsFalse(history.CanUndo);

		_ = await history.RedoAsync();
		Assert.AreEqual(2, slider.Value, "The redo applies the state that the entry held, which is the state after the change.");
	}

	[TestMethod]
	public void AnOpenCapture_DoesNotCountAsAnUnsavedChange_AndItsEndDoes()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 1 };

		using UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Move slider"));
		slider.Value = 2;

		Assert.IsFalse(history.IsDirty, "Nothing tells yet whether the host changed anything.");

		_ = capture.Commit();
		Assert.IsTrue(history.IsDirty);
	}

	[TestMethod]
	public async Task Undo_CapturesTheStateNow_SoTheRedoReturnsToWhatTheStateWasWhenTheUndoRan()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 1 };

		using (UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Move")))
		{
			slider.Value = 2;
			_ = capture.Commit();
		}

		slider.Value = 7;

		_ = await history.UndoAsync();
		Assert.AreEqual(1, slider.Value);

		_ = await history.RedoAsync();
		Assert.AreEqual(7, slider.Value, "The redo state is whatever the state was when the undo ran.");
	}

	[TestMethod]
	public async Task Dispose_WithoutCommit_RecordsWhatChanged_AndNothingWhenTheHostPutItBack()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 1 };

		using (history.BeginCapture(slider.Request("Move")))
		{
			slider.Value = 2;
			slider.Value = 1;
		}

		Assert.IsFalse(history.CanUndo);

		using (history.BeginCapture(slider.Request("Move")))
			slider.Value = 2;

		_ = await history.UndoAsync();
		Assert.AreEqual(1, slider.Value);
	}

	[TestMethod]
	public void Commit_OfAnUnchangedState_RecordsNothing()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 3 };

		using UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Drag"));

		slider.Value = 9;
		slider.Value = 3;

		Assert.AreEqual(UndoCaptureOutcome.Unchanged, capture.Commit());
		Assert.IsFalse(history.CanUndo, "A drag that ends where it started leaves no entry.");
	}

	[TestMethod]
	public void Commit_UsesTheComparerOfTheRequest()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 10 };

		UndoCaptureRequest<int> request = slider.Request("Round") with { Comparer = new RoundingComparer() };

		using UndoCaptureHandle<int> capture = history.BeginCapture(request);

		slider.Value = 12;

		Assert.AreEqual(UndoCaptureOutcome.Unchanged, capture.Commit(), "The comparer treats 10 and 12 as one state.");
	}

	[TestMethod]
	public void Commit_Twice_Throws()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 1 };

		using UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Move"));

		slider.Value = 2;
		_ = capture.Commit();

		Assert.ThrowsExactly<InvalidOperationException>(() => capture.Commit());
	}

	[TestMethod]
	public async Task Check_ReceivesTheHeldStateAndCanBeObsolete()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 1, Maximum = 10 };
		List<int> checkedStates = [];

		UndoCaptureRequest<int> request = slider.Request("Move") with
		{
			CheckState = state =>
			{
				checkedStates.Add(state);
				return state <= slider.Maximum ? UndoReadiness.Ready : UndoReadiness.Obsolete("The range shrank.");
			},
		};

		using (UndoCaptureHandle<int> capture = history.BeginCapture(request))
		{
			slider.Value = 2;
			_ = capture.Commit();
		}

		slider.Maximum = 0;

		UndoResult result = await history.UndoAsync();

		Assert.AreSequenceEqual([1], checkedStates);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The range shrank.", result.Message);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task MergeKey_JoinsTheCapturesOfOneDragIntoOneStepThatReturnsToTheStateBeforeIt()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 1 };

		for (int value = 2; value <= 6; value++)
		{
			using UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Drag") with { MergeKey = "slider drag" });

			slider.Value = value;
			Assert.AreEqual(UndoCaptureOutcome.Recorded, capture.Commit());
		}

		Assert.HasCount(1, history.UndoSteps.Select(step => step.Description));

		_ = await history.UndoAsync();

		Assert.AreEqual(1, slider.Value, "The state to return to is the state before the drag.");
		Assert.IsFalse(history.CanUndo);

		_ = await history.RedoAsync();

		Assert.AreEqual(6, slider.Value);
	}

	[TestMethod]
	public void MergeKey_OfDifferentValues_KeepsTheStepsApart()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 1 };

		foreach (string key in new[] { "first drag", "second drag" })
		{
			using UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Drag") with { MergeKey = key });

			slider.Value++;
			_ = capture.Commit();
		}

		Assert.HasCount(2, history.UndoSteps.Select(step => step.Description));
	}

	[TestMethod]
	public void Commit_JoinsTheGroupOfTheRequest()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		Slider slider = new() { Value = 1 };

		using (UndoGroup group = tracker.BeginGroup("Step"))
		{
			UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Move") with { Group = group });
			Task commit;

			slider.Value = 2;

			using (ExecutionContext.SuppressFlow())
				commit = Task.Run(capture.Commit);

			commit.GetAwaiter().GetResult();
			capture.Dispose();
		}

		Assert.AreSequenceEqual(["Step"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	// The change of the host would follow the call, and nothing could record it then.
	[TestMethod]
	public async Task ACaptureForAGroupOfAnotherTracker_IsRefusedBeforeTheHostChangesAnything()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		using UndoGroup foreign = new UndoTracker().BeginGroup("Step");
		UndoCaptureRequest<int> request = new Slider().Request("Move") with { Group = foreign };

		history.Record(new RecordingUndoEntry("earlier"));

		_ = Assert.ThrowsExactly<ArgumentException>(() => history.BeginCapture(request));
		_ = Assert.ThrowsExactly<ArgumentException>(() => history.TryBeginCapture(request, out _, out _));

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome, "The call held no place.");
	}

	[TestMethod]
	public async Task EstimateBytes_CountsTheHeldStateAgainstTheBudget()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 100 });
		Slider slider = new() { Value = 0 };

		for (int value = 1; value <= 3; value++)
		{
			using UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Move") with { EstimateBytes = _ => 60 });

			slider.Value = value;
			_ = capture.Commit();
		}

		Assert.HasCount(1, history.UndoSteps.Select(step => step.Description), "Two entries of 60 bytes exceed the budget of 100.");

		_ = await history.UndoAsync();

		Assert.AreEqual(2, slider.Value);
	}

	[TestMethod]
	public void BeginCapture_RejectsARequestWithoutDelegates()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");

		Assert.ThrowsExactly<ArgumentNullException>(() => history.BeginCapture<int>(null!));

		UndoCaptureRequest<int> request = new()
		{
			Description = "Move",
			CaptureState = null!,
			ApplyState = _ => { },
		};

		Assert.ThrowsExactly<ArgumentNullException>(() => history.BeginCapture(request));
	}

	// ---- What the old state holds.

	// A view that publishes held typing when its state is read records inside the call that begins the capture.
	[TestMethod]
	public async Task BeginCapture_WhoseStateRecordsHeldTyping_LiesOverIt()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		string text = "a";
		string held = "b";

		using UndoCaptureHandle<string> capture = history.BeginCapture(
			new UndoCaptureRequest<string>
			{
				Description = "cut",
				ApplyState = state => text = state,

				CaptureState = () =>
				{
					if (held.Length > 0)
					{
						string before = text;
						string after = text + held;

						text = after;
						held = string.Empty;
						history.Record(UndoEntryFactory.Create("type b", () => text = before, () => text = after));
					}

					return text;
				},
			}
		);

		text += "c";

		Assert.AreEqual(UndoCaptureOutcome.Recorded, capture.Commit());
		Assert.AreEqual("cut | type b", UndoTestHost.Show(history.UndoSteps));

		_ = await history.UndoAsync();
		Assert.AreEqual("ab", text);

		_ = await history.UndoAsync();
		Assert.AreEqual("a", text);
	}

	// Another thread records while the state is read, and nothing tells whether the state holds that change.
	[TestMethod]
	public async Task BeginCapture_WhileAnotherThreadRecordsAtThePlace_LeavesNoStep()
	{
		UndoTestHost host = new();
		UndoCaptureRequest<string[]> request = host.CreateRequest("drag", "ada", "r1/a");
		bool isOpen = false;

		using UndoCaptureHandle<string[]> capture = host.Level.BeginCapture(
			request with
			{
				CaptureState = () =>
				{
					string[] state = request.CaptureState();

					if (isOpen)
						return state;

					// The wait for a task can run it on this thread.
					Thread other = new(() => host.Write("grace", "r1/a", "typed"));
					other.Start();
					other.Join();

					return state;
				},
			}
		);

		host.Set("r1/a", "dragged");
		isOpen = true;

		Assert.AreEqual(UndoCaptureOutcome.NoStep, capture.Commit());
		Assert.IsFalse(host.Level.CanUndo, "The undo of the typing would throw away the drag, and the undo of the drag the typing.");
		Assert.IsTrue(host.Level.IsDirty);

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("dragged - -", host.Values);
	}

	[TestMethod]
	public void BeginCapture_WhoseStateThrows_FreesThePlaces()
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");

		_ = Assert.ThrowsExactly<IOException>(() =>
			host.Level.BeginCapture(host.CreateRequest("drag", "ada", "r1/a") with { CaptureState = ThrowAfterARecord })
		);

		Assert.IsTrue(host.Level.TryBeginGroup("batch", UndoPlaces.Of("r1/a"), out UndoGroup? group, out _));
		group.Dispose();
		Assert.AreEqual("2 | 1", UndoTestHost.Show(host.Level.UndoSteps), "The capture changed nothing.");

		string[] ThrowAfterARecord()
		{
			_ = host.Write("ada", "r1/a", "2");
			throw new IOException("The view is gone.");
		}
	}

	// ---- A run that changes the place while a capture is open.

	[TestMethod]
	[DataRow("commit")]
	[DataRow("commit unchanged")]
	[DataRow("dispose")]
	public async Task ACaptureWhosePlaceAnUndoChanged_LeavesNoStep_AndEndsTheHistoryThere(string end)
	{
		UndoTestHost host = new();
		GatedUndoEntry running = new("rename") { Places = UndoPlaces.Of("r1/a") };

		_ = host.Write("ada", "r1/a", "1");
		_ = host.Write("ada", "r2/a", "2");
		host.Level.Record(running);

		ValueTask<UndoResult> run = host.Level.UndoAsync();
		await running.UndoStarted;

		// The capture reads the state from before the undo, or a half of it.
		UndoCaptureHandle<string[]> drag = host.Capture("drag", "grace", "r1/a");

		running.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);

		if (end == "commit")
		{
			host.Set("r1/a", "3");
			Assert.AreEqual(UndoCaptureOutcome.NoStep, drag.Commit());
		}
		else if (end == "commit unchanged")
			Assert.AreEqual(UndoCaptureOutcome.NoStep, drag.Commit(), "Nothing tells whether the state holds a half of the undo.");

		drag.Dispose();

		Assert.AreEqual("2", UndoTestHost.Show(host.Level.UndoSteps), "The step under the capture ends with it.");
		Assert.IsEmpty(host.Level.RedoSteps);
		Assert.IsTrue(host.Level.IsDirty);

		_ = await host.Level.UndoAsync();
		UndoResult last = await host.Level.UndoAsync();

		Assert.AreEqual("Nothing to undo after the undo of \"rename\".", last.Message);
	}

	[TestMethod]
	public async Task ACaptureThatBeginsAndEndsWhileAnEntryChangesItsPlace_LeavesNoStep()
	{
		UndoTestHost host = new();
		GatedUndoEntry running = new("rename") { Places = UndoPlaces.Of("r1/a") };
		host.Level.Record(running);

		ValueTask<UndoResult> run = host.Level.UndoAsync();
		await running.UndoStarted;

		using UndoCaptureHandle<string[]> drag = host.Capture("drag", "grace", "r1/a");
		host.Set("r1/a", "3");

		Assert.AreEqual(UndoCaptureOutcome.NoStep, drag.Commit(), "Both states of the capture can hold a half of the undo.");

		running.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);

		Assert.IsEmpty(host.Level.UndoSteps);
		Assert.IsEmpty(host.Level.RedoSteps);
	}

	// The history asks the entry for its redo once the entry is done, so the document is whole by then.
	[TestMethod]
	public async Task ACaptureAfterTheEntryOfARunEnded_IsRecorded()
	{
		UndoTestHost host = new();
		UndoCaptureOutcome outcome = default;

		host.Level.Record(
			new CallingUndoEntry(() =>
				host.InOwnFlow(() =>
				{
					using UndoCaptureHandle<string[]> drag = host.Capture("drag", "grace", "r1/a");
					host.Set("r1/a", "3");

					return outcome = drag.Commit();
				})
			)
		);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);

		Assert.AreEqual(UndoCaptureOutcome.Recorded, outcome);
		Assert.AreEqual("drag", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public async Task ACaptureBesideThePlaceOfARun_IsRecorded()
	{
		UndoTestHost host = new();
		GatedUndoEntry running = new("rename") { Places = UndoPlaces.Of("r1/a") };
		host.Level.Record(running);

		ValueTask<UndoResult> run = host.Level.UndoAsync();
		await running.UndoStarted;

		using UndoCaptureHandle<string[]> drag = host.Capture("drag", "grace", "r1/b");
		host.Set("r1/b", "3");

		Assert.AreEqual(UndoCaptureOutcome.Recorded, drag.Commit());

		running.ReleaseUndo();
		_ = await run;

		Assert.AreEqual("drag", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual("rename", UndoTestHost.Show(host.Level.RedoSteps));
	}

	// ---- A capture that ends without its change.

	[TestMethod]
	public void Commit_ThatThrows_EndsTheHistoryAtItsPlaces()
	{
		UndoTestHost host = new();
		bool isGone = false;

		_ = host.Write("ada", "r1/a", "1");
		_ = host.Write("ada", "r2/a", "2");
		host.Level.MarkSaved();

		UndoCaptureRequest<string[]> request = host.CreateRequest("drag", "ada", "r1/a");

		using UndoCaptureHandle<string[]> drag = host.Level.BeginCapture(
			request with { CaptureState = () => isGone ? throw new IOException("The view is gone.") : request.CaptureState() }
		);

		host.Set("r1/a", "3");
		isGone = true;

		_ = Assert.ThrowsExactly<IOException>(() => drag.Commit());

		Assert.AreEqual("2", UndoTestHost.Show(host.Level.UndoSteps), "The document holds a change that no step knows.");
		Assert.IsTrue(host.Level.IsDirty);
	}

	// The step over the capture leaves alone, and the capture stays in the document for good, over the step under it.
	[TestMethod]
	public void ACaptureUnderAStepThatAHistoryForgot_TakesTheStepUnderItAlong()
	{
		UndoTestHost host = new();

		using UndoCaptureHandle<string[]> wall = host.Capture("wall", "ada", "r1/a");
		using UndoCaptureHandle<string[]> room = host.Capture("room", "grace", "r1");

		_ = host.Write("linus", "r1/b", "1");
		host.Level.ClearOwnEntries();
		_ = host.Write("linus", "r2/a", "3");

		host.Set("r1/a", "2");
		Assert.AreEqual(UndoCaptureOutcome.Recorded, wall.Commit());

		host.Set("r1/a", "4");
		Assert.AreEqual(UndoCaptureOutcome.NoStep, room.Commit());
		Assert.AreEqual("3", UndoTestHost.Show(host.Level.UndoSteps));
	}

	// The inner capture read a state that holds a half of the outer change, which the host then took back.
	[TestMethod]
	public void Commit_OnAHistoryWithoutSteps_TellsThatThePlacesAreFree()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 0 });
		using UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");

		Assert.IsFalse(host.Level.TryBeginGroup("batch", UndoPlaces.Of("r1/a"), out _, out _));

		int changedCount = 0;
		host.Level.Changed += (_, _) => changedCount++;
		host.Set("r1/a", "1");

		Assert.AreEqual(UndoCaptureOutcome.NoStep, drag.Commit());
		Assert.AreEqual(1, changedCount);
		Assert.IsTrue(host.Level.IsDirty);
	}

	// ---- Merges.

	// A brush that goes from one room to the next has one key, and the entry of the first room cannot take back the second.
	[TestMethod]
	public async Task MergeKey_OverOtherPlaces_KeepsTheStepsApart()
	{
		UndoTestHost host = new();

		foreach (string place in (string[])["r1/a", "r2/a", "r2/a"])
		{
			using UndoCaptureHandle<string[]> stroke = host.Level.BeginCapture(host.CreateRequest(place, "ada", place) with { MergeKey = "stroke" });
			host.Set(place, "painted");
			_ = stroke.Commit();
			host.Set(place, "painted twice");
		}

		Assert.AreEqual("r2/a | r1/a", UndoTestHost.Show(host.Level.UndoSteps));

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("painted twice - -", host.Values);
	}

	// Only a change inside the capture is lost to the redo of the capture, which writes the last state at once.
	[TestMethod]
	[DataRow("before", true)]
	[DataRow("inside", false)]
	[DataRow("after", true)]
	public async Task AGroupWithACaptureAndAChangeAtOnePlace_HasARedo_UnlessTheChangeLiesInsideTheCapture(string moment, bool hasRedo)
	{
		UndoTestHost host = new();

		void Write(string now)
		{
			if (now == moment)
				_ = host.Write(null, "r1/a", now);
		}

		using (host.Tracker.BeginGroup("group"))
		{
			Write("before");

			UndoCaptureHandle<string[]> capture = host.Capture("capture", null, "r1/a");
			Write("inside");
			host.Set("r1/a", "captured");
			_ = capture.Commit();

			Write("after");
		}

		string end = host.Values;

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);
		Assert.AreEqual("- - -", host.Values);
		Assert.AreEqual(hasRedo, host.Level.CanRedo);

		if (hasRedo)
		{
			_ = await host.Level.RedoAsync();
			Assert.AreEqual(end, host.Values);
		}
	}

	[TestMethod]
	[DataRow(null, "r1/a", true)]
	[DataRow(null, null, true)]
	[DataRow("r1", "r1/a", true)]
	[DataRow("r1/a", "r1", false)]
	[DataRow("r1/a", null, false)]
	[DataRow("r1/a r1/b", "r1/b", true)]
	[DataRow("r1/a r1/b", "r1/a r2/a", false)]
	public void MergeKey_JoinsACaptureToOneThatCoversItsPlaces(string? older, string? newer, bool isJoined)
	{
		UndoTestHost host = new();

		foreach (string? place in new[] { older, newer })
		{
			UndoCaptureRequest<string[]> request = host.CreateRequest("stroke", "ada", place: null) with
			{
				MergeKey = "stroke",
				Places = place is null ? UndoPlaces.Everything : UndoPlaces.Of(place.Split(' ')),
			};

			using UndoCaptureHandle<string[]> stroke = host.Level.BeginCapture(request);

			host.Set("r1/a", $"{host["r1/a"]}x");
			Assert.AreEqual(UndoCaptureOutcome.Recorded, stroke.Commit());
		}

		Assert.HasCount(isJoined ? 1 : 2, host.Level.UndoSteps);
	}

	private sealed class Slider
	{
		public int Value { get; set; }

		public int Maximum { get; set; } = int.MaxValue;

		public UndoCaptureRequest<int> Request(string description)
		{
			return new()
			{
				Description = description,
				CaptureState = () => Value,
				ApplyState = state => Value = state,
			};
		}
	}

	private sealed class RoundingComparer : IEqualityComparer<int>
	{
		public bool Equals(int x, int y) => x / 10 == y / 10;
		public int GetHashCode(int obj) => obj / 10;
	}

	/// <summary>An entry that makes a call of the test when the history asks it for its redo.</summary>
	private sealed class CallingUndoEntry(Action call) : IUndoEntry
	{
		public string Description => "calling";

		public bool CanRedo
		{
			get
			{
				call();
				return true;
			}
		}

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
	}
}
