namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>What the history keeps when a capture ends without a commit, or with a state that equals the old one.</summary>
[TestClass]
public sealed class UndoCaptureEndTests
{
	// ---- No commit.

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task Dispose_AfterAnExceptionOfTheChange_LeavesAStepThatTakesItBack(bool isInGroup)
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");
		host.Level.MarkSaved();

		_ = Assert.ThrowsExactly<IOException>(() =>
		{
			using UndoGroup? group = isInGroup ? host.Tracker.BeginGroup("drag", "ada") : null;
			using UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");

			host.Set("r1/a", "half");
			throw new IOException("The view is gone.");
		});

		Assert.IsTrue(host.Level.IsDirty, "The level holds a change that the file does not.");
		Assert.AreEqual("drag | 1", UndoTestHost.Show(host.Level.UndoSteps));

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("1 - -", host.Values);
		Assert.IsFalse(host.Level.IsDirty);

		_ = await host.Level.RedoAsync();
		Assert.AreEqual("half - -", host.Values);
	}

	[TestMethod]
	public void Dispose_WhoseStateThrows_EndsTheHistoryAtItsPlaces_AndReportsTheFault()
	{
		List<Exception> faults = [];
		UndoHistory history = new UndoTracker(reportFault: faults.Add).CreateHistory("level");
		history.Record(new RecordingUndoEntry("before"));

		int readCount = 0;

		UndoCaptureRequest<int> request = new()
		{
			Description = "drag",
			CaptureState = () => readCount++ == 0 ? 1 : throw new IOException("The view is gone."),
			ApplyState = _ => { },
		};

		_ = Assert.ThrowsExactly<InvalidOperationException>(() =>
		{
			using UndoCaptureHandle<int> drag = history.BeginCapture(request);
			throw new InvalidOperationException("The change failed.");
		});

		Assert.IsInstanceOfType<IOException>(faults.Single());
		Assert.IsFalse(history.CanUndo);
		Assert.AreEqual("\"drag\", which could not be recorded", history.BarrierDescription);
		Assert.IsTrue(history.IsDirty);
		Assert.IsTrue(history.TryBeginGroup("next", UndoPlaces.Everything, out _, out _));
	}

	// The step that runs takes the change back as a whole, so nothing is lost with the state.
	[TestMethod]
	public async Task Dispose_WhoseStateThrows_InsideAnUndo_LeavesTheHistoryAsItIs()
	{
		List<Exception> faults = [];
		UndoHistory history = new UndoTracker(reportFault: faults.Add).CreateHistory("level");

		history.Record(new RecordingUndoEntry("before"));
		history.Record(UndoEntryFactory.Create("work", Work, () => { }));

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome);

		Assert.IsInstanceOfType<IOException>(faults.Single());
		Assert.AreEqual("before", UndoTestHost.Show(history.UndoSteps));
		Assert.AreEqual("work", UndoTestHost.Show(history.RedoSteps));
		Assert.IsNull(history.BarrierDescription);

		void Work()
		{
			int readCount = 0;

			using UndoCaptureHandle<int> drag = history.BeginCapture(new UndoCaptureRequest<int>
			{
				Description = "drag",
				CaptureState = () => readCount++ == 0 ? 1 : throw new IOException("The view is gone."),
				ApplyState = _ => { },
			});
		}
	}

	// ---- Something that ended over it.

	[TestMethod]
	[DataRow("clear", "\"drag\", which could not be recorded")]
	[DataRow("barrier", "purge")]
	public async Task Commit_OverALoss_EndsTheHistoryThere_AndSaysSo(string loss, string text)
	{
		UndoTestHost host = new();
		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");

		if (loss == "clear")
			host.Level.Clear();
		else
			host.Level.RecordBarrier("purge", UndoPlaces.Of("r1"));

		_ = host.Write("grace", "r1/a", "1");
		List<UndoDropKind?> drops = [];
		host.Level.StepChanged += (_, args) => drops.Add(args.DropKind);

		Assert.AreEqual(UndoCaptureOutcome.NoStep, drag.Commit());
		Assert.AreSequenceEqual([UndoDropKind.Barrier], drops);
		Assert.AreEqual($"Nothing to undo after {text}.", (await host.Level.UndoAsync()).Message);
	}

	[TestMethod]
	public void ACaptureThatBeganBetweenTwoChangesOfAGroup_LeavesNoStepWhenTheGroupIsLost()
	{
		UndoTestHost host = new();
		UndoGroup batch = host.Open("batch", "grace");
		_ = host.Write("grace", "r2/a", "1", batch);

		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");
		_ = host.Write("grace", "r1/a", "2", batch);
		batch.Dispose();

		host.Level.RecordBarrier("purge", UndoPlaces.Of("r2"));
		host.Set("r1/a", "3");

		Assert.AreEqual(UndoCaptureOutcome.NoStep, drag.Commit(), "Nothing takes the change of the group back any more.");
		Assert.IsFalse(host.Level.CanUndo);
	}

	[TestMethod]
	public async Task ACaptureThatBeganAfterTheChangeOfItsPlace_IsAStep_WhateverTheGroupChangedLater()
	{
		UndoTestHost host = new();
		UndoGroup batch = host.Open("batch", "grace");
		_ = host.Write("grace", "r1/a", "1", batch);

		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");
		_ = host.Write("grace", "r2/a", "2", batch);
		batch.Dispose();

		host.Level.RecordBarrier("purge", UndoPlaces.Of("r2"));
		host.Set("r1/a", "3");

		Assert.AreEqual(UndoCaptureOutcome.Recorded, drag.Commit());

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("1 - 2", host.Values);
	}

	// ---- A change that was recorded inside.

	[TestMethod]
	[DataRow("ada", "ada", "r1/a")]
	[DataRow("ada", "grace", "r1/a")]
	[DataRow("grace", "ada", "r1")]
	[DataRow(null, null, null)]
	[DataRow("ada", "grace", null)]
	public async Task Dispose_OfAnEqualState_AfterAChangeInside_IsOneStepWithIt(string? author, string? other, string? place)
	{
		UndoTestHost host = new();
		_ = host.Write(author, "r1/a", "1");
		_ = host.Write(author, "r2/a", "2");
		host.Level.MarkSaved();

		UndoCaptureHandle<string[]> drag = host.Capture("drag", author, place);
		host.Set("r1/a", "half");
		_ = host.Write(other, "r1/a", "3");
		host.Set("r1/a", "1");

		List<string> dropped = CollectDropped(host.Level);
		drag.Dispose();

		Assert.AreEqual("drag, 3 | 2 | 1", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.IsEmpty(dropped);
		Assert.IsTrue(host.Level.IsDirty);

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("1 - 2", host.Values, "No undo leads to the half of the drag.");
		Assert.IsFalse(host.Level.CanRedo);

		_ = await host.Level.UndoAsync();
		_ = await host.Level.UndoAsync();
		Assert.AreEqual("- - -", host.Values);
	}

	[TestMethod]
	public async Task Dispose_AfterAChangeOfAnOpenGroupInside_IsOneStepWithTheGroup()
	{
		UndoTestHost host = new();
		UndoGroup batch = host.Open("batch", "grace");
		_ = host.Write("grace", "r2/a", "2", batch);

		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");
		host.Set("r1/a", "half");
		_ = host.Write("grace", "r1/a", "3", batch);
		host.Set("r1/a", "-");
		drag.Dispose();

		Assert.AreEqual(UndoOutcome.Refused, (await batch.RevertAsync()).Outcome, "The drag lies over the group.");
		Assert.HasCount(1, host.Level.UndoSteps);

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("- - -", host.Values);
	}

	[TestMethod]
	public async Task Commit_OfAnEqualState_AfterAChangeInside_IsOneStepWithIt()
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");

		using UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");
		host.Set("r1/a", "half");
		_ = host.Write("grace", "r1/a", "3");
		host.Set("r1/a", "1");

		Assert.AreEqual(UndoCaptureOutcome.Recorded, drag.Commit(), "The equal states do not show the half that the other change was built on.");
		Assert.HasCount(2, host.Level.UndoSteps);

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("1 - -", host.Values);
		Assert.AreEqual("1", UndoTestHost.Show(host.Level.UndoSteps));
	}

	// ---- Nothing to lose.

	[TestMethod]
	[DataRow("ada", "ada", "r1/a")]
	[DataRow("ada", "grace", "r1/a")]
	[DataRow(null, null, null)]
	public async Task EndUnchanged_AfterAChangeInside_LosesNothing(string? author, string? other, string? place)
	{
		UndoTestHost host = new();
		_ = host.Write(author, "r1/a", "1");

		using (UndoCaptureHandle<string[]> focus = host.Capture("focus", author, place))
		{
			_ = host.Write(other, "r1/a", "3");
			focus.EndUnchanged();
		}

		Assert.AreEqual("3 | 1", UndoTestHost.Show(host.Level.UndoSteps));

		_ = await host.Level.UndoAsync();
		_ = await host.Level.UndoAsync();
		Assert.AreEqual("- - -", host.Values);

		_ = await host.Level.RedoAsync();
		_ = await host.Level.RedoAsync();
		Assert.AreEqual("3 - -", host.Values);
	}

	[TestMethod]
	public async Task EndUnchanged_AfterAnUndoOfAnotherFlow_LosesNothing()
	{
		UndoTestHost host = new();
		GatedUndoEntry running = new("rename") { Places = UndoPlaces.Of("r1/a") };

		_ = host.Write("ada", "r1/a", "1");
		host.Level.Record(running);

		ValueTask<UndoResult> run = host.Level.UndoAsync();
		await running.UndoStarted;

		UndoCaptureHandle<string[]> during = host.Capture("focus", "grace", "r1/a");
		UndoCaptureHandle<string[]> after = host.Capture("focus", "grace", "r1/a");
		during.EndUnchanged();

		running.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		after.EndUnchanged();

		Assert.AreEqual("1", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual("rename", UndoTestHost.Show(host.Level.RedoSteps));
	}

	[TestMethod]
	public void EndUnchanged_EndsTheCapture()
	{
		UndoTestHost host = new();
		UndoCaptureHandle<string[]> focus = host.Capture("focus", "ada", "r1/a");
		focus.EndUnchanged();

		Assert.IsTrue(host.Level.TryBeginCapture(host.CreateRequest("drag", "grace", "r1/a"), out UndoCaptureHandle<string[]>? drag, out _));

		_ = Assert.ThrowsExactly<InvalidOperationException>(focus.EndUnchanged);
		_ = Assert.ThrowsExactly<InvalidOperationException>(() => focus.Commit());
		focus.Dispose();

		drag.Dispose();
		_ = Assert.ThrowsExactly<InvalidOperationException>(drag.EndUnchanged);
	}

	[TestMethod]
	[DataRow("dispose")]
	[DataRow("commit")]
	public async Task AnEqualState_WithoutAChangeInside_LosesNothing(string end)
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");
		_ = host.Write("grace", "r1/a", "3");
		_ = await host.Level.UndoAsync();
		host.Level.MarkSaved();

		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");
		host.Set("r1/a", "half");
		host.Set("r1/a", "1");

		if (end == "commit")
			Assert.AreEqual(UndoCaptureOutcome.Unchanged, drag.Commit());

		drag.Dispose();

		Assert.AreEqual("1", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual("3", UndoTestHost.Show(host.Level.RedoSteps));
		Assert.IsFalse(host.Level.IsDirty);
	}

	[TestMethod]
	[DataRow("dispose")]
	[DataRow("commit")]
	public void AnEqualState_AfterAChangeAtAnotherPlace_LosesNothing(string end)
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");
		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");

		_ = host.Write("ada", "r1/b", "2");
		_ = host.Write("grace", "r2/a", "3");

		using (UndoGroup batch = host.Open("batch", "grace"))
		{
			_ = host.Write("grace", "r1/a", "4", batch, host.Tree);
			host.Set("r1/a", "1");

			if (end == "commit")
				Assert.AreEqual(UndoCaptureOutcome.Unchanged, drag.Commit());

			drag.Dispose();
		}

		Assert.AreEqual("3 | 2 | 1", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual("batch", UndoTestHost.Show(host.Tree.UndoSteps));
	}

	// ---- Captures inside each other.

	[TestMethod]
	[DataRow("ada")]
	[DataRow("grace")]
	public async Task Dispose_AfterACaptureInsideThatWasCommitted_IsOneStepWithIt(string other)
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");
		UndoCaptureHandle<string[]> outer = host.Capture("outer", "ada", "r1/a");
		host.Set("r1/a", "half");

		using (UndoCaptureHandle<string[]> inner = host.Capture("inner", other, "r1/a"))
		{
			host.Set("r1/a", "3");
			Assert.AreEqual(UndoCaptureOutcome.Recorded, inner.Commit());
		}

		host.Set("r1/a", "1");
		outer.Dispose();

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("1 - -", host.Values, "No undo leads to the half of the outer capture.");
		Assert.AreEqual("1", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	[DataRow("ada")]
	[DataRow("grace")]
	public async Task Dispose_AfterAChangeInsideThatWasTakenBack_LosesNothing(string other)
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");
		UndoCaptureHandle<string[]> outer = host.Capture("outer", "ada", "r1/a");
		host.Set("r1/a", "half");

		using (host.Capture("inner", other, "r1/a"))
		{
			host.Set("r1/a", "3");
			host.Set("r1/a", "half");
		}

		host.Set("r1/a", "1");
		outer.Dispose();

		Assert.AreEqual("1", UndoTestHost.Show(host.Level.UndoSteps));

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("- - -", host.Values);
	}

	[TestMethod]
	public async Task NoUndoTakesAChangeInsideBack_SoItCountsWhenTheCaptureEnds()
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");
		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");
		host.Set("r1/a", "half");

		UndoGroup batch = host.Open("batch", "grace");
		_ = host.Write("grace", "r1/a", "3", batch);

		Assert.AreEqual(UndoOutcome.Refused, (await batch.RevertAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, (await host.Level.UndoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, (await host.Level.ForAuthor("grace").UndoAsync()).Outcome);
		Assert.AreEqual("3 - -", host.Values);

		host.Set("r1/a", "1");
		drag.Dispose();

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("1 - -", host.Values);
	}

	[TestMethod]
	[DataRow("dispose")]
	[DataRow("commit")]
	public async Task ACaptureInsideOneThatWasPutBack_IsOneStepWithIt(string end)
	{
		UndoTestHost host = new();
		UndoCaptureHandle<string[]> outer = host.Capture("outer", "ada", "r1/a");
		host.Set("r1/a", "half");

		using UndoCaptureHandle<string[]> inner = host.Capture("inner", "grace", "r1/a");

		host.Set("r1/a", "-");

		if (end == "commit")
			Assert.AreEqual(UndoCaptureOutcome.Recorded, outer.Commit(), "The inner capture began with the half of the outer one.");

		outer.Dispose();
		host.Set("r1/a", "2");

		Assert.AreEqual(UndoCaptureOutcome.Recorded, inner.Commit());
		Assert.HasCount(1, host.Level.UndoSteps);

		_ = await host.Level.UndoAsync();
		Assert.AreEqual("- - -", host.Values);
		Assert.IsFalse(host.Level.CanUndo);
	}

	// The later one can hold the half, and nobody knows it yet when the drag ends.
	[TestMethod]
	public async Task ACaptureThatWasPutBackWhileAnotherOneReads_LeavesNoStepThatLeadsToItsHalf()
	{
		UndoTestHost host = new();
		UndoCaptureRequest<string[]> request = host.CreateRequest("paint", "grace", "r1/a");

		using SemaphoreSlim hasArrived = new(0);
		using SemaphoreSlim mayGoOn = new(0);

		string[] ReadSlowly()
		{
			Pause();
			string[] state = request.CaptureState();
			Pause();

			return state;
		}

		void Pause()
		{
			_ = hasArrived.Release();
			Assert.IsTrue(mayGoOn.Wait(TimeSpan.FromSeconds(10)));
		}

		Task<UndoCaptureHandle<string[]>> begin = Task.Run(() => host.Level.BeginCapture(request with { CaptureState = ReadSlowly }));
		await hasArrived.WaitAsync();

		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");
		host.Set("r1/a", "half");

		_ = mayGoOn.Release();
		await hasArrived.WaitAsync();

		host.Set("r1/a", "-");
		Assert.AreEqual(UndoCaptureOutcome.Recorded, drag.Commit());

		_ = mayGoOn.Release();
		UndoCaptureHandle<string[]> paint = await begin;

		// The end of this one reads once more, and nothing waits for that.
		_ = mayGoOn.Release(2);
		host.Set("r1/a", "2");

		Assert.AreEqual(UndoCaptureOutcome.NoStep, paint.Commit());
		Assert.IsFalse(host.Level.CanUndo);
	}

	// Each of the two sees its own state again, although the document is not the one from before both.
	[TestMethod]
	[DataRow("r1/a", 1)]
	[DataRow("r1/b", 0)]
	public async Task ACaptureThatIsPutBackWhileTheEndOfAnotherOneIsRead_CountsInIt(string place, int steps)
	{
		UndoTestHost host = new();
		UndoCaptureRequest<string[]> request = host.CreateRequest("outer", "ada", "r1/a");
		Action afterRead = () => { };

		string[] Read()
		{
			string[] state = request.CaptureState();
			afterRead();

			return state;
		}

		UndoCaptureHandle<string[]> outer = host.Level.BeginCapture(request with { CaptureState = Read });
		host.Set("r1/a", "half");

		UndoCaptureHandle<string[]> inner = host.Capture("inner", "grace", place);
		string old = host[place];

		host.Set(place, "changed");
		host.Set("r1/a", "-");

		// A thread of its own, because a task that is waited for can run on the thread that waits.
		afterRead = () =>
		{
			Thread thread = new(() =>
			{
				host.Set(place, old);
				_ = inner.Commit();
			});

			thread.Start();
			thread.Join();
		};

		_ = outer.Commit();
		afterRead = () => { };

		Assert.HasCount(steps, host.Level.UndoSteps);
		Assert.AreEqual(host.Values != host.File, host.Level.IsDirty, "A close of the document asks before it drops a change.");

		if (steps > 0)
			_ = await host.Level.UndoAsync();

		Assert.AreEqual("- - -", host.Values);
	}

	[TestMethod]
	public void EndUnchanged_OfTheOuterOrTheInnerCapture_LeavesTheOtherOneItsStep()
	{
		UndoTestHost host = new();
		UndoCaptureHandle<string[]> outer = host.Capture("outer", "ada", "r1/a");
		UndoCaptureHandle<string[]> inner = host.Capture("inner", "grace", "r1/a");
		outer.EndUnchanged();
		host.Set("r1/a", "2");
		Assert.AreEqual(UndoCaptureOutcome.Recorded, inner.Commit());

		outer = host.Capture("outer", "ada", "r1/a");
		inner = host.Capture("inner", "grace", "r1/a");
		inner.EndUnchanged();
		outer.Dispose();

		Assert.AreEqual("inner", UndoTestHost.Show(host.Level.UndoSteps));
	}

	// ---- A run in another flow.

	[TestMethod]
	public async Task Dispose_WhileAnEntryChangesThePlace_EndsTheHistoryThere()
	{
		UndoTestHost host = new();
		GatedUndoEntry running = new("rename") { Places = UndoPlaces.Of("r1/a") };

		_ = host.Write("ada", "r1/a", "1");
		_ = host.Write("ada", "r2/a", "2");
		host.Level.Record(running);

		ValueTask<UndoResult> run = host.Level.UndoAsync();
		await running.UndoStarted;
		host.Capture("drag", "grace", "r1/a").Dispose();
		running.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.AreEqual("2", UndoTestHost.Show(host.Level.UndoSteps), "Nothing tells whether the state that was put back holds a half of the undo.");
		Assert.IsEmpty(host.Level.RedoSteps);
	}

	[TestMethod]
	[DataRow("dispose")]
	[DataRow("commit")]
	[DataRow("end unchanged")]
	public async Task ACaptureThatAnEntryBeginsAndEnds_BelongsToTheRunningStep(string end)
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");
		host.Level.Record(UndoEntryFactory.Create("rename", BeginAndEnd, () => { }));

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);
		Assert.AreEqual("1", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual("rename", UndoTestHost.Show(host.Level.RedoSteps));

		void BeginAndEnd()
		{
			using UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");

			if (end == "commit")
				Assert.AreEqual(UndoCaptureOutcome.Unchanged, drag.Commit());
			else if (end == "end unchanged")
				drag.EndUnchanged();
		}
	}

	// The run took back or did again a part of what the capture holds, and nothing tells which part.
	// What reaches the group of a running entry belongs to that entry, whichever flow brings it.
	[TestMethod]
	public async Task ACaptureForTheGroupThatAnEntryOpened_LosesNothing_WhenItsStateCannotBeRead()
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "typed");

		host.Tree.Record(
			new RecordingUndoEntry("move")
			{
				OnUndo = () =>
				{
					using UndoGroup group = host.Tracker.BeginGroup("replacement");

					_ = host.InOwnFlow(() =>
					{
						bool canRead = true;
						UndoCaptureRequest<string[]> request = host.CreateRequest("drag", "ada", "r1/a");

						using (
							host.Level.BeginCapture(
								request with
								{
									Group = group,
									CaptureState = () => canRead ? request.CaptureState() : throw new IOException("The level cannot be read."),
								}
							)
						)
							canRead = false;

						return true;
					});
				},
			}
		);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Tree.UndoAsync()).Outcome);
		Assert.AreEqual("typed", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public async Task ACaptureThatAnEntryBegins_LeavesNoStep_WhenItEndsAfterTheRun()
	{
		UndoTestHost host = new();
		UndoCaptureHandle<string[]>? drag = null;

		_ = host.Write("ada", "r1/a", "1", onUndo: () => drag = host.Capture("drag", "ada", "r2/a"));
		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);

		host.Set("r2/a", "2");

		Assert.IsNotNull(drag);
		Assert.AreEqual(UndoCaptureOutcome.NoStep, drag.Commit());
		Assert.IsEmpty(host.Level.UndoSteps);
	}

	private static List<string> CollectDropped(UndoHistory history)
	{
		List<string> dropped = [];

		history.StepChanged += (_, args) =>
		{
			if (args.Kind == UndoStepChangeKind.Dropped)
				dropped.Add($"{args.Step.Description} {args.DropKind}");
		};

		return dropped;
	}
}
