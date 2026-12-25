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

		Assert.IsTrue(history.TryAmendNewest(newest, static () => { }));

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

		Assert.IsFalse(history.TryAmendNewest(first, static () => { }), "Only the newest child holds the state that the change continued.");
		Assert.IsTrue(history.TryAmendNewest(last, static () => { }));

		Assert.AreSequenceEqual(["Paste"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.IsTrue(history.IsDirty);

		_ = await history.UndoAsync();

		Assert.IsFalse(history.IsDirty);
	}

	// The amendment is the last that holds the place then, so its end alone can tell an author who waits.
	[TestMethod]
	public void TryAmendNewest_OfAnEntryThatLeftItsOpenGroupMeanwhile_TellsThatThePlaceIsFree()
	{
		UndoTestHost host = new();
		UndoGroup open = host.Open("open", "ada");
		IUndoEntry entry = host.Write("ada", "r1/a", "change", open);

		bool isRefused = false;
		int raised = 0;

		_ = host.Level.TryAmendNewest(
			entry,
			() =>
			{
				host.Level.Clear();
				isRefused = !TryTake();
				host.Level.Changed += (_, _) => raised++;
			},
			open
		);

		Assert.IsTrue(isRefused, "The amendment holds the place until it ends.");
		Assert.AreEqual(1, raised);
		Assert.IsTrue(TryTake());

		open.Dispose();

		bool TryTake() => host.InOwnFlow(() => host.Level.TryBeginGroup("wait", UndoPlaces.Of("r1/a"), out _, out _, "bob"));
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

		Assert.IsTrue(host.Level.TryAmendNewest(last, static () => { }));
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

			Assert.IsTrue(history.TryAmendNewest(last, static () => { }));
			Assert.IsFalse(history.TryAmendNewest(first, static () => { }));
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
			Assert.IsTrue(history.TryAmendNewest(continued, static () => { }), "The open group holds no child for this history, so the committed step answers.");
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
			Assert.IsFalse(history.TryAmendNewest(newest, static () => { }));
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

		_ = Assert.ThrowsExactly<ArgumentException>(() => history.TryAmendNewest(entry, static () => { }, foreign));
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

		Assert.IsTrue(history.TryAmendNewest(only, static () => { }, group), "The closed group holds nothing and the committed group answers for its last child.");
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

		Assert.IsFalse(history.TryAmendNewest(older, static () => { }));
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

		Assert.IsFalse(history.TryAmendNewest(older, static () => { }));
	}

	[TestMethod]
	public void TryAmendNewest_OfASpanningEntry_AnswersFalse()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a");
		UndoHistory b = tracker.CreateHistory("b");

		RecordingUndoEntry spanning = new("rename");

		tracker.RecordSpanning(spanning, [a, b]);

		Assert.IsFalse(a.TryAmendNewest(spanning, static () => { }));
		Assert.IsFalse(b.TryAmendNewest(spanning, static () => { }));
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
		Assert.IsTrue(named.TryAmendNewest(spanning, static () => { }, batch));

		_ = host.Write("grace", "r1/a", "over", history: other);
		Assert.IsFalse(named.TryAmendNewest(spanning, static () => { }, batch));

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

		Assert.IsFalse(history.TryAmendNewest(newest, static () => { }));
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

		Assert.IsFalse(history.TryAmendNewest(newest, static () => { }));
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

		Assert.IsFalse(history.TryAmendNewest(gated, static () => { }));

		gated.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await undo).Outcome);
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

		Assert.IsFalse(b.TryAmendNewest(newest, static () => { }));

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
		UndoResult undo = batch is null ? await host.Level.UndoAsync() : await host.InFlowOf(batch, () => host.Level.UndoAsync());
		Assert.AreEqual("Its file is gone.", undo.Message);

		Assert.DoesNotContain("over", host.Level.UndoSteps.Select(step => step.Description));
		Assert.IsFalse(host.Level.TryAmendNewest(older, static () => { }, batch));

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
		Assert.IsTrue(host.Level.TryAmendNewest(older, static () => { }), "The document does not hold the step that left.");
	}

	[TestMethod]
	[DataRow("step")]
	[DataRow("child")]
	[DataRow("child of a group that ends")]
	public void TryAmendNewest_ShowsAndCountsTheEntryAsItIsAfterwards(string kind)
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 5 });
		RecordingUndoEntry move = new("Move 1 object") { Places = UndoPlaces.Of("r1/b"), EstimatedBytes = 1 };

		history.Record(new RecordingUndoEntry("old") { Places = UndoPlaces.Of("r1/a"), EstimatedBytes = 3 });
		UndoGroup? group = kind == "step" ? null : tracker.BeginGroup("Tidy up");
		history.Record(move);

		Assert.IsTrue(history.TryAmendNewest(move, Extend));
		group?.Dispose();

		Assert.AreEqual(kind == "step" ? "Move 2 objects" : "Tidy up", UndoTestHost.Show(history.UndoSteps));

		void Extend()
		{
			move.Description = "Move 2 objects";
			move.EstimatedBytes = 4;

			if (kind == "child of a group that ends")
				group?.Dispose();
		}
	}

	[TestMethod]
	public void TryAmendNewest_ThatDeclines_DoesNotExtendTheEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		RecordingUndoEntry typing = new("typing");
		int callCount = 0;

		history.Record(typing);
		history.MarkSaved();

		Assert.IsFalse(history.TryAmendNewest(typing, () => callCount++));
		Assert.AreEqual(0, callCount);
	}

	// The entry is half extended, so an undo between the two would restore neither state.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void TryAmendNewest_HoldsThePlacesWhileTheEntryIsExtended(bool isInGroup)
	{
		UndoTestHost host = new();
		UndoGroup? batch = isInGroup ? host.Open("batch", "ada") : null;
		IUndoEntry drag = host.Write("ada", "r1/a", "drag", batch);
		bool isFree = true;

		Assert.IsTrue(
			host.Level.TryAmendNewest(
				drag,
				() =>
				{
					Assert.AreEqual(isInGroup ? null : "drag", host.Level.NextUndo?.FindBlockingStep()?.Description);
					isFree = host.InOwnFlow(() => host.Level.TryBeginGroup("other", UndoPlaces.Of("r1/a"), out _, out _, "grace"));
				},
				batch
			)
		);

		batch?.Dispose();

		Assert.IsFalse(isFree);
		Assert.IsNull(host.Level.NextUndo?.FindBlockingStep());
	}

	// What reaches the group of a running entry belongs to that entry, as a record does.
	[TestMethod]
	public async Task TryAmendNewest_ForTheGroupThatARunningEntryOpened_AnswersFalseInAnyFlow()
	{
		UndoTestHost host = new();
		IUndoEntry typing = host.Write("ada", "r1/a", "typing");
		bool? isAmended = null;

		host.Tree.Record(
			new RecordingUndoEntry("move")
			{
				OnUndo = () =>
				{
					using UndoGroup group = host.Tracker.BeginGroup("replacement");
					isAmended = host.InOwnFlow(() => host.Level.TryAmendNewest(typing, static () => Assert.Fail("The entry was extended."), group));
				},
			}
		);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Tree.UndoAsync()).Outcome);
		Assert.IsFalse(isAmended);
	}

	[TestMethod]
	public async Task AStepThatIsUndoneWhileTheEntryIsExtended_KeepsItsRedo()
	{
		UndoTestHost host = new();

		_ = host.Write("ada", "r2/a", "before");
		_ = await host.Level.UndoAsync();
		IUndoEntry drag = host.Write("grace", "r1/a", "drag");
		Task<UndoResult>? undo = null;

		Assert.AreEqual("before", UndoTestHost.Show(host.Level.RedoSteps));

		void Extend()
		{
			_ = host.InOwnFlow(() => host.Write("grace", "r1/b", "beside"));
			undo = host.InOwnFlow(() => host.Level.UndoAsync().AsTask());
		}

		Assert.IsTrue(host.Level.TryAmendNewest(drag, Extend));
		Assert.IsNotNull(undo);
		Assert.AreEqual(UndoOutcome.Applied, (await undo).Outcome);
		Assert.AreEqual("beside | before", UndoTestHost.Show(host.Level.RedoSteps));
	}

	// The document holds the change by then, so the barrier came after it.
	[TestMethod]
	public void ABarrierWhileTheEntryIsExtended_TakesTheStep()
	{
		UndoTestHost host = new();
		IUndoEntry drag = host.Write("ada", "r1/a", "drag");

		Assert.IsTrue(host.Level.TryAmendNewest(drag, () => host.Level.RecordBarrier("Reload", UndoPlaces.Of("r1"))));
		Assert.IsEmpty(host.Level.UndoSteps);
		Assert.AreEqual("Reload", host.Level.BarrierDescription);
	}

	// The callback of the host works with the entry, which can hold a detached object that the disposal releases.
	[TestMethod]
	[DataRow("a barrier", false)]
	[DataRow("a barrier", true)]
	[DataRow("the group ends before a barrier", true)]
	[DataRow("the history is removed", false)]
	[DataRow("the history is removed", true)]
	public void AnEntryThatLeavesWhileItIsExtended_IsDisposedOnceAfterwards(string cause, bool isInGroup)
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		UndoGroup? batch = isInGroup ? tracker.BeginGroup("batch") : null;
		RecordingUndoEntry drag = new("drag");
		int disposeCount = -1;

		history.Record(drag);

		void Extend()
		{
			if (cause.StartsWith("the group ends", StringComparison.Ordinal))
				batch?.Dispose();

			if (cause.EndsWith("removed", StringComparison.Ordinal))
				tracker.RemoveHistory("level");
			else
				history.RecordBarrier("Reload");

			disposeCount = drag.DisposeCount;
		}

		Assert.IsTrue(history.TryAmendNewest(drag, Extend, batch));
		batch?.Dispose();

		Assert.AreEqual(0, disposeCount);
		Assert.AreEqual(1, drag.DisposeCount);
		Assert.IsEmpty(history.UndoSteps);
	}

	[TestMethod]
	public void TryAmendNewest_InsideAnotherAmendOfTheEntry_AnswersFalse()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		RecordingUndoEntry drag = new("drag");

		using UndoGroup batch = tracker.BeginGroup("batch");
		history.Record(drag);

		Assert.IsTrue(history.TryAmendNewest(drag, () => Assert.IsFalse(history.TryAmendNewest(drag, static () => { }, batch)), batch));
	}

	[TestMethod]
	public async Task AnExtensionThatThrows_ReachesTheCaller_AndLeavesTheStepUsable()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		RecordingUndoEntry typing = new("typing");

		history.Record(typing);

		_ = Assert.ThrowsExactly<InvalidOperationException>(() => history.TryAmendNewest(typing, static () => throw new InvalidOperationException("full")));
		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome);
	}

	[TestMethod]
	public void TryAmendNewest_ForAnArgumentThatIsNull_Throws()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		_ = Assert.ThrowsExactly<ArgumentNullException>(() => history.TryAmendNewest(null!, static () => { }));
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => history.TryAmendNewest(new RecordingUndoEntry("entry"), null!));
	}

	[TestMethod]
	public void TryAmendNewest_ExtendsTheStepOfTheEntryThatItNames_NotThatOfANewerOneElsewhere()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		RecordingUndoEntry entry = new("move") { Places = UndoPlaces.Of("r1") };

		history.Record(entry);
		history.Record(new RecordingUndoEntry("paint") { Places = UndoPlaces.Of("r2") });

		Assert.IsTrue(history.TryAmendNewest(entry, () => entry.Description = "move twice"));
		Assert.AreSequenceEqual(["move twice", "paint"], history.UndoSteps.Select(step => step.Description).Order());
	}

	// The file then holds the document from before the extension, or the half of it, and the call that extends writes on.
	[TestMethod]
	public void ASaveWhileTheEntryIsExtended_LosesTheSavedPoint()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		RecordingUndoEntry entry = new("move") { Places = UndoPlaces.Of("r1") };

		history.Record(entry);
		Assert.IsTrue(history.TryAmendNewest(entry, history.MarkSaved));

		Assert.IsTrue(history.IsDirty);

		history.MarkSaved();
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public void ASaveOfAnotherHistoryWhileTheEntryIsExtended_KeepsItsSavedPoint()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		UndoHistory other = tracker.CreateHistory("other");
		RecordingUndoEntry entry = new("move");

		history.Record(entry);
		other.Record(new RecordingUndoEntry("paint"));

		Assert.IsTrue(history.TryAmendNewest(entry, other.MarkSaved));
		Assert.IsFalse(other.IsDirty);
	}

	private static Task<bool> AmendWithoutTheContextAsync(UndoHistory history, IUndoEntry entry, UndoGroup? group)
	{
		Task<bool> amending;

		using (ExecutionContext.SuppressFlow())
			amending = Task.Run(() => history.TryAmendNewest(entry, static () => { }, group));

		return amending;
	}
}
