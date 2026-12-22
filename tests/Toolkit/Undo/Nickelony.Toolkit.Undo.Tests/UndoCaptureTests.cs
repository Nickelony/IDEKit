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
	public void Dispose_WithoutCommit_RecordsNothing()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Slider slider = new() { Value = 1 };

		using (history.BeginCapture(slider.Request("Move")))
			slider.Value = 2;

		Assert.IsFalse(history.CanUndo);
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
			_ = capture.Commit();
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

	[TestMethod]
	public void Commit_WithAGroupOfAnotherTracker_ThrowsAndFinishesTheCapture()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		using UndoGroup foreign = new UndoTracker().BeginGroup("Step");
		Slider slider = new() { Value = 1 };

		using UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Move") with { Group = foreign });

		slider.Value = 2;

		Assert.ThrowsExactly<ArgumentException>(() => capture.Commit());
		Assert.ThrowsExactly<InvalidOperationException>(() => capture.Commit());

		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public void Commit_WithAGroupOfAnotherTrackerAndAnUnchangedState_DoesNotThrow()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		using UndoGroup foreign = new UndoTracker().BeginGroup("Step");
		Slider slider = new() { Value = 1 };

		using UndoCaptureHandle<int> capture = history.BeginCapture(slider.Request("Move") with { Group = foreign });

		Assert.AreEqual(UndoCaptureOutcome.Unchanged, capture.Commit());
		Assert.IsFalse(history.CanUndo);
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
}
