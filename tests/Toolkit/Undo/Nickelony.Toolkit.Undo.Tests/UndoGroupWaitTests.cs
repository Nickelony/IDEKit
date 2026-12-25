namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>Covers the flow that enters a group which it did not open.</summary>
[TestClass]
public sealed class UndoGroupWaitTests
{
	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	private bool IsFree(string place) => _host.InOwnFlow(() =>
	{
		if (!Level.TryBeginGroup("probe", UndoPlaces.Of(place), out UndoGroup? probe, out _, "probe"))
			return false;

		probe.Dispose();
		return true;
	});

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
