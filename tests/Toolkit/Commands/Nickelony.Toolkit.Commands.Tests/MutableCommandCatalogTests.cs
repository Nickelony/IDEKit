namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class MutableCommandCatalogTests
{
	private static CommandDescriptor Command(string id) => TestCommands.Parameterless(id, (_, _) => Task.FromResult(1));

	private static string[] Ids(MutableCommandCatalog catalog) => [.. catalog.Descriptors.Select(descriptor => descriptor.Id)];

	[TestMethod]
	public void ANewCatalog_IsEmpty()
	{
		var catalog = new MutableCommandCatalog();

		Assert.IsEmpty(catalog.Descriptors);
		Assert.IsFalse(catalog.TryGetDescriptor("a.first", out _));
	}

	[TestMethod]
	public void Register_ASubscriberThatThrows_ReportsTheFaultAndStillRunsTheOthers()
	{
		List<Exception> faults = [];
		var catalog = new MutableCommandCatalog(faults.Add);
		int later = 0;

		catalog.CommandsChanged += (_, _) => throw new InvalidOperationException("The surface failed.");
		catalog.CommandsChanged += (_, _) => later++;

		IDisposable handle = catalog.Register([Command("tools.first")]);

		Assert.AreEqual("The surface failed.", Assert.ContainsSingle(faults).Message);
		Assert.AreEqual(1, later);
		Assert.AreSequenceEqual(["tools.first"], Ids(catalog));

		handle.Dispose();

		Assert.HasCount(2, faults);
		Assert.AreEqual(2, later);
		Assert.IsEmpty(catalog.Descriptors);
	}

	[TestMethod]
	public void Register_ASubscriberThatThrowsAndNoReporter_StillReturnsTheHandle()
	{
		var catalog = new MutableCommandCatalog();

		catalog.CommandsChanged += (_, _) => throw new InvalidOperationException("The surface failed.");

		IDisposable handle = catalog.Register([Command("tools.first")]);

		handle.Dispose();

		Assert.IsEmpty(catalog.Descriptors);
	}

	[TestMethod]
	public void Register_AReporterThatThrows_IsDropped()
	{
		var catalog = new MutableCommandCatalog(_ => throw new InvalidOperationException("The reporter failed."));

		catalog.CommandsChanged += (_, _) => throw new InvalidOperationException("The surface failed.");

		IDisposable handle = catalog.Register([Command("tools.first")]);

		Assert.IsNotNull(handle);
	}

	[TestMethod]
	public void Register_AddsTheCommandsAfterThoseAlreadyThere_AndFindsThemById()
	{
		var catalog = new MutableCommandCatalog();

		CommandDescriptor first = Command("tools.first");
		CommandDescriptor second = Command("tools.second");

		catalog.Register([first]);
		catalog.Register([second]);

		Assert.AreSequenceEqual([first, second], catalog.Descriptors);
		Assert.IsTrue(catalog.TryGetDescriptor("tools.second", out CommandDescriptor? found));
		Assert.AreSame(second, found);
	}

	[TestMethod]
	public void Register_RaisesCommandsChangedWithTheAddedIdsAndTheContributor_AfterTheListIsVisible()
	{
		var catalog = new MutableCommandCatalog();

		List<CommandsChangedEventArgs> events = [];
		List<string> listedDuringEvent = [];

		catalog.CommandsChanged += (sender, e) =>
		{
			Assert.AreSame(catalog, sender);
			events.Add(e);
			listedDuringEvent.AddRange(Ids(catalog));
		};

		catalog.Register([Command("acme.first"), Command("acme.second")], contributor: "acme");

		CommandsChangedEventArgs changed = Assert.ContainsSingle(events);

		Assert.AreSequenceEqual(["acme.first", "acme.second"], changed.AddedIds);
		Assert.IsEmpty(changed.RemovedIds);
		Assert.IsEmpty(changed.ReplacedIds);
		Assert.AreEqual("acme", changed.Contributor);
		Assert.AreSequenceEqual(["acme.first", "acme.second"], listedDuringEvent);
	}

	[TestMethod]
	public void Register_WithoutAContributor_ReportsNull()
	{
		var catalog = new MutableCommandCatalog();
		CommandsChangedEventArgs? changed = null;

		catalog.CommandsChanged += (_, e) => changed = e;
		catalog.Register([Command("a.first")]);

		Assert.IsNotNull(changed);
		Assert.IsNull(changed.Contributor);
	}

	[TestMethod]
	public void Register_RaisesCommandsChangedOnTheCallingThread_OutsideItsLock()
	{
		var catalog = new MutableCommandCatalog();

		int eventThread = -1;
		bool anotherThreadRegistered = false;

		catalog.CommandsChanged += (_, e) =>
		{
			if (e.Contributor != "outer")
				return;

			eventThread = Environment.CurrentManagedThreadId;

			// A second thread that changes the catalog while this event runs waits forever if the event holds the lock.
			anotherThreadRegistered = Task.Run(() => catalog.Register([Command("inner.command")], "inner")).Wait(TimeSpan.FromSeconds(10));
		};

		catalog.Register([Command("outer.command")], "outer");

		Assert.AreEqual(Environment.CurrentManagedThreadId, eventThread);
		Assert.IsTrue(anotherThreadRegistered);
		Assert.AreSequenceEqual(["outer.command", "inner.command"], Ids(catalog));
	}

	[TestMethod]
	public void Register_AnEmptyList_RaisesNothingAndReturnsAHandleThatDoesNothing()
	{
		var catalog = new MutableCommandCatalog();
		int raised = 0;

		catalog.CommandsChanged += (_, _) => raised++;

		IDisposable handle = catalog.Register([]);
		handle.Dispose();

		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Dispose_RemovesExactlyTheCommandsOfItsRegistration_AndReportsThem()
	{
		var catalog = new MutableCommandCatalog();
		CommandDescriptor kept = Command("host.kept");

		catalog.Register([kept]);
		IDisposable plugin = catalog.Register([Command("acme.first"), Command("acme.second")], "acme");
		catalog.Register([Command("other.command")], "other");

		List<CommandsChangedEventArgs> events = [];

		catalog.CommandsChanged += (_, e) => events.Add(e);
		plugin.Dispose();

		Assert.AreSequenceEqual(["host.kept", "other.command"], Ids(catalog));
		Assert.IsFalse(catalog.TryGetDescriptor("acme.first", out _));
		Assert.IsTrue(catalog.TryGetDescriptor("host.kept", out CommandDescriptor? found));
		Assert.AreSame(kept, found);

		CommandsChangedEventArgs changed = Assert.ContainsSingle(events);

		Assert.IsEmpty(changed.AddedIds);
		Assert.AreSequenceEqual(["acme.first", "acme.second"], changed.RemovedIds);
		Assert.AreEqual("acme", changed.Contributor);
	}

	[TestMethod]
	public void Dispose_FreesTheIdsAndFormerIdsForAnotherRegistration()
	{
		var catalog = new MutableCommandCatalog();
		IDisposable first = catalog.Register([Command("acme.first").WithFormerIds("acme.old")]);

		first.Dispose();
		catalog.Register([Command("acme.first"), Command("acme.old")]);

		Assert.AreSequenceEqual(["acme.first", "acme.old"], Ids(catalog));
	}

	[TestMethod]
	public void Dispose_Twice_RemovesOnceAndRaisesOnce()
	{
		var catalog = new MutableCommandCatalog();

		IDisposable handle = catalog.Register([Command("a.first")]);
		List<CommandsChangedEventArgs> events = [];

		catalog.CommandsChanged += (_, e) => events.Add(e);

		handle.Dispose();
		catalog.Register([Command("a.first")]);
		handle.Dispose();

		Assert.HasCount(2, events);
		Assert.AreSequenceEqual(["a.first"], events[0].RemovedIds);
		Assert.AreSequenceEqual(["a.first"], events[1].AddedIds);
		Assert.AreSequenceEqual(["a.first"], Ids(catalog));
	}

	[TestMethod]
	public void Register_AnIdThatIsInTheCatalog_ThrowsAndChangesNothing()
	{
		var catalog = new MutableCommandCatalog();

		CommandDescriptor first = Command("a.first");
		int raised = 0;

		catalog.Register([first]);
		catalog.CommandsChanged += (_, _) => raised++;

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => catalog.Register([Command("b.second"), Command("a.first")]));

		Assert.Contains("a.first", exception.Message);
		Assert.AreEqual("descriptors", exception.ParamName);
		Assert.AreSequenceEqual([first], catalog.Descriptors);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Register_TwoCommandsWithOneId_Throws()
	{
		var catalog = new MutableCommandCatalog();

		Assert.ThrowsExactly<ArgumentException>(() => catalog.Register([Command("a.first"), Command("a.first")]));
		Assert.IsEmpty(catalog.Descriptors);
	}

	[TestMethod]
	public void Register_AFormerIdThatIsAnIdInTheCatalog_Throws()
	{
		var catalog = new MutableCommandCatalog();

		catalog.Register([Command("rooms.move")]);

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			catalog.Register([Command("rooms.rotate").WithFormerIds("rooms.move")])
		);

		Assert.Contains("rooms.move", exception.Message);
		Assert.AreSequenceEqual(["rooms.move"], Ids(catalog));
	}

	[TestMethod]
	public void Register_AnIdThatIsAFormerIdInTheCatalog_Throws()
	{
		var catalog = new MutableCommandCatalog();

		catalog.Register([Command("rooms.rotate").WithFormerIds("rooms.turn")]);

		Assert.ThrowsExactly<ArgumentException>(() => catalog.Register([Command("rooms.turn")]));
		Assert.AreSequenceEqual(["rooms.rotate"], Ids(catalog));
	}

	[TestMethod]
	public void Register_AFormerIdThatAnotherCommandHas_Throws()
	{
		var catalog = new MutableCommandCatalog();

		catalog.Register([Command("rooms.rotate").WithFormerIds("rooms.turn")]);

		Assert.ThrowsExactly<ArgumentException>(() => catalog.Register([Command("rooms.spin").WithFormerIds("rooms.turn")]));
	}

	[TestMethod]
	public void TryGetDescriptor_AFormerId_FindsTheCommandThatHasItNow()
	{
		var catalog = new MutableCommandCatalog();
		CommandDescriptor rotate = Command("rooms.rotate").WithFormerIds("rooms.turn");

		catalog.Register([rotate]);

		Assert.IsTrue(catalog.TryGetDescriptor("rooms.turn", out CommandDescriptor? found));
		Assert.AreSame(rotate, found);
	}

	[TestMethod]
	public void Register_InvalidArguments_Throw()
	{
		var catalog = new MutableCommandCatalog();

		Assert.ThrowsExactly<ArgumentNullException>(() => catalog.Register(null!));
		Assert.ThrowsExactly<ArgumentException>(() => catalog.Register([Command("a.first"), null!]));
		Assert.ThrowsExactly<ArgumentException>(() => catalog.Register([Command("a.first")], " "));
		Assert.ThrowsExactly<ArgumentNullException>(() => catalog.TryGetDescriptor(null!, out _));
		Assert.IsEmpty(catalog.Descriptors);
	}

	[TestMethod]
	public void Register_CopiesTheList()
	{
		var catalog = new MutableCommandCatalog();
		List<CommandDescriptor> descriptors = [Command("a.first")];

		catalog.Register(descriptors);
		descriptors.Add(Command("b.second"));

		Assert.AreSequenceEqual(["a.first"], Ids(catalog));
	}

	[TestMethod]
	public void Descriptors_ASnapshotAReaderHolds_DoesNotChangeWhenTheCatalogDoes()
	{
		var catalog = new MutableCommandCatalog();
		IDisposable handle = catalog.Register([Command("a.first")]);

		IReadOnlyList<CommandDescriptor> held = catalog.Descriptors;

		catalog.Register([Command("b.second")]);
		handle.Dispose();

		Assert.AreSequenceEqual(["a.first"], held.Select(descriptor => descriptor.Id));
		Assert.AreSequenceEqual(["b.second"], Ids(catalog));
		Assert.IsNotInstanceOfType<List<CommandDescriptor>>(held);
		Assert.IsNotInstanceOfType<CommandDescriptor[]>(held);
	}

	[TestMethod]
	public async Task ARunner_RunsACommandRegisteredAfterItsCreation_AndFindsNoneOnceTheHandleIsDisposed()
	{
		var catalog = new MutableCommandCatalog();
		var runner = new CommandRunner(catalog);

		IDisposable handle = catalog.Register([Command("acme.run")], "acme");

		CommandRunResult ran = await runner.RunAsync(TestCommands.Request("acme.run"));

		Assert.AreEqual(CommandRunOutcome.Completed, ran.Outcome);

		handle.Dispose();

		CommandRunResult refused = await runner.RunAsync(TestCommands.Request("acme.run"));

		Assert.AreEqual(CommandRunOutcome.NotFound, refused.Outcome);
	}

	[TestMethod]
	public async Task RegisterAndDispose_FromManyThreads_KeepTheListConsistent()
	{
		const int Contributors = 16;
		const int Rounds = 50;

		var catalog = new MutableCommandCatalog();
		CommandDescriptor permanent = Command("host.permanent");

		int added = 0;
		int removed = 0;
		int listsWithDuplicates = 0;

		catalog.Register([permanent]);

		catalog.CommandsChanged += (_, e) =>
		{
			Interlocked.Add(ref added, e.AddedIds.Count);
			Interlocked.Add(ref removed, e.RemovedIds.Count);

			string[] ids = [.. catalog.Descriptors.Select(descriptor => descriptor.Id)];

			if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
				Interlocked.Increment(ref listsWithDuplicates);
		};

		await Task.WhenAll(
			Enumerable
				.Range(0, Contributors)
				.Select(contributor =>
					Task.Run(() =>
					{
						for (int round = 0; round < Rounds; round++)
						{
							IDisposable handle = catalog.Register(
								[Command($"c{contributor}.one"), Command($"c{contributor}.two")],
								$"c{contributor}"
							);

							Assert.IsTrue(catalog.TryGetDescriptor($"c{contributor}.one", out _));

							handle.Dispose();
							handle.Dispose();
						}
					})
				)
		);

		Assert.AreSequenceEqual([permanent], catalog.Descriptors);
		Assert.AreEqual(0, listsWithDuplicates);
		Assert.AreEqual(Contributors * Rounds * 2, added);
		Assert.AreEqual(Contributors * Rounds * 2, removed);
	}
}
