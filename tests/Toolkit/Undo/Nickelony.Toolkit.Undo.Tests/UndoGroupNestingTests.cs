namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers groups that open while another group is open in the same flow: what joins, and how long each of them holds its
/// places.
/// </summary>
[TestClass]
public sealed class UndoGroupNestingTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	/// <summary>Takes a place in the flow of the test.</summary>
	private UndoGroup Take(string place, string? author, string description = "work")
	{
		Assert.IsTrue(Level.TryBeginGroup(description, UndoPlaces.Of(place), out UndoGroup? group, out UndoStep? holder, author));
		Assert.IsNull(holder);

		return group;
	}

	/// <summary>Finds who holds a place, as another author sees it.</summary>
	private string? FindHolder(string place) => _host.InOwnFlow(() =>
	{
		if (!Level.TryBeginGroup("probe", UndoPlaces.Of(place), out UndoGroup? probe, out UndoStep? holder, "probe"))
			return holder.Description;

		probe.Dispose();
		return null;
	});

	[TestMethod]
	public async Task TheWorkOfAnotherAuthor_ThatACommandStarted_HoldsItsPlacesAfterTheCommandEnded()
	{
		_ = _host.Write("ada", "r1/a", "1");

		TaskCompletionSource hasBegun = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource mayGoOn = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<UndoResult> work;

		using (_host.Tracker.BeginGroup("ask linus", "ada"))
		{
			work = Task.Run(WorkAsync, TestContext.CancellationToken);
			await hasBegun.Task.WaitAsync(s_timeout, TestContext.CancellationToken);
		}

		UndoResult undo = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome, "The place is taken.");
		Assert.AreEqual("light", undo.BlockingStep?.Description);

		mayGoOn.SetResult();
		UndoResult revert = await work.WaitAsync(s_timeout, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, revert.Outcome);
		Assert.AreEqual("1 - -", _host.Values);
		Assert.AreEqual("1", UndoTestHost.Show(Level.UndoSteps));

		async Task<UndoResult> WorkAsync()
		{
			using UndoGroup group = Take("r1", "linus", "light");

			Assert.IsFalse(group.IsNested);
			Assert.AreEqual("linus", group.Author);

			hasBegun.SetResult();
			await mayGoOn.Task;

			_ = _host.Write("linus", "r1/a", "2");
			return await group.RevertAsync(TestContext.CancellationToken);
		}
	}

	[TestMethod]
	public void AGroupOfAnotherAuthor_IsAStepOfItsOwn_AndTheOuterGroupGoesOnAfterIt()
	{
		using (_host.Tracker.BeginGroup("outer", "ada"))
		{
			_ = _host.Write(null, "r1/a", "1");

			using (_host.Tracker.BeginGroup("inner", "linus"))
				_ = _host.Write(null, "r2/a", "2");

			_ = _host.Write(null, "r1/b", "3");
			Assert.AreEqual("inner", UndoTestHost.Show(Level.UndoSteps));
		}

		Assert.AreEqual("outer | inner", UndoTestHost.Show(Level.UndoSteps));
		Assert.AreSequenceEqual(["ada", "linus"], [.. Level.UndoSteps.Select(step => step.Authors.Single())]);
	}

	[TestMethod]
	[DataRow("ada", null, true, "ada")]
	[DataRow("ada", "ada", true, "ada")]
	[DataRow(null, null, true, null)]
	[DataRow("ada", "linus", false, "linus")]
	[DataRow(null, "linus", false, "linus")]
	public void ANestedCall_JoinsUnlessItNamesAnotherAuthor(string? outerAuthor, string? innerAuthor, bool joins, string? expectedAuthor)
	{
		using UndoGroup outer = _host.Tracker.BeginGroup("outer", outerAuthor);
		using UndoGroup inner = _host.Tracker.BeginGroup("inner", innerAuthor);
		using UndoGroup taken = Take("r1", innerAuthor, "taken");

		Assert.AreEqual(joins, inner.IsNested);
		Assert.AreEqual(expectedAuthor, inner.Author);
		Assert.AreEqual(joins ? "outer" : "inner", inner.Description);

		Assert.IsTrue(taken.IsNested);
		Assert.AreEqual(expectedAuthor, taken.Author);
	}

	[TestMethod]
	public void APlaceOfTheOuterGroup_IsFreeToANestedCallOfTheSameAuthor_AndTakenForAnotherOne()
	{
		using UndoGroup outer = Take("r1", "ada", "outer");
		using UndoGroup inner = Take("r1/a", author: null, "inner");

		Assert.IsFalse(Level.TryBeginGroup("other", UndoPlaces.Of("r1/a"), out _, out UndoStep? holder, "linus"));
		Assert.AreEqual("outer", holder.Description);
	}

	[TestMethod]
	public void AGroupInsideTheOneOfAnotherAuthor_FindsThePlacesOfThatAuthorTaken()
	{
		using UndoGroup outer = Take("r1", "ada", "outer");
		using UndoGroup inner = _host.Tracker.BeginGroup("inner", "linus");

		Assert.IsFalse(Level.TryBeginGroup("more", UndoPlaces.Of("r1/a"), out _, out UndoStep? holder));
		Assert.AreEqual("outer", holder.Description);
	}

	// Whose work a nested group is says its author, so a group of somebody else in between takes nothing from the flow.
	[TestMethod]
	public async Task APlaceOfTheOuterGroup_IsFreeToTheSameAuthor_AlsoInsideAGroupOfAnotherOne()
	{
		using UndoGroup outer = Take("r1", "ada", "outer");
		using UndoGroup between = _host.Tracker.BeginGroup("between", "linus");

		using (UndoGroup inner = Take("r1/a", "ada", "inner"))
		{
			Assert.IsFalse(inner.IsNested, "It is a step beside the one of linus, which the outer group goes on around.");
			_ = _host.Write("ada", "r1/a", "1", inner);
		}

		Task<UndoGroup> waiting = Level.BeginGroupAsync("waited", UndoPlaces.Of("r1/a"), "ada", TestContext.CancellationToken);
		using UndoGroup waited = await waiting.WaitAsync(s_timeout, TestContext.CancellationToken);

		Assert.AreEqual("waited", waited.Description);
	}

	// The flow stands still in the groups around the revert, which takes back only what its own group did.
	[TestMethod]
	[DataRow("ada")]
	[DataRow("grace")]
	public async Task ARevert_IsNotKeptOutByTheGroupsAroundIt(string author)
	{
		using UndoGroup outer = Take("r1", "ada", "outer");
		using UndoGroup between = _host.Tracker.BeginGroup("between", "linus");
		using UndoGroup inner = _host.Tracker.BeginGroup("inner", author);

		_ = _host.Write(author, "r1/a", "1");
		UndoResult revert = await inner.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, revert.Outcome, $"In the way: {revert.BlockingStep?.Description}");
		Assert.AreEqual("- - -", _host.Values);
	}

	[TestMethod]
	public async Task ARevert_IsKeptOutByAGroupAroundIt_ThatChangedThePlaceSince()
	{
		using UndoGroup outer = _host.Tracker.BeginGroup("outer", "ada");
		using UndoGroup between = _host.Tracker.BeginGroup("between", "linus");
		using UndoGroup inner = _host.Tracker.BeginGroup("inner", "grace");

		_ = _host.Write("grace", "r1/a", "1");
		_ = _host.Write("ada", "r1/a", "2", outer);

		UndoResult revert = await inner.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, revert.Outcome);
		Assert.AreEqual("outer", revert.BlockingStep?.Description);
		Assert.AreEqual("2 - -", _host.Values);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task APlaceOfANestedGroup_StaysTakenUntilItsOwnEnd_WhateverBecomesOfTheOuterOne(bool isReverted)
	{
		UndoGroup outer = _host.Tracker.BeginGroup("outer", "ada");
		_ = _host.Write("ada", "r2/a", "1");

		UndoGroup inner = Take("r1", "ada", "inner");

		if (isReverted)
			Assert.AreEqual(UndoOutcome.Applied, (await outer.RevertAsync(TestContext.CancellationToken)).Outcome);
		else
			outer.Dispose();

		Assert.AreEqual("inner", FindHolder("r1/a"));
		Assert.IsNull(FindHolder("r2"));

		_ = _host.Write("ada", "r1/a", "2");
		Assert.AreEqual(isReverted ? string.Empty : "outer", UndoTestHost.Show(Level.UndoSteps), "The nested group collects now.");

		inner.Dispose();

		Assert.IsNull(FindHolder("r1/a"));
		Assert.AreEqual(isReverted ? "inner" : "inner | outer", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public void APlaceOfANestedGroup_IsFreeAfterItsEnd_UnlessTheOuterOneChangedIt()
	{
		using UndoGroup outer = _host.Tracker.BeginGroup("outer", "ada");

		using (Take("r1", "ada"))
			_ = _host.Write("ada", "r1/a", "1");

		Assert.AreEqual("outer", FindHolder("r1/a"));
		Assert.IsNull(FindHolder("r1/b"));
	}

	[TestMethod]
	public async Task NestedGroupsOfFlowsBesideEachOther_DoNotTakeTheSamePlace()
	{
		using UndoGroup outer = _host.Tracker.BeginGroup("outer", "ada");

		TaskCompletionSource<UndoGroup> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource mayEnd = new(TaskCreationOptions.RunContinuationsAsynchronously);

		Task beside = Task.Run(async () =>
		{
			using UndoGroup group = Take("r1", "ada", "first");
			first.SetResult(group);

			await mayEnd.Task;
		}, TestContext.CancellationToken);

		_ = await first.Task.WaitAsync(s_timeout, TestContext.CancellationToken);

		Assert.IsFalse(Level.TryBeginGroup("second", UndoPlaces.Of("r1/a"), out _, out UndoStep? holder, "ada"));
		Assert.AreEqual("first", holder.Description);

		mayEnd.SetResult();
		await beside.WaitAsync(s_timeout, TestContext.CancellationToken);
	}

	// Which group the capture goes to does not change whose places the flow holds itself.
	[TestMethod]
	public void ACaptureForANamedGroup_IsFreeToUseThePlacesOfTheNestedGroupAroundIt()
	{
		using UndoGroup outer = _host.Tracker.BeginGroup("outer", "ada");
		using UndoGroup inner = Take("r1/a", "ada", "inner");

		UndoCaptureRequest<string[]> request = _host.CreateRequest("drag", "ada", "r1/a") with { Group = outer };

		Assert.IsTrue(Level.TryBeginCapture(request, out UndoCaptureHandle<string[]>? capture, out _));
		capture.EndUnchanged();
	}

	[TestMethod]
	public void ACaptureForANamedGroup_IsFreeToUseThePlacesOfThatGroup_InAFlowOutsideIt()
	{
		UndoGroup batch = _host.Open("batch", "ada");
		_ = _host.Write("ada", "r1/a", "1", batch);

		using UndoGroup nested = _host.InOwnFlow(() =>
		{
			using IDisposable entered = batch.Enter();
			return _host.Tracker.BeginGroup("nested", "ada");
		});

		Assert.IsFalse(Level.TryBeginCapture(_host.CreateRequest("drag", "ada", "r1/a"), out _, out UndoStep? holder));
		Assert.AreEqual("batch", holder.Description);

		foreach (UndoGroup named in (UndoGroup[])[batch, nested])
		{
			UndoCaptureRequest<string[]> request = _host.CreateRequest("drag", "ada", "r1/a") with { Group = named };

			Assert.IsTrue(Level.TryBeginCapture(request, out UndoCaptureHandle<string[]>? capture, out _), named.Description);
			capture.EndUnchanged();
		}

		batch.Dispose();
	}

	[TestMethod]
	public void ACaptureForANamedGroup_IsKeptOutByANestedGroupOfAFlowBeside_AndByAGroupOfAnotherAuthor()
	{
		using UndoGroup outer = _host.Tracker.BeginGroup("outer", "ada");

		using UndoGroup beside = _host.InOwnFlow(() =>
		{
			using IDisposable entered = outer.Enter();
			return Take("r1", "ada", "beside");
		});

		using UndoGroup other = Take("r2", "linus", "other");

		Assert.IsFalse(Level.TryBeginCapture(_host.CreateRequest("drag", "ada", "r1/a") with { Group = outer }, out _, out UndoStep? holder));
		Assert.AreEqual("beside", holder.Description);

		Assert.IsFalse(Level.TryBeginCapture(_host.CreateRequest("drag", "ada", "r2/a") with { Group = outer }, out _, out holder));
		Assert.AreEqual("other", holder.Description);
	}

	[TestMethod]
	public void ANestedGroup_ThatOutlivesTwoOuterOnes_CollectsForTheOutermostOneThatIsOpen()
	{
		UndoGroup outer = _host.Tracker.BeginGroup("outer", "ada");
		UndoGroup middle = _host.Tracker.BeginGroup("middle", "ada");
		UndoGroup inner = _host.Tracker.BeginGroup("inner", "ada");

		_ = _host.Write("ada", "r1/a", "1", inner);
		outer.Dispose();

		Assert.AreEqual("middle", inner.Description);
		_ = _host.Write("ada", "r1/b", "2", inner);
		middle.Dispose();

		_ = _host.Write("ada", "r2/a", "3");
		inner.Dispose();

		_ = _host.Write("ada", "r2/a", "4", inner);

		Assert.AreEqual("4 | inner | middle | outer", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public async Task APlaceThatAnotherRunChanges_IsTakenForACallInsideARun()
	{
		GatedUndoEntry other = new("other") { Places = UndoPlaces.Of("r1") };
		UndoStep? holder = null;

		_host.Tree.Record(other);
		Level.Record(UndoEntryFactory.Create("step", undo: Ask, redo: () => { }));

		Task<UndoResult> run = _host.Tree.UndoAsync(TestContext.CancellationToken).AsTask();
		await other.UndoStarted.WaitAsync(s_timeout, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("other", holder?.Description);

		other.ReleaseUndo();
		_ = await run.WaitAsync(s_timeout, TestContext.CancellationToken);

		void Ask() => _ = _host.Tree.TryBeginGroup("work", UndoPlaces.Of("r1/a"), out _, out holder);
	}

	[TestMethod]
	public async Task AGroupThatARunOpens_DoesNotJoinTheGroupAroundTheRun()
	{
		Level.Record(UndoEntryFactory.Create("step", undo: Change, redo: () => { }, UndoPlaces.Of("r1"), "ada"));

		using (_host.Tracker.BeginGroup("outer", "ada"))
			Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);

		Assert.IsEmpty(Level.UndoSteps, "What the entry changed belongs to the undo.");

		void Change()
		{
			using UndoGroup group = _host.Tracker.BeginGroup("change", "ada");

			// Work that does not know the run names the group that it was given.
			_ = _host.InOwnFlow(() => _host.Write("ada", "r1/a", "1", group));
		}
	}

	[TestMethod]
	public async Task APlaceThatIsTakenInsideARun_IsAskedForAndHeld_AlsoAfterTheRunEnded()
	{
		UndoGroup other = _host.Open("other", "grace");
		_ = _host.Write("grace", "r2/a", "0", other);

		UndoGroup? group = null;
		UndoCaptureHandle<string[]>? capture = null;
		List<string> refused = [];

		Level.Record(UndoEntryFactory.Create(
			"step",
			undo: () =>
			{
				Assert.IsTrue(Level.TryBeginGroup("work", UndoPlaces.Of("r1/a"), out group, out _, "linus"));
				Assert.IsTrue(Level.TryBeginCapture(_host.CreateRequest("drag", "linus", "r1/b"), out capture, out _));

				if (!Level.TryBeginGroup("work", UndoPlaces.Of("r2"), out _, out UndoStep? holder, "linus"))
					refused.Add(holder.Description);

				if (!Level.TryBeginCapture(_host.CreateRequest("drag", "linus", "r2/a"), out _, out holder))
					refused.Add(holder.Description);
			},
			redo: () => { },
			UndoPlaces.Of("r1"),
			"ada"
		));

		Assert.AreEqual(UndoOutcome.Applied, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreSequenceEqual(["other", "other"], refused);

		Assert.AreEqual("work", FindHolder("r1/a"));
		Assert.AreEqual("drag", FindHolder("r1/b"));

		_ = _host.Write("linus", "r1/a", "1", group);
		Assert.IsNotNull(group);

		group.Dispose();
		capture?.EndUnchanged();

		Assert.AreEqual("work", UndoTestHost.Show(Level.UndoSteps), "The run ended before the change, so the change is no part of it.");
		Assert.IsNull(FindHolder("r1"));
	}

	[TestMethod]
	public void AHandle_LeavesTheFlowInAGroupThatItEnteredLater_AndMeansNothingToAFlowThatNeverCameFromIt()
	{
		UndoGroup outer = _host.Open("outer", "ada");

		UndoGroup inner = _host.InOwnFlow(() =>
		{
			using (outer.Enter())
				return _host.Tracker.BeginGroup("inner", "ada");
		});

		IDisposable ofOuter = outer.Enter();
		IDisposable ofInner = inner.Enter();

		_ = _host.InOwnFlow(() =>
		{
			using UndoGroup other = _host.Tracker.BeginGroup("other");
			ofInner.Dispose();

			return _host.Write(null, "r2/a", "in other");
		});

		Assert.AreEqual("other", UndoTestHost.Show(Level.UndoSteps));

		ofOuter.Dispose();
		_ = _host.Write(null, "r1/a", "in inner");
		Assert.HasCount(1, Level.UndoSteps);

		ofInner.Dispose();
		_ = _host.Write(null, "r1/b", "own");
		Assert.AreEqual("own | other", UndoTestHost.Show(Level.UndoSteps));

		inner.Dispose();
		outer.Dispose();
	}
}
