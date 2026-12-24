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
