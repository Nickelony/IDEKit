using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers the code of the host that the package calls: none of it runs under the lock of the tracker, and what it throws
/// leaves the lists whole.
/// </summary>
[TestClass]
public sealed class UndoHostCodeTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	private readonly ConcurrentDictionary<string, bool> _calls = [];
	private readonly List<Exception> _faults = [];

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	// A host without nullable annotations can answer it, and the change is in the document already.
	[TestMethod]
	public async Task AnEntryThatAnswersNullForItsPlaces_ChangesEverything()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");

		history.Record(new RecordingUndoEntry("first") { Places = null! });
		history.Record(new RecordingUndoEntry("second") { Places = UndoPlaces.Of("r1") });

		Assert.AreSame(UndoPlaces.Everything, history.UndoSteps[1].Places);
		Assert.AreEqual("second", history.UndoSteps[1].FindBlockingStep()?.Description);
		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome);
	}

	[TestMethod]
	public async Task NoCodeOfTheHost_RunsUnderTheLock()
	{
		UndoTracker? tracker = null;

		// Another thread that reads the tracker answers only while nobody holds the lock.
		void Note([CallerMemberName] string member = "")
		{
			UndoTracker? probed = Volatile.Read(ref tracker);
			_calls[member] = _calls.GetValueOrDefault(member, true) && (probed is null || Task.Run(() => probed.ActiveHistory).Wait(s_timeout));
		}

		ProbingEntry Entry(string description, string? key = null) =>
			new(Note) { Text = description, Key = key };

		tracker = new UndoTracker(
			new UndoTrackerOptions { KeyComparer = new ProbingComparer(Note) },
			exception =>
			{
				_faults.Add(exception);
				Note("reportFault");
			}
		);

		ProbingKey key = new("level", Note);
		UndoHistory level = tracker.GetOrCreateHistory(key, new UndoHistoryOptions { MaxDepth = 4 });
		UndoHistory tree = tracker.CreateHistory(new ProbingKey("tree", Note));

		tracker.ActiveHistoryChanged += (_, _) => Note("ActiveHistoryChanged");
		tracker.RunCompleted += (_, _) => Note("RunCompleted");
		level.Changed += (_, _) => Note("Changed");
		level.StepChanged += (_, _) => Note("StepChanged");

		tracker.ActiveHistory = level;
		_ = Assert.ThrowsExactly<ArgumentException>(() => tracker.CreateHistory(key));

		// A merge, one that throws, an amendment, groups, a spanning step, a limit and a barrier.
		ProbingEntry typing = Entry("typing", "k");
		level.Record(typing);
		level.Record(Entry("typed on", "k"));
		_ = level.TryAmendNewest(typing, static () => { });
		level.Record(Entry("throws", "throws"));
		level.Record(Entry("over"));

		using (UndoGroup group = tracker.BeginGroup("batch"))
			tracker.RecordSpanning(Entry("both"), [level, tree], group);

		int value = 0;

		UndoCaptureRequest<int> request = new()
		{
			Description = "drag",
			Comparer = EqualityComparer<int>.Create(
				(x, y) =>
				{
					Note("Comparer");
					return x == y;
				}
			),
			CaptureState = () =>
			{
				Note("CaptureState");
				return value;
			},
			ApplyState = state =>
			{
				Note("ApplyState");
				value = state;
			},
			EstimateBytes = _ =>
			{
				Note("EstimateBytes");
				return 1;
			},
		};

		using (UndoCaptureHandle<int> drag = level.BeginCapture(request))
		{
			value = 1;
			_ = drag.Commit();
		}

		Assert.AreEqual(UndoOutcome.Applied, (await level.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await level.UndoAsync(Token)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await level.RedoAsync(Token)).Outcome);

		tree.RecordBarrier("a permanent delete");
		tracker.Rekey(key, new ProbingKey("renamed", Note));
		tracker.RemoveHistory(new ProbingKey("renamed", Note));

		Assert.HasCount(1, _faults);

		string[] expected =
		[
			"Description", "Author", "Places", "Dispatcher", "CanRedo", "EstimatedBytes", "TryMerge", "Dispose",
			"CheckUndoAsync", "CheckRedoAsync", "UndoAsync", "RedoAsync",
			"Equals", "GetHashCode", "ToString",
			"reportFault", "ActiveHistoryChanged", "RunCompleted", "Changed", "StepChanged",
			"Comparer", "CaptureState", "ApplyState", "EstimateBytes",
		];

		Assert.AreSequenceEqual(expected.Order(), _calls.Keys.Order(), "The test reaches every member.");
		Assert.AreEqual(string.Empty, string.Join(", ", _calls.Where(call => !call.Value).Select(call => call.Key)));
	}

	/// <summary>What a flow awaits, and what another thread does that ends the wait.</summary>
	private static readonly Dictionary<string, Func<UndoHistory, (Func<Task> WaitAsync, Action End)>> s_waits = new()
	{
		["end of a group"] = history => WaitForGroup(history, Take(history, "others", "grace").Dispose),
		["end of a capture"] = history => WaitForGroup(history, history.BeginCapture(Slider(() => 1, _ => { })).EndUnchanged),
		["end of a save"] = history =>
		{
			Assert.IsTrue(history.TryBeginSave("save", out UndoSaveHandle? save, out _));
			return WaitForGroup(history, save.EndReading);
		},
		["end of an undo"] = history =>
		{
			GatedUndoEntry entry = new("slow");
			history.Record(entry);
			_ = history.UndoAsync().AsTask();

			return WaitForGroup(history, entry.ReleaseUndo);
		},
		["clear"] = history =>
		{
			history.Record(new RecordingUndoEntry("1"), history.Tracker.BeginGroup("others", "grace"));
			return WaitForGroup(history, history.Clear);
		},
		["cancellation"] = history =>
		{
			CancellationTokenSource source = new();
			_ = Take(history, "others", "grace");

			return (() => Assert.ThrowsAsync<OperationCanceledException>(() => history.BeginGroupAsync("work", UndoPlaces.Everything, "ada", source.Token)), source.Cancel);
		},
		["undo behind another one"] = history =>
		{
			GatedUndoEntry entry = new("slow");
			history.Record(entry);
			_ = history.UndoAsync().AsTask();

			return (() => history.UndoAsync().AsTask(), entry.ReleaseUndo);
		},
	};

	public static IEnumerable<object[]> Waits => s_waits.Keys.Select(wait => new object[] { wait });

	// A thread that paints holds the lock of the queue while it reads the history, so a post that comes under a lock of the package never ends.
	[TestMethod]
	[DynamicData(nameof(Waits))]
	public async Task AHostThatGuardsItsQueueWithALock_GetsNoPostUnderALockOfThePackage(string wait)
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		LockedQueueContext context = new(Paint);

		(Func<Task> waitAsync, Action end) = s_waits[wait](history);
		Task waiting = context.Run(waitAsync);
		Assert.IsFalse(waiting.IsCompleted);

		await Task.Run(end, Token).WaitAsync(TestPolling.DefaultTimeout, Token);
		await waiting.WaitAsync(TestPolling.DefaultTimeout, Token);

		Assert.IsGreaterThan(0, context.PostCount);
		Assert.IsFalse(context.IsStuck, "The post waits for the lock of the queue, and its owner waits for the package.");

		void Paint()
		{
			using CancellationTokenSource source = new();

			_ = history.CanUndo;
			_ = history.UndoAsync(source.Token).AsTask();
			source.Cancel();
		}
	}

	private static (Func<Task> WaitAsync, Action End) WaitForGroup(UndoHistory history, Action end) =>
		(async () => (await history.BeginGroupAsync("work", UndoPlaces.Everything, "ada")).Dispose(), end);

	private static UndoGroup Take(UndoHistory history, string description, string author)
	{
		Assert.IsTrue(history.TryBeginGroup(description, UndoPlaces.Everything, out UndoGroup? group, out _, author));
		return group;
	}

	// ---- What the host throws.

	[TestMethod]
	public async Task ASizeThatThrowsLater_IsNotAskedAgainByACommitABarrierOrAJoin()
	{
		foreach (string end in (string[])["commit", "revert", "barrier", "join"])
		{
			UndoTracker tracker = new(reportFault: _faults.Add);
			UndoHistory history = tracker.CreateHistory("document");
			ProbingEntry child = new(_ => { }) { Text = "child" };
			int value = 0;

			history.Record(new RecordingUndoEntry("older"));

			UndoCaptureHandle<int>? drag = end == "join" ? history.BeginCapture(Slider(() => value, state => value = state)) : null;
			UndoGroup group = tracker.BeginGroup("batch");

			history.Record(child);
			child.FailsToEstimate = true;

			if (end == "revert")
				Assert.AreEqual(UndoOutcome.Applied, (await group.RevertAsync(Token)).Outcome);
			else if (end == "barrier")
				history.RecordBarrier("a permanent delete");

			group.Dispose();
			value = 1;
			_ = drag?.Commit();

			string expected = end switch
			{
				"commit" => "batch | older",
				"revert" => "older",
				"barrier" => string.Empty,
				_ => "drag, batch | older",
			};

			Assert.AreEqual(expected, UndoTestHost.Show(history.UndoSteps), end);
		}

		Assert.IsEmpty(_faults);
	}

	[TestMethod]
	public void ASizeThatThrows_CountsAsNothing_AndAfterAMergeAsTheSizeBefore()
	{
		UndoHistory history = new UndoTracker(reportFault: _faults.Add).CreateHistory("document");
		ProbingEntry entry = new(_ => { }) { Text = "typing", Key = "k", Size = 7 };

		history.Record(new ThrowingBytesUndoEntry());
		history.Record(entry);
		entry.FailsToEstimate = true;
		history.Record(new ProbingEntry(_ => { }) { Text = "typed on", Key = "k", Size = 5 });

		Assert.AreEqual("typing | bytes", UndoTestHost.Show(history.UndoSteps));
		Assert.AreEqual(7, history.List.Bytes);
		Assert.HasCount(2, _faults);
	}

	[TestMethod]
	public async Task ACanRedoThatThrows_CountsAsNoRedo_AndTheRunCompletes()
	{
		UndoTracker tracker = new(reportFault: _faults.Add);
		UndoHistory history = tracker.CreateHistory("document");
		int completedCount = 0;

		tracker.RunCompleted += (_, _) => completedCount++;
		history.Record(new ProbingEntry(_ => { }) { Text = "typing", FailsToTellRedo = true });

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(Token)).Outcome);
		Assert.AreEqual(1, completedCount);
		Assert.IsFalse(history.CanUndo);
		Assert.IsFalse(history.CanRedo);
		Assert.HasCount(1, _faults);
	}

	[TestMethod]
	public void ADispatcherThatCannotBeRead_KeepsNoOtherEntryFromItsDisposal()
	{
		UndoHistory history = new UndoTracker(reportFault: _faults.Add).CreateHistory("document");
		RecordingUndoEntry other = new("other");

		history.Record(new ProbingEntry(_ => { }) { Text = "typing", FailsToDispatch = true });
		history.Record(other);
		history.Clear();

		Assert.AreEqual(1, other.DisposeCount);
		Assert.HasCount(1, _faults);
	}

	// A reporter that shows a message waits for the UI thread, which can wait for the lock.
	[TestMethod]
	public async Task AReporterThatCallsTheUiThread_DoesNotWaitForAThreadThatReadsTheHistory()
	{
		using DedicatedThreadDispatcher dispatcher = new();
		using ManualResetEventSlim isReported = new();
		UndoHistory? history = null;

		UndoTracker tracker = new(reportFault: _ =>
		{
			isReported.Set();
			dispatcher.Invoke(() => { });
		});

		history = tracker.CreateHistory("document");
		history.Record(new ProbingEntry(_ => { }) { Text = "older", Key = "throws" });

		dispatcher.Post(() =>
		{
			isReported.Wait();
			_ = history.CanUndo;
		});

		await Task.Run(() => history.Record(new RecordingUndoEntry("newer") { Author = "ada", Places = UndoPlaces.Of("r1") }), Token).WaitAsync(s_timeout, Token);

		Assert.AreEqual("newer | older", UndoTestHost.Show(history.UndoSteps));
	}

	private static UndoCaptureRequest<int> Slider(Func<int> read, Action<int> write) =>
		new() { Description = "drag", CaptureState = read, ApplyState = write };

	/// <summary>
	/// The context of a host that guards its queue with a lock, which another thread of the host holds whenever a post comes.
	/// </summary>
	/// <param name="paint">What that thread does while it holds the lock.</param>
	private sealed class LockedQueueContext(Action paint) : SynchronizationContext
	{
		private readonly object _queue = new();
		private int _postCount;

		public int PostCount => Volatile.Read(ref _postCount);

		/// <summary>Whether a post and the painting thread waited for each other.</summary>
		public bool IsStuck { get; private set; }

		/// <summary>Starts work on the calling thread, whose awaits come back through this context.</summary>
		public Task Run(Func<Task> work)
		{
			SynchronizationContext? before = Current;
			SetSynchronizationContext(this);

			try
			{
				return work();
			}
			finally
			{
				SetSynchronizationContext(before);
			}
		}

		public override void Post(SendOrPostCallback d, object? state)
		{
			using ManualResetEventSlim isPainting = new();

			Task painting = Task.Run(() =>
			{
				lock (_queue)
				{
					isPainting.Set();
					paint();
				}
			});

			isPainting.Wait();
			_ = Interlocked.Increment(ref _postCount);

			// A host waits here for good, and the test goes on to say so.
			IsStuck |= !Monitor.TryEnter(_queue, s_timeout);

			if (Monitor.IsEntered(_queue))
				Monitor.Exit(_queue);

			_ = ThreadPool.QueueUserWorkItem(_ => Run(() =>
			{
				d(state);
				return painting;
			}));
		}
	}

	/// <summary>An entry that tells about each of its members that is called.</summary>
	private sealed class ProbingEntry(Action<string> note) : IUndoEntry, IDisposable
	{
		public required string Text { get; init; }

		/// <summary>The key by which the entry takes in newer ones, where <c>throws</c> makes the question fail.</summary>
		public string? Key { get; init; }

		public long Size { get; init; } = 1;

		public bool FailsToEstimate { get; set; }

		public bool FailsToTellRedo { get; init; }

		public bool FailsToDispatch { get; init; }

		public string Description => Tell(Text);

		public string? Author => Tell<string?>("ada");

		public UndoPlaces Places => Tell(UndoPlaces.Of("r1"));

		public IUiDispatcher? Dispatcher => Tell<IUiDispatcher?>(FailsToDispatch ? throw new InvalidOperationException("The dispatcher is gone.") : null);

		public bool CanRedo => Tell(FailsToTellRedo ? throw new InvalidOperationException("The redo is unknown.") : true);

		public long EstimatedBytes => Tell(FailsToEstimate ? throw new InvalidOperationException("The size is unknown.") : Size);

		public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(Tell(UndoReadiness.Ready));

		public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => new(Tell(UndoReadiness.Ready));

		public ValueTask UndoAsync(CancellationToken cancellationToken) => Tell(ValueTask.CompletedTask);

		public ValueTask RedoAsync(CancellationToken cancellationToken) => Tell(ValueTask.CompletedTask);

		public bool TryMerge(IUndoEntry newer) =>
			Tell(Key == "throws" ? throw new InvalidOperationException("The merge failed.") : Key is not null && (newer as ProbingEntry)?.Key == Key);

		public void Dispose() => note(nameof(Dispose));

		private T Tell<T>(T answer, [CallerMemberName] string member = "")
		{
			note(member);
			return answer;
		}
	}

	private sealed class ProbingKey(string name, Action<string> note)
	{
		public string Name { get; } = name;

		public override string ToString()
		{
			note(nameof(ToString));
			return Name;
		}
	}

	private sealed class ProbingComparer(Action<string> note) : IEqualityComparer<object>
	{
		bool IEqualityComparer<object>.Equals(object? x, object? y)
		{
			note(nameof(Equals));
			return (x as ProbingKey)?.Name == (y as ProbingKey)?.Name;
		}

		int IEqualityComparer<object>.GetHashCode([DisallowNull] object obj)
		{
			note(nameof(GetHashCode));
			return ((ProbingKey)obj).Name.GetHashCode(StringComparison.Ordinal);
		}
	}
}
