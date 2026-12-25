using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers the moment in which a place goes from one holder to the next, with a host that asks for it again at each
/// <see cref="UndoHistory.Changed"/>: it gets the place when nobody holds it any more, and never while one call hands it on.
/// </summary>
[TestClass]
[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "Each test awaits its calls.")]
public sealed class UndoHandoverTests
{
	private const string Cell = "r1/a";

	// A place that only the waiting group names, so it says at every moment whether the group has opened.
	private const string Mark = "zoe";

	/// <summary>What holds the place first and lets go of it, step by step.</summary>
	/// <param name="host">The level, whose cell the group waits for.</param>
	/// <param name="see">Notes whether the waiting group is open and whether it should be; the first call begins the wait.</param>
	private delegate Task Handover(UndoTestHost host, Action<bool> see);

	private static readonly Dictionary<string, Handover> s_handovers = new()
	{
		["capture that ends as a step"] = (host, see) => EndCaptureAsync(host, see, capture => _ = capture.Commit()),
		["capture that was put back"] = (host, see) => EndCaptureAsync(host, see, capture =>
		{
			host.Set(Cell, "-");
			Assert.AreEqual(UndoCaptureOutcome.Unchanged, capture.Commit());
		}),
		["capture that changed nothing"] = (host, see) => EndCaptureAsync(host, see, capture => capture.EndUnchanged()),
		["capture that is disposed"] = (host, see) => EndCaptureAsync(host, see, capture => capture.Dispose()),
		["capture that failed"] = FailCaptureAsync,
		["capture that a barrier ends"] = (host, see) => EndCaptureAsync(host, see, capture =>
		{
			host.Level.RecordBarrier("reload", UndoPlaces.Of("r1"));
			see(false);

			Assert.AreEqual(UndoCaptureOutcome.NoStep, capture.Commit());
		}),
		["capture in a group"] = (host, see) => CaptureInGroupAsync(host, see, isNested: false),
		["capture in a nested group"] = (host, see) => CaptureInGroupAsync(host, see, isNested: true),
		["capture in a group that changed the place before"] = CaptureInGroupThatChangedAsync,

		["group that commits"] = (host, see) => EndGroupAsync(host, see, group =>
		{
			group.Dispose();
			return Task.CompletedTask;
		}),
		["group that is reverted"] = (host, see) => EndGroupAsync(host, see, async group => Assert.AreEqual(UndoOutcome.Applied, (await group.RevertAsync()).Outcome)),
		["revert that is canceled"] = (host, see) => EndGroupAsync(host, see, async group =>
			Assert.AreEqual(UndoOutcome.Canceled, (await group.RevertAsync(new CancellationToken(canceled: true))).Outcome)
		),
		["revert that runs"] = RevertAsync,
		["revert that fails"] = FailRevertAsync,
		["nested group that took the place and changed it"] = (host, see) => EndNestedAsync(host, see, changed: Cell),
		["nested group that took the place and changed another"] = (host, see) => EndNestedAsync(host, see, changed: "r2/a"),
		["nested group that outlives the outer one"] = OutliveOuterAsync,
		["nested group of another author"] = EndInnerOfAnotherAuthorAsync,

		["undo"] = (host, see) => RunAsync(host, see, redo: false),
		["redo"] = (host, see) => RunAsync(host, see, redo: true),
		["undo that fails"] = FailUndoAsync,
		["undo that is refused by its entry"] = RefuseUndoAsync,
		["undo inside the group that has the place"] = RunInsideAsync,
		["undo that writes over a change of a group"] = OverrunAsync,

		["merge"] = (host, see) => MergeAsync(host, see, isMerged: true),
		["merge that the older entry declines"] = (host, see) => MergeAsync(host, see, isMerged: false),
		["capture that an older entry is asked to take in"] = MergeCaptureAsync,

		["save that has read"] = (host, see) => SaveAsync(host, see, isRead: true),
		["save that fails while it reads"] = (host, see) => SaveAsync(host, see, isRead: false),

		["clear"] = (host, see) => TakeOutAsync(host, see, host.Level.Clear),
		["clear of every history"] = (host, see) => TakeOutAsync(host, see, host.Tracker.Clear),
		["barrier"] = (host, see) => TakeOutAsync(host, see, () => host.Level.RecordBarrier("reload", UndoPlaces.Of("r1"))),
		["limit"] = (host, see) => TakeOutAsync(host, see, () => LeaveByLimit(host)),
		["discard"] = (host, see) => TakeOutAsync(host, see, () => Discard(host)),
		["removal of the history"] = (host, see) => TakeOutAsync(host, see, () => host.Tracker.RemoveHistory("level")),
		["clear under a group that took the place"] = ClearUnderTakenAsync,
	};

	public static IEnumerable<object[]> Handovers => s_handovers.Keys.Select(handover => new object[] { handover });

	[TestMethod]
	[DynamicData(nameof(Handovers))]
	public async Task AWaitingGroup_OpensWhenNobodyHoldsThePlaceAnyMore_AndNotBefore(string handover)
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = handover == "limit" ? 1 : 50 });
		Task<UndoGroup>? waiting = null;

		// What the group did at each moment, because an entry that throws within a merge fails no test.
		List<bool> seen = [];
		List<bool> expected = [];

		await s_handovers[handover](host, See).WaitAsync(TestPolling.DefaultTimeout);

		Assert.AreSequenceEqual(expected, seen);
		Assert.IsTrue(seen[^1], "Nobody holds the place at the end.");
		Assert.IsNotNull(waiting);

		using (UndoGroup group = await waiting.WaitAsync(TestPolling.DefaultTimeout))
			_ = host.Write("zoe", Cell, "last", group);

		// The group came after everything else, so its author can take it back alone.
		if (host.Level.UndoSteps is [UndoStep newest, ..])
		{
			Assert.AreSequenceEqual(["zoe"], newest.Authors);
			Assert.AreEqual(UndoOutcome.Applied, (await host.Level.ForAuthor("zoe").UndoAsync()).Outcome);
		}

		void See(bool isExpected)
		{
			waiting ??= WaitAsync(host);

			expected.Add(isExpected);
			seen.Add(IsOpen(host));
		}
	}

	/// <summary>Waits for the place as a host does, which asks again whenever the history has changed.</summary>
	private static Task<UndoGroup> WaitAsync(UndoTestHost host)
	{
		TaskCompletionSource<UndoGroup> opened = new();

		host.Level.Changed += (_, _) => Ask();
		Ask();

		return opened.Task;

		void Ask()
		{
			if (!opened.Task.IsCompleted && host.InOwnFlow(TryOpen) is { } group)
				opened.SetResult(group);
		}

		UndoGroup? TryOpen() => host.Level.TryBeginGroup("waiting", UndoPlaces.Of(Cell, Mark), out UndoGroup? group, out _, "zoe") ? group : null;
	}

	private static bool IsOpen(UndoTestHost host) => host.InOwnFlow(() =>
	{
		if (!host.Level.TryBeginGroup("probe", UndoPlaces.Of(Mark), out UndoGroup? probe, out UndoStep? holder, "probe"))
			return holder.Description == "waiting";

		probe.Dispose();
		return false;
	});

	// ---- Captures.

	private static Task EndCaptureAsync(UndoTestHost host, Action<bool> see, Action<UndoCaptureHandle<string[]>> end)
	{
		using UndoCaptureHandle<string[]> capture = host.Capture("drag", "ada", Cell);
		see(false);

		host.Set(Cell, "dragged");
		end(capture);
		see(true);

		return Task.CompletedTask;
	}

	private static Task FailCaptureAsync(UndoTestHost host, Action<bool> see)
	{
		bool isGone = false;
		UndoCaptureRequest<string[]> request = host.CreateRequest("drag", "ada", Cell);

		UndoCaptureHandle<string[]> capture = host.Level.BeginCapture(
			request with { CaptureState = () => isGone ? throw new IOException("The view is gone.") : request.CaptureState() }
		);

		see(false);
		isGone = true;

		_ = Assert.ThrowsExactly<IOException>(() => capture.Commit());
		see(true);

		return Task.CompletedTask;
	}

	private static Task CaptureInGroupAsync(UndoTestHost host, Action<bool> see, bool isNested)
	{
		using (host.Tracker.BeginGroup("command", "ada"))
		{
			using (isNested ? host.Tracker.BeginGroup("part") : null)
			{
				using UndoCaptureHandle<string[]> capture = host.Capture("drag", "ada", Cell);
				see(false);

				host.Set(Cell, "dragged");
				Assert.AreEqual(UndoCaptureOutcome.Recorded, capture.Commit());
				see(false);
			}

			see(false);
		}

		see(true);
		return Task.CompletedTask;
	}

	private static Task CaptureInGroupThatChangedAsync(UndoTestHost host, Action<bool> see)
	{
		using (host.Tracker.BeginGroup("command", "ada"))
		{
			_ = host.Write("ada", Cell, "1");
			see(false);

			using UndoCaptureHandle<string[]> capture = host.Capture("drag", "ada", Cell);
			capture.EndUnchanged();
			see(false);
		}

		see(true);
		return Task.CompletedTask;
	}

	// ---- Groups.

	private static async Task EndGroupAsync(UndoTestHost host, Action<bool> see, Func<UndoGroup, Task> endAsync)
	{
		using UndoGroup group = host.Open("command", "ada");
		_ = host.Write("ada", Cell, "1", group);
		see(false);

		await endAsync(group);
		see(true);
	}

	private static async Task RevertAsync(UndoTestHost host, Action<bool> see)
	{
		using UndoGroup group = host.Open("command", "ada");

		_ = host.Write("ada", Cell, "1", group, onCheck: () => see(false), onUndo: () => see(false));
		_ = host.Write("ada", "r2/a", "2", group);

		Assert.AreEqual(UndoOutcome.Applied, (await group.RevertAsync()).Outcome);
		see(true);
	}

	private static async Task FailRevertAsync(UndoTestHost host, Action<bool> see)
	{
		using UndoGroup group = host.Open("command", "ada");
		_ = host.Write("ada", Cell, "1", group, fails: true, onUndo: () => see(false));

		Assert.AreEqual(UndoOutcome.Failed, (await group.RevertAsync()).Outcome);
		see(true);
	}

	private static Task EndNestedAsync(UndoTestHost host, Action<bool> see, string changed)
	{
		using (host.Tracker.BeginGroup("command", "ada"))
		{
			Assert.IsTrue(host.Level.TryBeginGroup("part", UndoPlaces.Of(Cell), out UndoGroup? part, out _, "ada"));

			using (part)
			{
				see(false);

				_ = host.Write("ada", changed, "1");
				see(false);
			}

			// The outer group holds what the inner one recorded, and nothing of what that took and left alone.
			see(changed != Cell);
		}

		see(true);
		return Task.CompletedTask;
	}

	private static Task OutliveOuterAsync(UndoTestHost host, Action<bool> see)
	{
		UndoGroup outer = host.Tracker.BeginGroup("command", "ada");
		Assert.IsTrue(host.Level.TryBeginGroup("part", UndoPlaces.Of(Cell), out UndoGroup? part, out _, "ada"));

		_ = host.Write("ada", Cell, "1");
		see(false);

		outer.Dispose();
		see(false);

		_ = host.Write("ada", Cell, "2");
		part.Dispose();
		see(true);

		return Task.CompletedTask;
	}

	private static Task EndInnerOfAnotherAuthorAsync(UndoTestHost host, Action<bool> see)
	{
		using (host.Tracker.BeginGroup("command", "ada"))
		{
			_ = host.Write("ada", "r2/a", "1");

			using (host.Tracker.BeginGroup("work of the assistant", "bot"))
			{
				_ = host.Write("bot", Cell, "2");
				see(false);
			}

			see(true);
		}

		see(true);
		return Task.CompletedTask;
	}

	// ---- Runs.

	private static async Task RunAsync(UndoTestHost host, Action<bool> see, bool redo)
	{
		bool isWatched = !redo;
		_ = host.Write("ada", Cell, "1", onCheck: SeeHeld, onUndo: SeeHeld);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);

		if (redo)
		{
			isWatched = true;
			Assert.AreEqual(UndoOutcome.Applied, (await host.Level.RedoAsync()).Outcome);
		}

		see(true);

		void SeeHeld()
		{
			if (isWatched)
				see(false);
		}
	}

	private static async Task FailUndoAsync(UndoTestHost host, Action<bool> see)
	{
		_ = host.Write("ada", Cell, "1", fails: true, onUndo: () => see(false));

		Assert.AreEqual(UndoOutcome.Failed, (await host.Level.UndoAsync()).Outcome);
		see(true);
	}

	private static async Task RefuseUndoAsync(UndoTestHost host, Action<bool> see)
	{
		host.Level.Record(new RecordingUndoEntry("locked")
		{
			Places = UndoPlaces.Of(Cell),

			UndoCheck = () =>
			{
				see(false);
				return Task.FromResult(UndoReadiness.Blocked("The file is open elsewhere."));
			},
		});

		Assert.AreEqual(UndoOutcome.Refused, (await host.Level.UndoAsync()).Outcome);
		see(true);
	}

	private static async Task RunInsideAsync(UndoTestHost host, Action<bool> see)
	{
		_ = host.Write("ada", Cell, "1", onUndo: () => see(false));
		Assert.IsTrue(host.Level.TryBeginGroup("command", UndoPlaces.Of(Cell), out UndoGroup? group, out _, "ada"));

		using (group)
		{
			see(false);

			Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);
			see(false);
		}

		see(true);
	}

	private static async Task OverrunAsync(UndoTestHost host, Action<bool> see)
	{
		using UndoGroup other = host.Open("others", "grace");

		using (host.Tracker.BeginGroup("two parts", "ada"))
		{
			_ = host.Write("ada", Cell, "1", onUndo: () => see(false));
			_ = host.Write("ada", "r2/a", "2", onUndo: () => _ = host.Write("grace", Cell, "3", other));
		}

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync()).Outcome);
		see(true);
	}

	// ---- Merges.

	private static Task MergeAsync(UndoTestHost host, Action<bool> see, bool isMerged)
	{
		AskToMerge(host, see, isMerged, () => host.Level.Record(new RecordingUndoEntry("typed on") { Author = "ada", Places = UndoPlaces.Of(Cell) }));
		see(true);

		return Task.CompletedTask;
	}

	private static Task MergeCaptureAsync(UndoTestHost host, Action<bool> see)
	{
		AskToMerge(host, see, isMerged: false, () => EndCaptureAsync(host, see, capture => _ = capture.Commit()));
		return Task.CompletedTask;
	}

	/// <summary>Records an entry that is asked to take in the change of a call, and looks at the group while it is.</summary>
	private static void AskToMerge(UndoTestHost host, Action<bool> see, bool isMerged, Action change)
	{
		bool isAsked = false;

		host.Level.Record(new RecordingUndoEntry("typing")
		{
			Author = "ada",
			Places = UndoPlaces.Of(Cell),

			MergesWith = _ =>
			{
				isAsked = true;
				see(false);

				return isMerged;
			},
		});

		change();
		Assert.IsTrue(isAsked);
	}

	// ---- Saves.

	private static Task SaveAsync(UndoTestHost host, Action<bool> see, bool isRead)
	{
		Assert.IsTrue(host.Level.TryBeginSave("save", out UndoSaveHandle? save, out _));

		using (save)
		{
			see(false);

			if (isRead)
			{
				save.EndReading();
				see(true);
			}
		}

		see(true);
		return Task.CompletedTask;
	}

	// ---- Changes that leave an open group.

	private static Task TakeOutAsync(UndoTestHost host, Action<bool> see, Action take)
	{
		using UndoGroup group = host.Open("command", "ada");
		_ = host.Write("ada", Cell, "1", group);
		see(false);

		take();
		see(true);

		return Task.CompletedTask;
	}

	private static void LeaveByLimit(UndoTestHost host)
	{
		_ = host.Write("grace", Cell, "2");
		_ = host.Write("grace", "r2/a", "3");
	}

	private static void Discard(UndoTestHost host)
	{
		_ = host.Write("grace", Cell, "2");
		host.Level.Discard(host.Level.UndoSteps[0], "a discarded step");
	}

	private static Task ClearUnderTakenAsync(UndoTestHost host, Action<bool> see)
	{
		Assert.IsTrue(host.Level.TryBeginGroup("command", UndoPlaces.Of(Cell), out UndoGroup? group, out _, "ada"));

		using (group)
		{
			_ = host.Write("ada", Cell, "1");
			see(false);

			host.Level.Clear();
			see(false);
		}

		see(true);
		return Task.CompletedTask;
	}
}
