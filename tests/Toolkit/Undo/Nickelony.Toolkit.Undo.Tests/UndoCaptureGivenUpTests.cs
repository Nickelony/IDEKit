namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>What the history keeps when a capture ends without a commit, or with a state that equals the old one.</summary>
[TestClass]
public sealed class UndoCaptureGivenUpTests
{
	// ---- A change that was recorded inside.

	[TestMethod]
	[DataRow("ada", "ada", "r1/a", "2")]
	[DataRow("ada", "grace", "r1/a", "2")]
	[DataRow("grace", "ada", "r1", "2")]
	[DataRow(null, null, null, "")]
	[DataRow("ada", "grace", null, "")]
	public async Task Dispose_AfterAChangeInside_EndsTheHistoryThere(string? author, string? other, string? place, string left)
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

		Assert.AreEqual(left, UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual(left.Length > 0 ? "1 Barrier, 3 Barrier" : "1 Barrier, 2 Barrier, 3 Barrier", string.Join(", ", dropped.Order(StringComparer.Ordinal)));
		Assert.IsTrue(host.Level.IsDirty);

		while (host.Level.CanUndo)
			Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);

		Assert.AreEqual(left.Length > 0 ? "1 - -" : "1 - 2", host.Values, "No undo leads to the half of the drag.");
		Assert.AreEqual("Nothing to undo after \"drag\", which was given up.", (await host.Level.UndoAsync()).Message);
	}

	[TestMethod]
	public async Task Dispose_AfterAChangeOfAnOpenGroupInside_TakesItOutOfTheGroup()
	{
		UndoTestHost host = new();
		using UndoGroup batch = host.Open("batch", "grace");
		_ = host.Write("grace", "r2/a", "2", batch);

		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");
		host.Set("r1/a", "half");
		_ = host.Write("grace", "r1/a", "3", batch);
		host.Set("r1/a", "-");
		drag.Dispose();

		UndoResult reverted = await batch.RevertAsync();

		Assert.AreEqual(UndoOutcome.Incomplete, reverted.Outcome);
		StringAssert.Contains(reverted.Message, "because \"drag\" was given up after another change of the same place");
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
	public async Task GivingUp_WithoutAChangeInside_LosesNothing(string end)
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
	public void GivingUp_AfterAChangeAtAnotherPlace_LosesNothing(string end)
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
	public void Dispose_AfterACaptureInsideThatWasCommitted_EndsTheHistoryThere(string other)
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

		Assert.IsFalse(host.Level.CanUndo);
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
	public async Task NoUndoTakesAChangeInsideBack_SoItCountsWhenTheCaptureIsGivenUp()
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");
		UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");
		host.Set("r1/a", "half");

		using UndoGroup batch = host.Open("batch", "grace");
		_ = host.Write("grace", "r1/a", "3", batch);

		Assert.AreEqual(UndoOutcome.Refused, (await batch.RevertAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, (await host.Level.UndoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, (await host.Level.ForAuthor("grace").UndoAsync()).Outcome);
		Assert.AreEqual("3 - -", host.Values);

		host.Set("r1/a", "1");
		drag.Dispose();

		Assert.IsFalse(host.Level.CanUndo);
	}

	[TestMethod]
	[DataRow("dispose")]
	[DataRow("commit")]
	public async Task ACaptureInsideOneThatIsGivenUp_LeavesNoStep(string end)
	{
		UndoTestHost host = new();
		UndoCaptureHandle<string[]> outer = host.Capture("outer", "ada", "r1/a");
		host.Set("r1/a", "half");

		using UndoCaptureHandle<string[]> inner = host.Capture("inner", "grace", "r1/a");

		host.Set("r1/a", "-");

		if (end == "commit")
			Assert.AreEqual(UndoCaptureOutcome.Unchanged, outer.Commit());

		outer.Dispose();
		host.Set("r1/a", "2");

		Assert.AreEqual(UndoCaptureOutcome.NoStep, inner.Commit());
		Assert.IsFalse(host.Level.CanUndo);
		Assert.AreEqual("Nothing to undo after \"outer\", which was given up.", (await host.Level.UndoAsync()).Message);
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
		outer.Dispose();
		inner.EndUnchanged();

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
	public async Task ACaptureThatAnEntryBeginsAndGivesUp_BelongsToTheRunningStep(string end)
	{
		UndoTestHost host = new();
		_ = host.Write("ada", "r1/a", "1");
		host.Level.Record(UndoEntryFactory.Create("rename", BeginAndGiveUp, () => { }));

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);
		Assert.AreEqual("1", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.AreEqual("rename", UndoTestHost.Show(host.Level.RedoSteps));

		void BeginAndGiveUp()
		{
			using UndoCaptureHandle<string[]> drag = host.Capture("drag", "ada", "r1/a");

			if (end == "commit")
				Assert.AreEqual(UndoCaptureOutcome.Unchanged, drag.Commit());
			else if (end == "end unchanged")
				drag.EndUnchanged();
		}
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
