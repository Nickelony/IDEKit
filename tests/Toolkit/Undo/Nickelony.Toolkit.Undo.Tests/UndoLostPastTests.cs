using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers every way in which a place loses its past while something is open there. Whatever ends then, no undo and no redo
/// leads back to a value from before the loss, and no history says "saved" for a document that is not in the file.
/// </summary>
[TestClass]
[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "Each test awaits its calls.")]
public sealed class UndoLostPastTests
{
	private const string Cell = "r1/a";
	private const string FailedUndo = "undo that failed";
	private const string ClearedOwnEntries = "end of the own entries";

	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	/// <summary>
	/// What ends the past of the cell, as another flow does it. Each one gets ready first and returns the call that ends the
	/// past.
	/// </summary>
	private static readonly Dictionary<string, Func<UndoTestHost, Func<Task>>> s_losses = new()
	{
		["clear"] = host => Load(host, host.Level.Clear),
		["clear of every history"] = host => Load(host, host.Tracker.Clear),
		["removal of the history"] = host => Load(host, () => host.Tracker.RemoveHistory("level")),
		["barrier"] = host => Purge(host),
		["discard"] = host => WriteAnd(host, () => host.Level.Discard(host.Level.ForAuthor("grace").UndoSteps[0], "a discarded step")),
		["limit"] = host => WriteAnd(host, () => host.Write("grace", "r2/a", "newer")),
		[ClearedOwnEntries] = host => WriteAnd(host, host.Level.ClearOwnEntries),
		["capture that failed"] = FailACapture,
		[FailedUndo] = FailAnUndo,
	};

	/// <summary>What is open at the cell while the past ends, and ends itself afterward.</summary>
	private static readonly Dictionary<string, Func<UndoTestHost, Func<Func<Task>>, Task>> s_activities = new()
	{
		["capture that commits"] = (host, prepare) => CaptureAsync(host, prepare, "commit"),
		["capture that was put back"] = (host, prepare) => CaptureAsync(host, prepare, "put back"),
		["capture that an exception ends"] = (host, prepare) => CaptureAsync(host, prepare, "exception"),
		["capture that reads"] = CaptureWhileReadingAsync,
		["group that commits"] = (host, prepare) => GroupAsync(host, prepare, isReverted: false),
		["group that is reverted"] = (host, prepare) => GroupAsync(host, prepare, isReverted: true),
		["undo that asks"] = (host, prepare) => RunAsync(host, prepare, isRedo: false, isAsking: true),
		["undo in its entry"] = (host, prepare) => RunAsync(host, prepare, isRedo: false, isAsking: false),
		["redo that asks"] = (host, prepare) => RunAsync(host, prepare, isRedo: true, isAsking: true),
		["redo in its entry"] = (host, prepare) => RunAsync(host, prepare, isRedo: true, isAsking: false),
		["merge that is asked"] = MergeAsync,
		["save that reads"] = (host, prepare) => SaveAsync(host, prepare, isReading: true),
		["save that writes"] = (host, prepare) => SaveAsync(host, prepare, isReading: false),
	};

	/// <summary>
	/// The pairs without this promise. A history runs one undo at a time, and nothing runs while a save reads, so they
	/// cannot meet.
	/// </summary>
	private static readonly (string Loss, string Activity)[] s_exceptions =
	[
		(FailedUndo, "undo that asks"),
		(FailedUndo, "undo in its entry"),
		(FailedUndo, "redo that asks"),
		(FailedUndo, "redo in its entry"),
		(FailedUndo, "save that reads"),
	];

	public static IEnumerable<object[]> Pairs => s_losses.Keys
		.SelectMany(loss => s_activities.Keys.Select(activity => (Loss: loss, Activity: activity)))
		.Except(s_exceptions)
		.Select(pair => new object[] { pair.Loss, pair.Activity });

	[TestMethod]
	[DynamicData(nameof(Pairs))]
	public async Task WhateverIsOpenAtALoss_LeadsNotBehindIt(string loss, string activity)
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = loss == "limit" ? 1 : 50 });
		string[] past = [];

		_ = host.Write("ada", Cell, "base");
		host.Save();

		await s_activities[activity](host, Prepare).WaitAsync(s_timeout);

		Assert.IsNotEmpty(past, "The past ended while the activity was open.");
		string end = host[Cell];

		CheckSaved();
		await ExhaustAsync(redo: false);
		await ExhaustAsync(redo: true);

		Func<Task> Prepare()
		{
			Func<Task> lose = s_losses[loss](host);

			return async () =>
			{
				await lose();
				past = [.. host.PastOf(Cell)];
			};
		}

		async Task ExhaustAsync(bool redo)
		{
			while (redo ? host.Level.CanRedo : host.Level.CanUndo)
			{
				UndoResult result = redo ? await host.Level.RedoAsync() : await host.Level.UndoAsync();

				// The entries here do not compare what they find, so none runs next to a forgotten step.
				if (loss == ClearedOwnEntries && result is { Outcome: UndoOutcome.Refused, BlockingStep: null })
				{
					Assert.AreEqual(end, host[Cell]);
					return;
				}

				Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);

				string now = host[Cell];
				Assert.IsFalse(now != end && past.Contains(now), $"\"{result.Description}\" led back to \"{now}\".");

				CheckSaved();
			}
		}

		void CheckSaved()
		{
			if (!host.Level.IsDirty)
				Assert.AreEqual(host.File, host.Values, "The history says that the file holds the document.");
		}
	}

	// ---- Losses.

	/// <summary>Shows another document, whose file holds it, so the saved point can stay where it was.</summary>
	private static Func<Task> Load(UndoTestHost host, Action forget) => () =>
	{
		host.Set(Cell, "another document");
		host.File = host.Values;
		forget();

		return Task.CompletedTask;
	};

	private static Func<Task> Purge(UndoTestHost host) => () =>
	{
		host.Set(Cell, "purged");
		host.Level.RecordBarrier("purge", UndoPlaces.Of("r1"));

		return Task.CompletedTask;
	};

	private static Func<Task> WriteAnd(UndoTestHost host, Action drop) => () =>
	{
		_ = host.Write("grace", Cell, "lost");
		drop();

		return Task.CompletedTask;
	};

	private static Func<Task> FailACapture(UndoTestHost host) => () =>
	{
		bool isGone = false;
		UndoCaptureRequest<string[]> request = host.CreateRequest("failing", "grace", Cell);

		UndoCaptureHandle<string[]> capture = host.Level.BeginCapture(
			request with { CaptureState = () => isGone ? throw new IOException("The view is gone.") : request.CaptureState() }
		);

		host.Set(Cell, "lost");
		isGone = true;

		_ = Assert.ThrowsExactly<IOException>(() => capture.Commit());
		return Task.CompletedTask;
	};

	/// <summary>Starts an undo that fails in the middle, because none starts at a place that something else holds.</summary>
	private static Func<Task> FailAnUndo(UndoTestHost host)
	{
		GatedCellEntry entry = new(host, "grace", "failing", isAsking: false) { Fails = true };
		host.Level.Record(entry);

		entry.IsGated = true;
		Task<UndoResult> undo = host.InOwnFlow(() => host.Level.UndoAsync().AsTask());

		return async () =>
		{
			entry.Release();
			Assert.AreEqual(UndoOutcome.Failed, (await undo).Outcome);
		};
	}

	// ---- What is open.

	private static async Task CaptureAsync(UndoTestHost host, Func<Func<Task>> prepare, string end)
	{
		Func<Task> loseAsync = prepare();
		string before = host[Cell];

		using UndoCaptureHandle<string[]> capture = host.Capture("drag", "ada", Cell);
		host.Set(Cell, "half");

		await loseAsync();

		if (end == "exception")
			return;

		host.Set(Cell, end == "commit" ? "dragged" : before);

		if (end == "commit")
			_ = capture.Commit();
	}

	private static async Task CaptureWhileReadingAsync(UndoTestHost host, Func<Func<Task>> prepare)
	{
		Func<Task> loseAsync = prepare();

		TaskCompletionSource hasRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using ManualResetEventSlim mayGoOn = new();

		UndoCaptureRequest<string[]> request = host.CreateRequest("drag", "ada", Cell);

		string[] ReadSlowly()
		{
			string[] state = request.CaptureState();
			hasRead.TrySetResult();

			Assert.IsTrue(mayGoOn.Wait(s_timeout));
			return state;
		}

		Task<UndoCaptureHandle<string[]>> begin = Task.Run(() => host.Level.BeginCapture(request with { CaptureState = ReadSlowly }));
		await hasRead.Task;

		await loseAsync();
		mayGoOn.Set();

		using UndoCaptureHandle<string[]> capture = await begin;

		host.Set(Cell, "dragged");
		_ = capture.Commit();
	}

	private static async Task GroupAsync(UndoTestHost host, Func<Func<Task>> prepare, bool isReverted)
	{
		Func<Task> loseAsync = prepare();

		using UndoGroup group = host.Tracker.BeginGroup("batch", "ada");
		_ = host.Write("ada", Cell, "first");

		await host.InOwnFlow(loseAsync);
		_ = host.Write("ada", Cell, "second");

		if (isReverted)
			_ = await group.RevertAsync();
	}

	private static async Task RunAsync(UndoTestHost host, Func<Func<Task>> prepare, bool isRedo, bool isAsking)
	{
		GatedCellEntry entry = new(host, "ada", "step", isAsking);
		host.Level.Record(entry);

		if (isRedo)
			_ = await host.Level.UndoAsync();

		Func<Task> loseAsync = prepare();
		entry.IsGated = true;

		ValueTask<UndoResult> run = isRedo ? host.Level.RedoAsync() : host.Level.UndoAsync();
		await loseAsync();

		entry.Release();
		_ = await run;
	}

	private static async Task MergeAsync(UndoTestHost host, Func<Func<Task>> prepare)
	{
		Func<Task> loseAsync = prepare();

		host.Level.Record(new GatedCellEntry(host, "ada", "typing", isAsking: false) { Merging = () => host.InOwnFlow(loseAsync).GetAwaiter().GetResult() });
		host.Level.Record(new GatedCellEntry(host, "ada", "typed on", isAsking: false));

		await Task.CompletedTask;
	}

	private static async Task SaveAsync(UndoTestHost host, Func<Func<Task>> prepare, bool isReading)
	{
		Assert.IsTrue(host.Level.TryBeginSave("save", out UndoSaveHandle? save, out _));

		using (save)
		{
			string content = host.Values;

			if (!isReading)
				save.EndReading();

			await prepare()();

			save.Complete();
			host.File = content;
		}
	}

	/// <summary>An entry that changes the cell, and waits in the middle of a run or answers a merge late.</summary>
	private sealed class GatedCellEntry : IUndoEntry
	{
		private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly UndoTestHost _host;
		private readonly string _before;
		private readonly bool _isAsking;

		private string _after;

		public GatedCellEntry(UndoTestHost host, string author, string value, bool isAsking)
		{
			_host = host;
			_before = host[Cell];
			_after = value;
			_isAsking = isAsking;

			Author = author;
			host.Set(Cell, value);
		}

		public string Description => _after;

		public string? Author { get; }

		public UndoPlaces Places { get; } = UndoPlaces.Of(Cell);

		public bool IsGated { get; set; }

		public bool Fails { get; init; }

		/// <summary>What happens while the entry is asked to take in a newer one, or <see langword="null"/> to take in none.</summary>
		public Action? Merging { get; init; }

		public void Release() => _gate.SetResult();

		public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => CheckAsync();

		public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => CheckAsync();

		public ValueTask UndoAsync(CancellationToken cancellationToken) => SetAsync(_before);

		public ValueTask RedoAsync(CancellationToken cancellationToken) => SetAsync(_after);

		public bool TryMerge(IUndoEntry newer)
		{
			if (Merging is null || newer is not GatedCellEntry other)
				return false;

			Merging();
			_after = other._after;

			return true;
		}

		private async ValueTask<UndoReadiness> CheckAsync()
		{
			if (IsGated && _isAsking)
				await _gate.Task;

			return UndoReadiness.Ready;
		}

		private async ValueTask SetAsync(string value)
		{
			if (IsGated && !_isAsking)
				await _gate.Task;

			_host.Set(Cell, Fails ? "broken" : value);

			if (Fails)
				throw new IOException("The disk is full.");
		}
	}
}
