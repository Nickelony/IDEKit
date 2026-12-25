namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>Covers the save that is on its way: what it holds, and when its state is the saved one.</summary>
[TestClass]
public sealed class UndoSaveTests
{
	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	private UndoSaveHandle Begin(string? author = null)
	{
		Assert.IsTrue(Level.TryBeginSave("save", out UndoSaveHandle? save, out UndoStep? holder, author));
		Assert.IsNull(holder);

		return save;
	}

	[TestMethod]
	public async Task ASaveThatWasCompleted_IsTheSavedPoint()
	{
		_ = _host.Write("ada", "r1/a", "1");
		int changedCount = 0;

		using (UndoSaveHandle save = Begin())
		{
			save.EndReading();
			Assert.IsTrue(Level.IsDirty, "The file is not written yet.");

			Level.Changed += (_, _) => changedCount++;

			save.Complete();
			Assert.IsFalse(Level.IsDirty);
		}

		Assert.IsFalse(Level.IsDirty);
		Assert.AreEqual(1, changedCount);

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		Assert.IsTrue(Level.IsDirty);

		_ = await Level.RedoAsync(TestContext.CancellationToken);
		Assert.IsFalse(Level.IsDirty);
	}

	// The entry has done a part of its change, and a flow that it started goes on with the run in its context.
	[TestMethod]
	[DataRow("undo", false)]
	[DataRow("undo", true)]
	[DataRow("redo", false)]
	[DataRow("redo", true)]
	[DataRow("revert", false)]
	[DataRow("revert", true)]
	public async Task ASaveFromInsideARun_IsKeptOutByThatRun_UntilItEnds(string call, bool isInAFlowOfTheEntry)
	{
		List<string?> holders = [];
		ExecutionContext? flow = null;

		UndoGroup? group = call == "revert" ? _host.Tracker.BeginGroup("Build", "ada") : null;
		_ = _host.Write("ada", "r1/a", "1", onUndo: AskInAFlow, onRedo: AskInAFlow);

		if (call == "redo")
			_ = await Level.UndoAsync(TestContext.CancellationToken);

		holders.Clear();

		_ = call switch
		{
			"undo" => await Level.UndoAsync(TestContext.CancellationToken),
			"redo" => await Level.RedoAsync(TestContext.CancellationToken),
			_ => await group!.RevertAsync(TestContext.CancellationToken),
		};

		Assert.AreSequenceEqual([call == "revert" ? "Build" : "1"], holders);

		ExecutionContext.Run(flow!, _ => Ask(), state: null);
		Assert.IsNull(holders[^1], "The run is over.");

		void AskInAFlow()
		{
			flow = ExecutionContext.Capture();

			if (isInAFlowOfTheEntry)
				Task.Run(Ask).GetAwaiter().GetResult();
			else
				Ask();
		}

		void Ask()
		{
			if (Level.TryBeginSave("save", out UndoSaveHandle? save, out UndoStep? holder))
				save.Dispose();

			holders.Add(holder?.Description);
		}
	}

	[TestMethod]
	public void ASaveOfASavedDocument_SaysWhenTheDoubtBegins_AndWhenItEnds()
	{
		List<bool> told = [];
		Level.Changed += (_, _) => told.Add(Level.IsDirty);

		using (UndoSaveHandle save = Begin())
			save.Complete();

		Assert.AreSequenceEqual([true, false], told);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AnException_OfAnyKind_LeavesTheHistoryDirty(bool isWriting)
	{
		_ = _host.Write("ada", "r1/a", "1");

		_ = Assert.ThrowsExactly<UnauthorizedAccessException>(() =>
		{
			using UndoSaveHandle save = Begin();

			if (isWriting)
				save.EndReading();

			throw new UnauthorizedAccessException("The file is read-only.");
		});

		Assert.IsTrue(Level.IsDirty);

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		Assert.IsTrue(Level.IsDirty, "The file can hold a part of the change.");

		Begin().Complete();
		Assert.IsFalse(Level.IsDirty, "The next save begins and ends the doubt.");
	}

	[TestMethod]
	public void ASaveThatNeverEndedItsReading_IsExactWhenItIsCompleted()
	{
		_ = _host.Write("ada", "r1/a", "1");

		using (UndoSaveHandle save = Begin())
			save.Complete();

		Assert.IsFalse(Level.IsDirty);
		Assert.IsNull(_host.InOwnFlow(FindHolder));
	}

	[TestMethod]
	public async Task ASave_KeepsOthersOutWhileTheDocumentIsRead_AndNotWhileTheFileIsWritten()
	{
		_ = _host.Write("ada", "r1/a", "1");
		using UndoSaveHandle save = Begin("ada");

		Assert.AreEqual("save", _host.InOwnFlow(FindHolder));
		Assert.AreEqual(UndoOutcome.Refused, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);

		save.EndReading();
		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);

		save.Complete();
		Assert.IsTrue(Level.IsDirty, "The file holds the step that was undone since.");

		_ = await Level.RedoAsync(TestContext.CancellationToken);
		Assert.IsFalse(Level.IsDirty);
	}

	[TestMethod]
	public void ASave_IsKeptOutByAChangeInProgress_AndNotByTheGroupAroundIt()
	{
		UndoGroup other = _host.Open("other", "grace");
		_ = _host.Write("grace", "r1/a", "1", other);

		Assert.IsFalse(Level.TryBeginSave("save", out _, out UndoStep? holder));
		Assert.AreEqual("other", holder.Description);
		Assert.IsTrue(Level.IsDirty);

		other.Dispose();

		using (_host.Tracker.BeginGroup("own", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "2");

			using UndoSaveHandle save = Begin("ada");
			save.Complete();
		}

		Assert.IsFalse(Level.IsDirty);
	}

	// The flow stands still in the groups around the save, whoever they belong to, so nothing of them is halfway.
	[TestMethod]
	[DataRow("ada")]
	[DataRow("linus")]
	[DataRow(null)]
	public void ASave_IsNotKeptOutByTheGroupOfAnotherAuthorAroundIt(string? author)
	{
		using (_host.Tracker.BeginGroup("command", "ada"))
		{
			_ = _host.Write("ada", "r1/a", "1");

			using (_host.Tracker.BeginGroup("work", "linus"))
			{
				_ = _host.Write("linus", "r1/b", "2");

				using UndoSaveHandle save = Begin(author);
				save.Complete();
			}

			Assert.IsFalse(Level.IsDirty);
			_ = _host.Write("ada", "r1/a", "3");
		}

		Assert.IsTrue(Level.IsDirty, "The group went on after the save.");
	}

	[TestMethod]
	[DataRow("record")]
	[DataRow("group")]
	[DataRow("amend")]
	[DataRow("barrier")]
	[DataRow("capture")]
	public void AChangeWhileTheDocumentIsRead_LosesTheSavedPoint(string kind)
	{
		IUndoEntry typing = _host.Write("ada", "r1/a", "1");
		UndoGroup group = _host.Open("group", "grace");

		if (kind != "group")
			group.Dispose();

		using (UndoSaveHandle save = _host.InFlowOf(group, () => Begin()))
		{
			switch (kind)
			{
				case "record":
					_ = _host.Write("ada", "r1/a", "2");
					break;

				case "group":
					_ = _host.Write("grace", "r1/a", "2", group);
					break;

				case "amend":
					Assert.IsTrue(Level.TryAmendNewest(typing, static () => { }));
					break;

				case "barrier":
					Level.RecordBarrier("a reload", UndoPlaces.Of("r2"));
					break;

				default:
					_ = _host.Capture("drag", "ada", "r1/a");
					break;
			}

			save.EndReading();
			save.Complete();
		}

		Assert.IsTrue(Level.IsDirty);
		Level.Clear();
		Assert.IsTrue(Level.IsDirty, "No undo and no loss of a step leads back to what the file holds.");
	}

	// The change went on in the documents of both histories, whichever of them the call names.
	[TestMethod]
	[DataRow(false, false)]
	[DataRow(false, true)]
	[DataRow(true, false)]
	[DataRow(true, true)]
	public void AnAmendOfAnEntryOfTwoHistories_WhileOneDocumentIsRead_LosesItsSavedPoint(bool isTreeSaved, bool isTreeNamed)
	{
		UndoHistory saved = isTreeSaved ? _host.Tree : Level;

		using UndoGroup group = _host.Tracker.BeginGroup("rename");
		RecordingUndoEntry rename = new("rename");

		_host.Tracker.RecordSpanning(rename, [Level, _host.Tree]);

		Assert.IsTrue(saved.TryBeginSave("save", out UndoSaveHandle? save, out _));

		using (save)
		{
			Assert.IsTrue((isTreeNamed ? _host.Tree : Level).TryAmendNewest(rename, static () => { }));

			save.EndReading();
			save.Complete();
		}

		Assert.IsTrue(saved.IsDirty);
	}

	// The save can have read what the drag put back since.
	[TestMethod]
	public void ACaptureThatWasPutBackWhileTheDocumentIsRead_LosesTheSavedPoint()
	{
		_ = _host.Write("ada", "r1/a", "1");

		using (UndoSaveHandle save = Begin())
		{
			using (_host.Capture("drag", "ada", "r1/a"))
			{
				_host.Set("r1/a", "half");
				_host.Set("r1/a", "1");
			}

			save.EndReading();
			save.Complete();
		}

		Assert.HasCount(1, Level.UndoSteps);
		Assert.IsTrue(Level.IsDirty);
	}

	[TestMethod]
	public void ASecondSave_IsKeptOutUntilTheFirstOneEnded_AndMarkSavedMeanwhileSaysNothing()
	{
		_ = _host.Write("ada", "r1/a", "1");

		UndoSaveHandle first = Begin("ada");
		first.EndReading();

		Assert.IsFalse(Level.TryBeginSave("save again", out _, out UndoStep? holder));
		Assert.AreEqual("save", holder.Description);
		Assert.IsTrue(holder.IsInProgress);
		Assert.AreSequenceEqual(["ada"], holder.Authors);

		_ = _host.Write("ada", "r1/a", "2");
		Level.MarkSaved();
		first.Complete();

		Assert.IsTrue(Level.IsDirty, "Nobody knows which of the two states the file holds.");

		UndoSaveHandle second = Begin();
		first.Dispose();
		second.Complete();

		Assert.IsFalse(Level.IsDirty, "A save that ended says nothing about the next one.");
	}

	private string? FindHolder()
	{
		if (!Level.TryBeginGroup("probe", UndoPlaces.Of("r1/a"), out UndoGroup? probe, out UndoStep? holder, "probe"))
			return holder.Description;

		probe.Dispose();
		return null;
	}

	// The step ends at the save, whether the file then has a point that a history can return to or not.
	[TestMethod]
	[DataRow("a save", false)]
	[DataRow("a save that the host forgets", true)]
	[DataRow("a save before one that failed", true)]
	[DataRow("a save before a barrier elsewhere", true)]
	[DataRow("a save that failed", true)]
	[DataRow("a save in the middle of a change", true)]
	public void ASave_EndsTheNewestStep_WhateverBecomesOfTheSavedPoint(string kind, bool isLost)
	{
		IUndoEntry before = _host.Write("ada", "r1/a", "1", key: "typing");

		using (UndoCaptureHandle<string[]>? drag = kind == "a save in the middle of a change" ? _host.Capture("drag", "grace", "r1/b") : null)
		{
			if (kind == "a save that failed")
				Begin().Dispose();
			else
				Level.MarkSaved();

			drag?.EndUnchanged();
		}

		if (kind == "a save that the host forgets")
			Level.MarkUnsaved();
		else if (kind == "a save before one that failed")
			Begin().Dispose();
		else if (kind == "a save before a barrier elsewhere")
			Level.RecordBarrier("a reload", UndoPlaces.Of("r2"));

		Assert.AreEqual(isLost, Level.IsDirty);
		Assert.IsFalse(Level.TryAmendNewest(before, static () => { }));

		IUndoEntry since = _host.Write("ada", "r1/a", "2", key: "typing");
		_ = _host.Write("ada", "r1/a", "3", key: "typing");

		Assert.AreEqual("2 | 1", UndoTestHost.Show(Level.UndoSteps), "What was typed since the save is one step.");
		Assert.IsTrue(Level.TryAmendNewest(since, static () => { }));
	}

	[TestMethod]
	public void ADocumentWithoutAFile_KeepsTheTypingOneStep()
	{
		Level.MarkUnsaved();

		IUndoEntry typing = _host.Write("ada", "r1/a", "1", key: "typing");
		_ = _host.Write("ada", "r1/a", "2", key: "typing");

		Assert.AreEqual("1", UndoTestHost.Show(Level.UndoSteps));
		Assert.IsTrue(Level.TryAmendNewest(typing, static () => { }));
	}
}
