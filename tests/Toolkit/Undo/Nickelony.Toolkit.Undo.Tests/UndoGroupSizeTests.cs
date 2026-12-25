namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers what a group of thousands of entries costs, as a batch of an agent or a replacement in all files makes it: twice
/// the entries ask the rules twice as often and not four times, whatever else the history holds.
/// </summary>
/// <remarks>
/// The tests count the questions to the rules and the bytes that a run asks for, because a measured time says little on a busy
/// machine.
/// </remarks>
[TestClass]
public sealed class UndoGroupSizeTests
{
	private const int Few = 200;
	private const int Many = 4 * Few;

	/// <summary>What is done with a group, given its size, in a history that holds other large steps.</summary>
	private static readonly Dictionary<string, Func<Session, Task>> s_calls = new()
	{
		["record"] = session =>
		{
			using (session.Open("batch", "ada"))
				session.Record("batch");

			return Task.CompletedTask;
		},

		["record while a group waits for a place of another one"] = async session =>
		{
			session.Record("held", session.Beside);

			using CancellationTokenSource wait = new();
			Task<UndoGroup> waiting = session.InOwnFlow(() => session.Level.BeginGroupAsync("waiting", UndoPlaces.Of("held/0"), "grace", wait.Token));

			using (session.Open("batch", "ada"))
				session.Record("batch");

			await wait.CancelAsync();
			_ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await waiting);
		},

		["capture"] = session =>
		{
			using (session.Open("batch", "ada"))
				session.Capture("batch");

			return Task.CompletedTask;
		},

		["amend each entry"] = session =>
		{
			using (session.Open("batch", "ada"))
				session.Record("batch", isAmended: true);

			return Task.CompletedTask;
		},

		["undo and redo"] = async session =>
		{
			using (session.Open("batch", "ada"))
				session.Record("batch");

			session.Step("later", "grace");
			UndoAuthorHistory ada = session.Level.ForAuthor("ada");

			Assert.AreEqual(UndoOutcome.Applied, (await ada.UndoAsync()).Outcome);
			Assert.AreEqual(UndoOutcome.Applied, (await ada.RedoAsync()).Outcome);
		},

		["undo and redo of captures"] = async session =>
		{
			using (session.Open("batch", "ada"))
			{
				session.Capture("batch");
				session.Record("records");
			}

			Assert.AreEqual(UndoOutcome.Applied, (await session.Level.UndoAsync()).Outcome);
			Assert.AreEqual(UndoOutcome.Applied, (await session.Level.RedoAsync()).Outcome);
		},

		["undo while others record"] = async session =>
		{
			using (session.Open("batch", "ada"))
				session.Record("batch", onFirstUndo: () => _ = session.InOwnFlow(() =>
				{
					session.Record("during", session.Beside);
					return true;
				}));

			Assert.AreEqual(UndoOutcome.Applied, (await session.Level.ForAuthor("ada").UndoAsync()).Outcome);
		},

		["revert"] = async session =>
		{
			using UndoGroup group = session.Open("batch", "ada");
			session.Record("batch");

			Assert.AreEqual(UndoOutcome.Applied, (await group.RevertAsync()).Outcome);
		},

		["groups of two authors that touch one place in turn"] = async session =>
		{
			using (session.Open("batch", "ada"))
			{
				session.Record("shared");
				session.Record("batch");
				session.Record("shared", session.Beside);
				session.Record("beside", session.Beside);
				session.Record("more");
			}

			session.Beside.Dispose();
			Assert.AreEqual(UndoOutcome.Applied, (await session.Level.ForAuthor("grace").UndoAsync()).Outcome);
			Assert.AreEqual(UndoOutcome.Applied, (await session.Level.ForAuthor("ada").UndoAsync()).Outcome);
		},

		["a history that a clear takes out of a group"] = session =>
		{
			using (session.Open("batch", "ada"))
			{
				session.Record("batch");
				session.Record("tree", history: session.Tree);
				session.Level.Clear();
			}

			return Task.CompletedTask;
		},

		["discard"] = session =>
		{
			using (session.Open("batch", "ada"))
				session.Record("batch");

			session.Level.Discard(session.Level.UndoSteps[0], "a test");
			return Task.CompletedTask;
		},

		["barrier at one place"] = session =>
		{
			using (session.Open("batch", "ada"))
				session.Record("batch");

			session.Level.RecordBarrier("a delete", UndoPlaces.Of("batch/0"));
			return Task.CompletedTask;
		},

		["limit"] = session =>
		{
			using (session.Open("batch", "ada"))
				session.Record("batch");

			session.Level.MaxDepth = 1;
			return Task.CompletedTask;
		},
	};

	public static IEnumerable<object[]> Calls => s_calls.Keys.Select(call => new object[] { call });

	[TestMethod]
	[DynamicData(nameof(Calls))]
	public async Task TheRulesAreAsked_InALineWithTheSizeOfTheGroups(string call)
	{
		long few = await CountAsync(call, Few);
		long many = await CountAsync(call, Many);

		Assert.IsLessThanOrEqualTo(5 * (few + Few), many, $"{Few} entries: {few} questions, {Many} entries: {many}");
	}

	// The check tells each entry what runs before it, and a list of its own for each one would grow with the square.
	[TestMethod]
	public async Task ARun_AllocatesInALineWithTheSizeOfTheGroup() =>
		await AssertAllocatesInALineAsync(entries =>
		{
			Session session = new(entries);
			session.Step("batch", "ada");
			return session.Level;
		});

	[TestMethod]
	public async Task ARunOfAGroupThatChangedManyHistories_AllocatesInALineWithTheirNumber() =>
		await AssertAllocatesInALineAsync(count =>
		{
			UndoHistory[] histories = CreateHistories(count);

			using (histories[0].Tracker.BeginGroup("batch", "ada"))
			{
				foreach (UndoHistory history in histories)
					history.Record(new RecordingUndoEntry("batch"));
			}

			return histories[0];
		});

	[TestMethod]
	public async Task ARunOfAnEntryOfManyHistories_AllocatesInALineWithTheirNumber() =>
		await AssertAllocatesInALineAsync(count =>
		{
			UndoHistory[] histories = CreateHistories(count);
			histories[0].Tracker.RecordSpanning(new RecordingUndoEntry("batch") { Author = "ada" }, histories);
			return histories[0];
		});

	private static async Task AssertAllocatesInALineAsync(Func<int, UndoHistory> record)
	{
		_ = await AllocateAsync(record(Few));
		long few = await AllocateAsync(record(Few));
		long many = await AllocateAsync(record(Many));

		Assert.IsLessThanOrEqualTo(6 * few, many, $"{Few} entries: {few} bytes, {Many} entries: {many}");
	}

	private static async Task<long> AllocateAsync(UndoHistory history)
	{
		// The entries answer at once, so the whole run stays on this thread.
		long before = GC.GetAllocatedBytesForCurrentThread();
		Assert.AreEqual(UndoOutcome.Applied, (await history.ForAuthor("ada").UndoAsync()).Outcome);
		return GC.GetAllocatedBytesForCurrentThread() - before;
	}

	private static UndoHistory[] CreateHistories(int count)
	{
		UndoTracker tracker = new();
		return [.. Enumerable.Range(0, count).Select(index => tracker.CreateHistory(index))];
	}

	private static async Task<long> CountAsync(string call, int entries)
	{
		Session session = new(entries);

		for (int index = 0; index < 3; index++)
			session.Step($"older/{index}", "ada");

		session.Record("open", session.Beside);
		long before = session.Level.List.Questions + session.Tree.List.Questions;

		await s_calls[call](session);
		return session.Level.List.Questions + session.Tree.List.Questions - before;
	}

	/// <summary>A history with steps of one size, of which each entry has a place of its own.</summary>
	private sealed class Session
	{
		private readonly ExecutionContext _flow = ExecutionContext.Capture() ?? throw new InvalidOperationException("The flow of the test is suppressed.");
		private readonly UndoTracker _tracker = new();
		private readonly int _entries;

		public Session(int entries)
		{
			_entries = entries;
			Level = _tracker.CreateHistory("level");
			Tree = _tracker.CreateHistory("tree");
			Beside = InOwnFlow(() => Open("beside", "grace"));
		}

		public UndoHistory Level { get; }

		public UndoHistory Tree { get; }

		/// <summary>A group of another author, which stays open in a flow of its own.</summary>
		public UndoGroup Beside { get; }

		public UndoGroup Open(string description, string author) => _tracker.BeginGroup(description, author);

		public void Step(string place, string author)
		{
			using (Open(place, author))
				Record(place);
		}

		public void Record(string place, UndoGroup? group = null, UndoHistory? history = null, bool isAmended = false, Action? onFirstUndo = null)
		{
			for (int index = 0; index < _entries; index++)
			{
				// The last entry is the first that an undo runs.
				RecordingUndoEntry entry = new(place) { Places = UndoPlaces.Of($"{place}/{index}"), OnUndo = index == _entries - 1 ? onFirstUndo : null };
				(history ?? Level).Record(entry, group);

				if (isAmended)
					Assert.IsTrue(Level.TryAmendNewest(entry, () => { }));
			}
		}

		public void Capture(string place)
		{
			for (int index = 0; index < _entries; index++)
			{
				int value = 0;

				using UndoCaptureHandle<int> capture = Level.BeginCapture(
					new UndoCaptureRequest<int>
					{
						Description = place,
						Places = UndoPlaces.Of($"{place}/{index}"),
						CaptureState = () => value,
						ApplyState = state => value = state,
					}
				);

				value = 1;
			}
		}

		public T InOwnFlow<T>(Func<T> call)
		{
			T? result = default;

			ExecutionContext.Run(_flow, _ => result = call(), state: null);
			return result!;
		}
	}
}
