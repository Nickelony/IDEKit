namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoEntryFactoryTests
{
	[TestMethod]
	public async Task Create_FromTwoSynchronousDelegates_RunsThemOnTheCallingThread()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		List<string> calls = [];

		int caller = Environment.CurrentManagedThreadId;
		int ranOn = 0;

		history.Record(
			UndoEntryFactory.Create(
				"Delete room",

				() =>
				{
					calls.Add("undo");
					ranOn = Environment.CurrentManagedThreadId;
				},

				() => calls.Add("redo")
			)
		);

		ValueTask<UndoResult> undo = history.UndoAsync();

		Assert.IsTrue(undo.IsCompletedSuccessfully, "A synchronous entry never leaves the calling thread, so the run completes at once.");
		Assert.AreEqual(UndoOutcome.Applied, (await undo).Outcome);
		Assert.AreEqual(caller, ranOn);

		_ = await history.RedoAsync();

		Assert.AreSequenceEqual(["undo", "redo"], calls);
	}

	[TestMethod]
	public async Task Create_FromTwoAsynchronousDelegates_AwaitsThem()
	{
		UndoHistory history = new UndoTracker().CreateHistory("tree");
		List<string> calls = [];

		history.Record(
			UndoEntryFactory.Create(
				"Move 3 files",

				async cancellationToken =>
				{
					await Task.Delay(10, cancellationToken);
					calls.Add("undo");
				},

				async cancellationToken =>
				{
					await Task.Delay(10, cancellationToken);
					calls.Add("redo");
				}
			)
		);

		_ = await history.UndoAsync();
		_ = await history.RedoAsync();

		Assert.AreSequenceEqual(["undo", "redo"], calls);
	}

	[TestMethod]
	public async Task CreateWithoutRedo_DropsItselfWhenItIsUndone()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		int undone = 0;

		history.Record(UndoEntryFactory.CreateWithoutRedo("Create room", () => undone++));

		_ = await history.UndoAsync();

		Assert.AreEqual(1, undone);
		Assert.IsFalse(history.CanRedo);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task CreateWithoutRedo_FromAnAsynchronousDelegate_DropsItselfWhenItIsUndone()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		int undone = 0;

		history.Record(
			UndoEntryFactory.CreateWithoutRedo(
				"Create room",

				async cancellationToken =>
				{
					await Task.Yield();
					undone++;
				}
			)
		);

		_ = await history.UndoAsync();

		Assert.AreEqual(1, undone);
		Assert.IsFalse(history.CanRedo);
	}

	// Without a token, such a lambda also fits an Action, which nobody could await.
	[TestMethod]
	[DataRow("both", true, true)]
	[DataRow("undo", true, false)]
	[DataRow("redo", false, true)]
	[DataRow("without redo", true, false)]
	public async Task AnAsyncLambdaWithoutAToken_IsAwaited(string call, bool isUndoAwaited, bool isRedoAwaited)
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		TaskCompletionSource gate = new();
		List<string> calls = [];

		history.Record(
			call switch
			{
				"both" => UndoEntryFactory.Create("Export", async () => await RunAsync("undo"), async () => await RunAsync("redo")),
				"undo" => UndoEntryFactory.Create("Export", async () => await RunAsync("undo"), () => calls.Add("redo")),
				"redo" => UndoEntryFactory.Create("Export", () => calls.Add("undo"), async () => await RunAsync("redo")),
				_ => UndoEntryFactory.CreateWithoutRedo("Export", async () => await RunAsync("undo")),
			}
		);

		await CheckAsync(history.UndoAsync(), isUndoAwaited, "undo");
		Assert.AreEqual(call != "without redo", history.CanRedo);

		if (history.CanRedo)
			await CheckAsync(history.RedoAsync(), isRedoAwaited, "undo", "redo");

		async Task RunAsync(string name)
		{
			await gate.Task;
			calls.Add(name);
		}

		async Task CheckAsync(ValueTask<UndoResult> run, bool isAwaited, params string[] expected)
		{
			Assert.AreEqual(!isAwaited, run.IsCompleted);
			gate.SetResult();

			Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
			Assert.AreSequenceEqual(expected, calls);
			gate = new TaskCompletionSource();
		}
	}

	// Each line compiles only while exactly one overload fits best.
	[TestMethod]
	public async Task EveryPairOfDelegates_FindsItsOverload_AndRunsInOrder()
	{
		List<string> calls = [];
		Action undo = Undo;
		Func<Task> redoAsync = RedoAsync;

		IUndoEntry[] entries =
		[
			UndoEntryFactory.Create("methods", Undo, Redo),
			UndoEntryFactory.Create("asynchronous methods", UndoAsync, RedoAsync),
			UndoEntryFactory.Create("methods with a token", UndoWithTokenAsync, RedoWithTokenAsync),
			UndoEntryFactory.Create("a method and an asynchronous one", Undo, RedoAsync),
			UndoEntryFactory.Create("an asynchronous method and a lambda", UndoAsync, () => calls.Add("redo")),
			UndoEntryFactory.Create("lambdas that answer a task", () => UndoAsync(), () => RedoAsync()),
			UndoEntryFactory.Create("variables", undo, redoAsync),
			UndoEntryFactory.Create("named delegates", undo: () => calls.Add("undo"), redo: () => calls.Add("redo")),
			UndoEntryFactory.Create("a named asynchronous delegate", undo: () => calls.Add("undo"), redoAsync: async () => await RedoAsync()),
			UndoEntryFactory.Create("lambdas with a token", async token => await UndoWithTokenAsync(token), token => RedoWithTokenAsync(token)),
			UndoEntryFactory.Create("a place", Undo, RedoAsync, UndoPlaces.Of("rooms/3"), "ada", () => UndoReadiness.Ready, () => UndoReadiness.Ready, 5),
		];

		foreach (IUndoEntry entry in entries)
		{
			calls.Clear();
			await entry.UndoAsync(CancellationToken.None);
			await entry.RedoAsync(CancellationToken.None);

			Assert.AreSequenceEqual(["undo", "redo"], calls, entry.Description);
		}

		IUndoEntry[] throwing =
		[
			UndoEntryFactory.Create("both throw", () => throw new NotSupportedException(), () => throw new NotSupportedException()),
			UndoEntryFactory.Create("the undo throws", () => throw new NotSupportedException(), Redo),
			UndoEntryFactory.Create("the undo throws, asynchronous", () => throw new NotSupportedException(), RedoAsync),
			UndoEntryFactory.CreateWithoutRedo("the only one throws", () => throw new NotSupportedException()),
		];

		foreach (IUndoEntry entry in throwing)
			await Assert.ThrowsExactlyAsync<NotSupportedException>(async () => await entry.UndoAsync(CancellationToken.None), entry.Description);

		void Undo() => calls.Add("undo");
		void Redo() => calls.Add("redo");

		async Task UndoAsync()
		{
			await Task.Yield();
			Undo();
		}

		async Task RedoAsync()
		{
			await Task.Yield();
			Redo();
		}

		ValueTask UndoWithTokenAsync(CancellationToken token) => new(UndoAsync());
		ValueTask RedoWithTokenAsync(CancellationToken token) => new(RedoAsync());
	}

	[TestMethod]
	public void Create_RejectsAnEmptyDescriptionAndNullDelegates()
	{
		Assert.ThrowsExactly<ArgumentException>(() => UndoEntryFactory.Create(" ", () => { }, () => { }));
		Assert.ThrowsExactly<ArgumentNullException>(() => UndoEntryFactory.Create("Edit", (Action)null!, () => { }));
		Assert.ThrowsExactly<ArgumentNullException>(() => UndoEntryFactory.Create("Edit", () => { }, (Action)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => UndoEntryFactory.CreateWithoutRedo("Edit", (Action)null!));
	}

	[TestMethod]
	public async Task Entry_WithNoRedo_ThrowsWhenRedoneDirectly()
	{
		IUndoEntry entry = UndoEntryFactory.CreateWithoutRedo("Create room", () => { });

		Assert.IsFalse(entry.CanRedo);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await entry.RedoAsync(CancellationToken.None));
	}

	[TestMethod]
	public void EachFactory_PassesThePlacesAndTheAuthorOn_AndNamesNeitherByDefault()
	{
		UndoPlaces places = UndoPlaces.Of("rooms/3");

		IUndoEntry[] named =
		[
			UndoEntryFactory.Create("a", () => { }, () => { }, places, "ada"),
			UndoEntryFactory.Create("b", _ => ValueTask.CompletedTask, _ => ValueTask.CompletedTask, places, "ada"),
			UndoEntryFactory.CreateWithoutRedo("c", () => { }, places, "ada"),
			UndoEntryFactory.CreateWithoutRedo("d", _ => ValueTask.CompletedTask, places, "ada"),
		];

		foreach (IUndoEntry entry in named)
		{
			Assert.AreSame(places, entry.Places);
			Assert.AreEqual("ada", entry.Author);
		}

		IUndoEntry plain = UndoEntryFactory.Create("e", () => { }, () => { });

		Assert.IsTrue(plain.Places.IsEverything);
		Assert.IsNull(plain.Author);
	}

	/// <summary>
	/// An agent with a new name for each task fills a history that no depth bounds, so the byte budget has to work for the
	/// entries of the factory as well.
	/// </summary>
	[TestMethod]
	[DataRow("synchronous")]
	[DataRow("asynchronous")]
	[DataRow("synchronous without a redo")]
	[DataRow("asynchronous without a redo")]
	public void TheSizeOfAnEntry_CountsForTheBudgetOfTheHistory(string kind)
	{
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 1000 });

		for (int index = 0; index < 50; index++)
			history.Record(Create(UndoPlaces.Of($"rooms/{index}"), $"task {index}"));

		Assert.HasCount(10, history.UndoSteps);

		IUndoEntry Create(UndoPlaces places, string author) => kind switch
		{
			"synchronous" => UndoEntryFactory.Create("edit", () => { }, () => { }, places, author, estimatedBytes: 100),
			"asynchronous" => UndoEntryFactory.Create("edit", RunAsync, RunAsync, places, author, estimatedBytes: 100),
			"synchronous without a redo" => UndoEntryFactory.CreateWithoutRedo("edit", () => { }, places, author, estimatedBytes: 100),
			_ => UndoEntryFactory.CreateWithoutRedo("edit", RunAsync, places, author, estimatedBytes: 100),
		};

		static ValueTask RunAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
	}
}
