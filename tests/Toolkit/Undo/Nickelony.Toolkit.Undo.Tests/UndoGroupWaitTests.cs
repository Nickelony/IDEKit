namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>Covers the group that waits for its places, and the flow that enters a group which it did not open.</summary>
[TestClass]
public sealed class UndoGroupWaitTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	/// <summary>Waits for a place in a flow of its own, writes there, and ends the group.</summary>
	private Task WriteAsync(string author, string place, string value, Task? mayEnd = null) => _host.InOwnFlow(async () =>
	{
		using UndoGroup group = await Level.BeginGroupAsync($"group {value}", UndoPlaces.Of(place), author, TestContext.CancellationToken);

		_ = _host.Write(null, place, value);
		await (mayEnd ?? Task.CompletedTask);
	});

	private bool IsFree(string place) => _host.InOwnFlow(() =>
	{
		if (!Level.TryBeginGroup("probe", UndoPlaces.Of(place), out UndoGroup? probe, out _, "probe"))
			return false;

		probe.Dispose();
		return true;
	});

	[TestMethod]
	public async Task AGroupWhosePlacesAreFree_OpensAtOnce_AndCollectsWhatTheFlowRecords()
	{
		Task<UndoGroup> opening = Level.BeginGroupAsync("work", UndoPlaces.Of("r1"), "ada", TestContext.CancellationToken);
		Assert.IsTrue(opening.IsCompletedSuccessfully);

		using (UndoGroup group = await opening)
		{
			_ = _host.Write(null, "r1/a", "1");
			Assert.IsFalse(IsFree("r1/b"));
		}

		Assert.AreEqual("work", UndoTestHost.Show(Level.UndoSteps));
		Assert.AreSequenceEqual(["ada"], Level.UndoSteps[0].Authors);
	}

	[TestMethod]
	public async Task TheOneWhoWaited_GoesOnOutsideTheLockOfTheTracker()
	{
		UndoGroup holder = _host.Open("holder", "grace");
		_ = _host.Write("grace", "r1/a", "0", holder);

		Task<bool> isUnderTheLock = _host.InOwnFlow(() => Level.BeginGroupAsync("work", UndoPlaces.Of("r1"), "ada", TestContext.CancellationToken).ContinueWith(
			_ => Monitor.IsEntered(Level.Tracker.Gate),
			TestContext.CancellationToken,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default
		));

		holder.Dispose();

		Assert.IsFalse(await isUnderTheLock.WaitAsync(s_timeout, TestContext.CancellationToken), "Its code would hold up every other author.");
	}

	[TestMethod]
	public async Task ThoseWhoWaitForAPlace_GetItInTheirOrder_BeforeOneWhoAsksOnceItIsFree()
	{
		TaskCompletionSource firstMayEnd = new(TaskCreationOptions.RunContinuationsAsynchronously);
		UndoGroup holder = _host.Open("holder", "grace");
		_ = _host.Write("grace", "r1/a", "0", holder);

		Task first = WriteAsync("ada", "r1/a", "1", firstMayEnd.Task);
		Task second = WriteAsync("linus", "r1", "2");
		Task elsewhere = WriteAsync("linus", "r2/a", "3");

		await elsewhere.WaitAsync(s_timeout, TestContext.CancellationToken);
		Assert.AreEqual("0 - 3", _host.Values);

		holder.Dispose();
		Assert.IsFalse(IsFree("r1/a"), "The place went to the one who waited for it.");

		firstMayEnd.SetResult();
		await Task.WhenAll(first, second).WaitAsync(s_timeout, TestContext.CancellationToken);

		Assert.AreEqual("group 2 | group 1 | group 3 | holder", UndoTestHost.Show(Level.UndoSteps));
		Assert.IsTrue(IsFree("r1"));
	}

	[TestMethod]
	public async Task AGroupThatWaits_TakesAllOfItsPlacesAtOnce_AndNoneBefore()
	{
		UndoGroup holder = _host.Open("holder", "grace");
		_ = _host.Write("grace", "r1/a", "0", holder);

		Task waiting = _host.InOwnFlow(async () =>
		{
			using UndoGroup group = await Level.BeginGroupAsync("work", UndoPlaces.Of("r1/a", "r2/a"), "ada", TestContext.CancellationToken);
			Assert.IsFalse(IsFree("r2/a"));
		});

		Assert.IsTrue(IsFree("r2/a"));
		Assert.IsFalse(waiting.IsCompleted);

		holder.Dispose();
		await waiting.WaitAsync(s_timeout, TestContext.CancellationToken);
	}

	[TestMethod]
	public async Task AGroupThatWaits_OpensWhenTheRunEnds_AndWhenAChangeLeftTheGroupThatHeldThePlace()
	{
		GatedUndoEntry slow = new("slow") { Places = UndoPlaces.Of("r1") };
		Level.Record(slow);

		Task<UndoResult> undo = _host.InOwnFlow(() => Level.UndoAsync(TestContext.CancellationToken).AsTask());
		await slow.UndoStarted.WaitAsync(s_timeout, TestContext.CancellationToken);

		Task waiting = WriteAsync("ada", "r1/a", "1");
		Assert.IsFalse(waiting.IsCompleted);

		slow.ReleaseUndo();
		await Task.WhenAll(undo, waiting).WaitAsync(s_timeout, TestContext.CancellationToken);

		UndoGroup holder = _host.Open("holder", "grace");
		_ = _host.Write("grace", "r2/a", "2", holder);

		waiting = WriteAsync("ada", "r2/a", "3");
		Assert.IsFalse(waiting.IsCompleted);

		Level.RecordBarrier("a reload", UndoPlaces.Of("r2"));
		await waiting.WaitAsync(s_timeout, TestContext.CancellationToken);
	}

	[TestMethod]
	public async Task ACanceledWait_TakesNoPlace_AndLeavesTheFlowInTheGroupAroundIt()
	{
		UndoGroup holder = _host.Open("holder", "grace");
		_ = _host.Write("grace", "r1/a", "0", holder);

		using CancellationTokenSource source = new();

		using (_host.Tracker.BeginGroup("outer", "ada"))
		{
			Task<UndoGroup> waiting = Level.BeginGroupAsync("work", UndoPlaces.Of("r1"), "ada", source.Token);
			await source.CancelAsync();

			_ = await Assert.ThrowsAsync<TaskCanceledException>(() => waiting);
			Assert.IsTrue(Level.BeginGroupAsync("work", UndoPlaces.Of("r2"), "ada", source.Token).IsCanceled);

			_ = _host.Write(null, "r2/a", "1");
		}

		holder.Dispose();

		Assert.IsTrue(IsFree("r1"));
		Assert.AreEqual("outer | holder", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public async Task WhatAFlowRecordsWhileItsGroupWaits_IsNoPartOfTheGroup()
	{
		UndoGroup holder = _host.Open("holder", "grace");
		_ = _host.Write("grace", "r1/a", "0", holder);

		Task<UndoGroup> waiting = Level.BeginGroupAsync("work", UndoPlaces.Of("r1"), "ada", TestContext.CancellationToken);
		_ = _host.Write("ada", "r2/a", "1");

		Assert.AreEqual("1", UndoTestHost.Show(Level.UndoSteps));

		holder.Dispose();

		using (await waiting.WaitAsync(s_timeout, TestContext.CancellationToken))
			_ = _host.Write("ada", "r1/a", "2");

		Assert.AreEqual("work | 1 | holder", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public async Task ANestedGroupThatWaited_CollectsForTheOuterOne_WhileThatIsOpen()
	{
		UndoGroup holder = _host.Open("holder", "grace");
		_ = _host.Write("grace", "r1/a", "0", holder);

		using (_host.Tracker.BeginGroup("outer", "ada"))
		{
			Task<UndoGroup> waiting = Level.BeginGroupAsync("inner", UndoPlaces.Of("r1"), author: null, TestContext.CancellationToken);
			holder.Dispose();

			using UndoGroup inner = await waiting.WaitAsync(s_timeout, TestContext.CancellationToken);
			Assert.IsTrue(inner.IsNested);

			_ = _host.Write(null, "r1/a", "1");
		}

		Assert.AreEqual("outer | holder", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public async Task AFlowThatEntersAGroup_RecordsIntoIt_UntilTheHandleEnds()
	{
		using (UndoGroup group = await OpenAsync())
		{
			_ = _host.Write("ada", "r1/a", "1");

			using (group.Enter())
				_ = _host.Write("ada", "r1/b", "2");

			_ = _host.Write("ada", "r2/a", "3");
			Assert.AreEqual("3 | 1", UndoTestHost.Show(Level.UndoSteps));

			using (group.Enter())
			{
				Assert.IsTrue(Level.TryBeginGroup("inner", UndoPlaces.Of("r1"), out UndoGroup? inner, out _));
				Assert.IsTrue(inner.IsNested);

				inner.Dispose();
			}

			group.Dispose();

			using (group.Enter())
				_ = _host.Write("ada", "r2/a", "4");
		}

		Assert.AreEqual("4 | 3 | work | 1", UndoTestHost.Show(Level.UndoSteps));

		async Task<UndoGroup> OpenAsync()
		{
			await Task.Yield();
			Assert.IsTrue(Level.TryBeginGroup("work", UndoPlaces.Of("r1"), out UndoGroup? group, out _, "ada"));

			return group;
		}
	}

	[TestMethod]
	public void AFlowThatEntersAGroup_IsBackInItsOwnOneAfterIt()
	{
		UndoGroup other = _host.Open("other", "linus");

		using (_host.Tracker.BeginGroup("own", "ada"))
		{
			using (other.Enter())
				_ = _host.Write("linus", "r1/a", "1");

			_ = _host.Write("ada", "r2/a", "2");
		}

		other.Dispose();
		Assert.AreEqual("own | other", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public void AFlowThatEntersANestedGroup_IsFreeToUseThePlacesOfTheOuterOneToo()
	{
		using UndoGroup outer = _host.Tracker.BeginGroup("outer", "ada");
		_ = _host.Write("ada", "r1/a", "1");

		using UndoGroup inner = _host.Tracker.BeginGroup("inner", "ada");

		bool isFree = _host.InOwnFlow(() =>
		{
			using (inner.Enter())
			{
				if (!Level.TryBeginGroup("more", UndoPlaces.Of("r1"), out UndoGroup? more, out _, "ada"))
					return false;

				more.Dispose();
				return true;
			}
		});

		Assert.IsTrue(isFree);
		Assert.IsFalse(IsFree("r1"), "A flow in none of the groups is another one.");
	}

	// The nested group can end where it was entered or anywhere else, and before the flow enters it.
	[TestMethod]
	[DataRow("inside")]
	[DataRow("beside")]
	[DataRow("before")]
	public void AFlowThatEntersANestedGroup_RecordsIntoTheOuterOne_OnceTheNestedOneEnded(string end)
	{
		UndoGroup outer = _host.Open("outer", "ada");

		UndoGroup inner = _host.InOwnFlow(() =>
		{
			using IDisposable entered = outer.Enter();
			return _host.Tracker.BeginGroup("inner", "ada");
		});

		using (_host.Tracker.BeginGroup("own", "linus"))
		{
			if (end == "before")
				inner.Dispose();

			using (inner.Enter())
			{
				if (end == "inside")
					inner.Dispose();
				else if (end == "beside")
					_ = _host.InOwnFlow(EndInner);

				_ = _host.Write("ada", "r1/a", "1");
				Assert.IsTrue(Level.TryBeginGroup("more", UndoPlaces.Of("r1"), out UndoGroup? more, out _), "The place is that of the outer group.");

				_ = _host.Write("ada", "r1/b", "2");
				more.Dispose();
			}

			_ = _host.Write("linus", "r2/a", "3");
		}

		_ = _host.Write("ada", "r2/a", "4");
		outer.Dispose();

		Assert.AreEqual("4 | own | outer", UndoTestHost.Show(Level.UndoSteps));

		bool EndInner()
		{
			inner.Dispose();
			return true;
		}
	}

	// What the person does after the handle ended is no part of the import, so no revert of the import takes it back.
	[TestMethod]
	[DataRow("reverted")]
	[DataRow("ended in another flow")]
	[DataRow("waited for and canceled")]
	[DataRow("left open")]
	[DataRow("ended after the handle")]
	[DataRow("ended before another one opened")]
	public async Task AFlowThatLeavesAGroup_IsOutOfIt_WhateverBecameOfTheGroupsInside(string inside)
	{
		UndoGroup import = _host.Open("import", "linus");
		UndoGroup? command = null;

		_ = _host.Write("linus", "r2/a", "imported", import);

		using (import.Enter())
		{
			if (inside == "waited for and canceled")
			{
				using UndoGroup holder = _host.Open("holder", "grace");
				_ = _host.Write("grace", "r1/a", "held", holder);

				using CancellationTokenSource source = new();
				Task<UndoGroup> waiting = Level.BeginGroupAsync("waiting", UndoPlaces.Of("r1"), cancellationToken: source.Token);

				await source.CancelAsync();
				_ = await Assert.ThrowsAsync<OperationCanceledException>(() => waiting);
			}
			else
				await OpenInsideAsync();
		}

		if (inside == "ended after the handle")
			command?.Dispose();

		_ = _host.Write("ada", "r1/b", "typed");

		Assert.AreEqual("typed", Level.NextUndo?.Description);
		Assert.IsFalse(Level.TryBeginGroup("probe", UndoPlaces.Of("r2"), out _, out _, "linus"), "The places of the import are taken now.");

		Assert.AreEqual(UndoOutcome.Applied, (await import.RevertAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("typed", _host["r1/b"]);

		Task OpenInsideAsync()
		{
			command = _host.Tracker.BeginGroup("command", inside == "reverted" ? "ada" : null);

			switch (inside)
			{
				case "reverted":
					return command.RevertAsync(TestContext.CancellationToken).AsTask();

				case "ended in another flow":
					_ = _host.InOwnFlow(() => End(command));
					break;

				case "ended before another one opened":
					_ = _host.InOwnFlow(() => End(command));
					_ = _host.Tracker.BeginGroup("next");
					break;
			}

			return Task.CompletedTask;
		}

		static bool End(UndoGroup group)
		{
			group.Dispose();
			return true;
		}
	}

	[TestMethod]
	public void AGroupThatWasOpenedInsideAnother_AndIsLeftWithIt_CollectsByItsNameUntilItsEnd()
	{
		UndoGroup import = _host.Open("import", "linus");
		IDisposable entry = import.Enter();

		Assert.IsTrue(Level.TryBeginGroup("command", UndoPlaces.Of("r1"), out UndoGroup? command, out _));
		entry.Dispose();

		Assert.IsFalse(IsFree("r1"));
		_ = _host.Write("linus", "r1/a", "1", command);

		import.Dispose();
		_ = _host.Write("linus", "r1/b", "2", command);
		command.Dispose();

		Assert.IsTrue(IsFree("r1"));
		Assert.AreEqual("command | import", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public void AFlowThatEntersTwoGroups_IsInTheSecondOneUntilItsOwnHandleEnds_WhicheverEndsFirst()
	{
		using UndoGroup first = _host.Open("first", "ada");
		using UndoGroup second = _host.Open("second", "linus");

		IDisposable firstEntry = first.Enter();
		IDisposable secondEntry = second.Enter();

		firstEntry.Dispose();
		_ = _host.Write("linus", "r1/a", "1");
		Assert.IsEmpty(Level.UndoSteps);

		secondEntry.Dispose();
		_ = _host.Write("grace", "r2/a", "2");
		Assert.AreEqual("2", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public void AFlowThatLeavesAGroup_StaysInTheOneThatItOpenedSince()
	{
		UndoGroup entered = _host.Open("entered", "linus");
		IDisposable entry = entered.Enter();

		using (_host.Tracker.BeginGroup("since", "ada"))
		{
			entry.Dispose();
			_ = _host.Write("ada", "r2/a", "1");
		}

		entered.Dispose();
		Assert.AreEqual("since", UndoTestHost.Show(Level.UndoSteps));
	}
}
