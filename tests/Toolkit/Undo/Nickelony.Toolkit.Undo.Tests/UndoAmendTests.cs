namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoAmendTests
{
	[TestMethod]
	public async Task TryAmendNewest_OfTheNewestEntry_AddsNoStepAndMovesTheHistoryPastItsSavedPoint()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry newest = new("newest");
		int raised = 0;

		history.Record(newest);
		history.Changed += (_, _) => raised++;

		Assert.IsTrue(history.TryAmendNewest(newest));

		Assert.AreSequenceEqual(["newest"], [.. history.UndoSteps.Select(step => step.Description)]);

		Assert.AreEqual(1, raised);
		Assert.IsTrue(history.IsDirty);

		_ = await history.UndoAsync();

		Assert.IsFalse(history.IsDirty, "The undo returned to the state before the entry, which was the saved one.");

		_ = await history.RedoAsync();

		Assert.IsTrue(history.IsDirty);
		Assert.IsFalse(history.CanRedo);
	}

	[TestMethod]
	public async Task TryAmendNewest_OfTheNewestChildOfTheNewestGroup_ExtendsTheGroup()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		RecordingUndoEntry first = new("first");
		RecordingUndoEntry last = new("last");

		using (tracker.BeginGroup("Paste"))
		{
			history.Record(first);
			history.Record(last);
		}

		Assert.IsFalse(history.TryAmendNewest(first), "Only the newest child holds the state that the change continued.");
		Assert.IsTrue(history.TryAmendNewest(last));

		Assert.AreSequenceEqual(["Paste"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.IsTrue(history.IsDirty);

		_ = await history.UndoAsync();

		Assert.IsFalse(history.IsDirty);
	}

	// Another author took back a change beside the entry, at a place that only the first entry of the group touched.
	[TestMethod]
	public async Task TryAmendNewest_OfAnEntryOfAGroup_KeepsTheRedoOfOthersBesideTheEntry()
	{
		UndoTestHost host = new();
		UndoGroup batch = host.Open("batch", "ada");

		_ = host.Write("ada", "r1", "wide", batch);
		IUndoEntry last = host.Write("ada", "r1/a", "last", batch);
		batch.Dispose();

		_ = host.Write("grace", "r1/b", "beside");
		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);

		Assert.IsTrue(host.Level.TryAmendNewest(last));
		Assert.AreEqual("beside", UndoTestHost.Show(host.Level.RedoSteps));

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.RedoAsync()).Outcome);
		Assert.AreEqual("beside | batch", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public void TryAmendNewest_OfTheNewestChildOfAnOpenGroup_AnswersTrueAndLeavesTheListsAlone()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		RecordingUndoEntry first = new("first");
		RecordingUndoEntry last = new("last");

		using (tracker.BeginGroup("Paste"))
		{
			history.Record(first);
			history.Record(last);

			Assert.IsTrue(history.TryAmendNewest(last));
			Assert.IsFalse(history.TryAmendNewest(first));
			Assert.IsFalse(history.CanUndo, "The open group is no step yet.");
		}

		Assert.AreSequenceEqual(["Paste"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task TryAmendNewest_WhileAnOpenGroupHoldsNothingOfTheHistory_ExtendsTheNewestStepAndTheGroupCommitsLater()
	{
		UndoTracker tracker = new();

		UndoHistory history = tracker.CreateHistory("document");
		UndoHistory other = tracker.CreateHistory("other");

		RecordingUndoEntry newest = new("newest");

		history.Record(newest);
		history.MarkSaved();
		history.Record(new RecordingUndoEntry("after the save"));

		RecordingUndoEntry continued = new("continued");

		history.Record(continued);

		using (tracker.BeginGroup("Elsewhere"))
		{
			other.Record(new RecordingUndoEntry("child"));
			Assert.IsTrue(history.TryAmendNewest(continued), "The open group holds no child for this history, so the committed step answers.");
		}

		Assert.AreSequenceEqual(["continued", "after the save", "newest"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Elsewhere"], [.. other.UndoSteps.Select(step => step.Description)]);

		_ = await history.UndoAsync();

		Assert.Contains("undo continued", continued.Log);
	}

	[TestMethod]
	public void TryAmendNewest_WhileAnOpenGroupHoldsNothingOfTheHistory_StillDeclinesAtTheSavedPoint()
	{
		UndoTracker tracker = new();

		UndoHistory history = tracker.CreateHistory("document");
		UndoHistory other = tracker.CreateHistory("other");

		RecordingUndoEntry newest = new("newest");

		history.Record(newest);
		history.MarkSaved();

		using (tracker.BeginGroup("Elsewhere"))
		{
			other.Record(new RecordingUndoEntry("child"));
			Assert.IsFalse(history.TryAmendNewest(newest));
		}
	}

	[TestMethod]
	public async Task TryAmendNewest_OfAnEntryOfAnExplicitGroup_AnswersTrueInAFlowThatDoesNotSeeTheGroup()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		RecordingUndoEntry first = new("first");
		RecordingUndoEntry last = new("last");

		using (UndoGroup group = tracker.BeginGroup("Paste"))
		{
			history.Record(first);
			history.Record(last);

			Assert.IsFalse(await AmendWithoutTheContextAsync(history, last, group: null), "The flow has no open group and finds no committed step.");
			Assert.IsTrue(await AmendWithoutTheContextAsync(history, last, group));
			Assert.IsFalse(await AmendWithoutTheContextAsync(history, first, group));
		}

		Assert.AreSequenceEqual(["Paste"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void TryAmendNewest_ForAGroupOfAnotherTracker_Throws()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry entry = new("entry");

		history.Record(entry);

		using UndoGroup foreign = new UndoTracker().BeginGroup("Foreign");

		_ = Assert.ThrowsExactly<ArgumentException>(() => history.TryAmendNewest(entry, foreign));
	}

	[TestMethod]
	public void TryAmendNewest_AfterTheExplicitGroupClosed_LooksAtTheNewestStep()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		RecordingUndoEntry only = new("only");
		UndoGroup group;

		using (group = tracker.BeginGroup("Paste"))
			history.Record(only);

		Assert.IsTrue(history.TryAmendNewest(only, group), "The closed group holds nothing and the committed group answers for its last child.");
	}

	[TestMethod]
	public void TryAmendNewest_OfAnEntryThatIsNotTheNewest_AnswersFalseAndChangesNothing()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry older = new("older");
		int raised = 0;

		history.Record(older);
		history.Record(new RecordingUndoEntry("newest"));

		history.Changed += (_, _) => raised++;

		Assert.IsFalse(history.TryAmendNewest(older));
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public async Task TryAmendNewest_WhileTheRedoListHoldsAnEntry_AnswersFalse()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry older = new("older");

		history.Record(older);
		history.Record(new RecordingUndoEntry("newest"));

		_ = await history.UndoAsync();

		Assert.IsFalse(history.TryAmendNewest(older));
	}

	[TestMethod]
	public void TryAmendNewest_OfASpanningEntry_AnswersFalse()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a");
		UndoHistory b = tracker.CreateHistory("b");

		RecordingUndoEntry spanning = new("rename");

		tracker.RecordSpanning(spanning, [a, b]);

		Assert.IsFalse(a.TryAmendNewest(spanning));
		Assert.IsFalse(b.TryAmendNewest(spanning));
	}

	// The entry stands for its places in both histories, so it is not the newest there when somebody changed one of them.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void TryAmendNewest_OfASpanningEntryOfAGroup_AsksEachOfItsHistories(bool isOverInTree)
	{
		UndoTestHost host = new();
		(UndoHistory named, UndoHistory other) = isOverInTree ? (host.Level, host.Tree) : (host.Tree, host.Level);
		UndoGroup batch = host.Open("batch", "ada");
		RecordingUndoEntry spanning = new("rename") { Author = "ada", Places = UndoPlaces.Of("r1/a") };

		host.Tracker.RecordSpanning(spanning, [host.Level, host.Tree], batch);
		Assert.IsTrue(named.TryAmendNewest(spanning, batch));

		_ = host.Write("grace", "r1/a", "over", history: other);
		Assert.IsFalse(named.TryAmendNewest(spanning, batch));

		batch.Dispose();
		Assert.AreEqual("over | batch", UndoTestHost.Show(other.UndoSteps), "Two steps, which can be undone one after the other.");
	}

	[TestMethod]
	public void TryAmendNewest_AtTheSavedPoint_AnswersFalseSoTheSavedStateStaysOneUndoAway()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry newest = new("newest");

		history.Record(newest);
		history.MarkSaved();

		Assert.IsFalse(history.TryAmendNewest(newest));
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public void TryAmendNewest_OnARemovedHistory_AnswersFalse()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		RecordingUndoEntry newest = new("newest");

		history.Record(newest);
		tracker.RemoveHistory("document");

		Assert.IsFalse(history.TryAmendNewest(newest));
	}

	[TestMethod]
	public async Task TryAmendNewest_WhileARunHoldsTheHistory_AnswersFalse()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		GatedUndoEntry gated = new("gated");

		history.Record(new RecordingUndoEntry("older"));
		history.Record(gated);

		Task<UndoResult> undo = history.UndoAsync().AsTask();

		await gated.UndoStarted;

		Assert.IsFalse(history.TryAmendNewest(gated));

		gated.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await undo).Outcome);
	}

	[TestMethod]
	public void TryAmendNewest_OnAHistoryWithNoDepth_AnswersFalse()
	{
		UndoHistory off = new UndoTracker().CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });

		RecordingUndoEntry entry = new("entry");

		off.Record(entry);

		Assert.IsFalse(off.TryAmendNewest(entry));
		Assert.IsFalse(off.CanUndo);
	}

	[TestMethod]
	public async Task TryAmendNewest_UnderARecordThatSpansTheHistoryAndARunningOne_AnswersFalse()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a");
		UndoHistory b = tracker.CreateHistory("b");

		GatedUndoEntry gated = new("gated");
		RecordingUndoEntry newest = new("newest");

		a.Record(gated);
		b.Record(newest);

		Task<UndoResult> undo = a.UndoAsync().AsTask();

		await gated.UndoStarted;

		tracker.RecordSpanning(new RecordingUndoEntry("rename"), [a, b]);

		Assert.IsFalse(b.TryAmendNewest(newest));

		gated.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await undo).Outcome);
		Assert.AreSequenceEqual(["rename", "newest"], [.. b.UndoSteps.Select(step => step.Description)]);
	}

	// The change of the step that left stays in the document, and an undo of the longer entry would take it back.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task TryAmendNewest_UnderAStepThatLeftAlone_AnswersFalse(bool isInGroup)
	{
		UndoTestHost host = new();
		UndoGroup? batch = isInGroup ? host.Open("batch", "ada") : null;

		IUndoEntry older = host.Write("ada", "r1/a", "older", batch);

		host.Level.Record(
			new RecordingUndoEntry("over")
			{
				Author = "grace",
				Places = UndoPlaces.Of("r1/a"),
				UndoReadiness = UndoReadiness.Obsolete("Its file is gone."),
			}
		);

		// The places of the group are free to a flow that is in it.
		using (batch?.Enter())
			Assert.AreEqual("Its file is gone.", (await host.Level.UndoAsync()).Message);

		Assert.DoesNotContain("over", host.Level.UndoSteps.Select(step => step.Description));
		Assert.IsFalse(host.Level.TryAmendNewest(older, batch));

		batch?.Dispose();
	}

	[TestMethod]
	public async Task TryAmendNewest_UnderAnUndoneStepThatLeftAlone_ExtendsTheEntry()
	{
		UndoTestHost host = new();
		IUndoEntry older = host.Write("ada", "r1/a", "older");

		host.Level.Record(
			new RecordingUndoEntry("over")
			{
				Author = "grace",
				Places = UndoPlaces.Of("r1/a"),
				RedoReadiness = UndoReadiness.Obsolete("Its file is gone."),
			}
		);

		_ = await host.Level.UndoAsync();
		_ = await host.Level.RedoAsync();

		Assert.IsFalse(host.Level.CanRedo);
		Assert.IsTrue(host.Level.TryAmendNewest(older), "The document does not hold the step that left.");
	}

	[TestMethod]
	public void TryAmendNewest_ForAnEntryThatIsNull_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new UndoTracker().CreateHistory("document").TryAmendNewest(null!));

	private static Task<bool> AmendWithoutTheContextAsync(UndoHistory history, IUndoEntry entry, UndoGroup? group)
	{
		Task<bool> amending;

		using (ExecutionContext.SuppressFlow())
			amending = Task.Run(() => history.TryAmendNewest(entry, group));

		return amending;
	}
}
