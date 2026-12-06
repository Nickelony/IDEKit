using Microsoft.Extensions.Logging;
using Nickelony.Testing;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the comforts of a remap surface: reload, creation from a document, unchanged applies,
/// conflict owners and one-binding helpers.
/// </summary>
public partial class KeyBindingServiceTests
{
	private static readonly KeyChord s_f6 = new(new KeyStroke(KeyCode.F6, KeyModifiers.None));
	private static readonly KeyChord s_controlS = new(new KeyStroke(KeyCode.S, KeyModifiers.Control));

	private static async Task<KeyBindingService> CreateServiceOverAsync(IKeyBindingOverrideStore store, KeyBindingServiceOptions? options = null) =>
		await KeyBindingService.CreateAsync(CreateCatalog(), store, options);

	private static async Task<KeyBindingOutcome> ReloadInvalidAsync()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());
		KeyBindingService service = await CreateServiceOverAsync(store);

		store.Next = new KeyBindingOverrides { Version = 99 };

		return await service.ReloadAsync();
	}

	[TestMethod]
	public async Task ReloadAsync_ReadsTheStoreAgain_PublishesTheNewBindingsAndRaisesOneNotificationForAllCommands()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());

		KeyBindingService service = await CreateServiceOverAsync(store);
		List<BindingsChangedEventArgs> raised = [];

		service.BindingsChanged += (_, e) => raised.Add(e);

		store.Next = CreateOverrides(TestCommand.Save, ("F6", (int)KeyModifiers.None));

		KeyBindingOutcome outcome = await service.ReloadAsync();

		Assert.AreEqual(KeyBindingOutcome.Succeeded, outcome);
		Assert.AreEqual(2, store.LoadCount);
		Assert.AreEqual(0, store.SaveCount, "The document the store returned is the one the service holds, so nothing is written back.");
		Assert.AreEqual(new KeyStroke(KeyCode.F6, KeyModifiers.None), service.GetBindings(TestCommand.Save)[0].Strokes[0]);
		Assert.HasCount(1, raised);
		Assert.IsTrue(raised[0].AffectsAllCommands);
	}

	[TestMethod]
	public async Task ReloadAsync_OfADocumentThatCannotBeApplied_KeepsTheStateAndRaisesNothing()
	{
		var store = new ScriptedOverrideStore(CreateOverrides(TestCommand.Save, ("F6", (int)KeyModifiers.None)));

		KeyBindingService service = await CreateServiceOverAsync(store);
		int raised = 0;

		service.BindingsChanged += (_, _) => raised++;

		store.Next = new KeyBindingOverrides { Version = 99 };

		Assert.AreEqual(KeyBindingOutcome.InvalidOverrides, await service.ReloadAsync());

		store.Next = CreateOverrides(TestCommand.Save, ("F7", (int)KeyModifiers.None), ("F7", (int)KeyModifiers.None));
		store.Next.Entries.Add(CreateOverrides(TestCommand.Save, ("F8", (int)KeyModifiers.None)).Entries[0]);

		Assert.AreEqual(KeyBindingOutcome.InvalidOverrides, await service.ReloadAsync());
		Assert.AreEqual(0, raised);
		Assert.AreEqual(s_f6, service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task ReloadAsync_OfAStoreThatCannotReadItsDocument_KeepsTheStateAndRaisesNothing()
	{
		var store = new ScriptedOverrideStore(CreateOverrides(TestCommand.Save, ("F6", (int)KeyModifiers.None)));

		KeyBindingService service = await CreateServiceOverAsync(store);
		int raised = 0;

		service.BindingsChanged += (_, _) => raised++;

		store.LoadFailure = new InvalidDataException("The file is not an override document.");

		KeyBindingOutcome refused = await service.ReloadAsync();

		store.LoadFailure = null;
		store.Next = CreateOverrides(TestCommand.Save, ("F7", (int)KeyModifiers.None));

		KeyBindingOutcome fixedReload = await service.ReloadAsync();

		Assert.AreEqual(KeyBindingOutcome.InvalidOverrides, refused);
		Assert.AreEqual(1, raised, "Only the reload that applied a document raised the notification.");
		Assert.AreEqual(KeyBindingOutcome.Succeeded, fixedReload);
		Assert.AreEqual(new KeyStroke(KeyCode.F7, KeyModifiers.None), service.GetBindings(TestCommand.Save)[0].Strokes[0]);
	}

	[TestMethod]
	public async Task ReloadAsync_OfADocumentThatCannotBeApplied_LogsTheReasonOnceAsAWarning()
	{
		var logger = new RecordingLogger();
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store, logger: logger);

		store.Next = new KeyBindingOverrides { Version = 99 };

		Assert.AreEqual(KeyBindingOutcome.InvalidOverrides, await service.ReloadAsync());

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(logger.Entries.Where(candidate => candidate.EventId.Id == 4009));

		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.Contains("99", entry.Message);
	}

	[TestMethod]
	public async Task ReloadAsync_OfAStoreThatCannotReadItsDocument_LogsItsMessageOnceAsAWarning()
	{
		var logger = new RecordingLogger();
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store, logger: logger);

		store.LoadFailure = new InvalidDataException("The file is not an override document.");

		Assert.AreEqual(KeyBindingOutcome.InvalidOverrides, await service.ReloadAsync());

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(logger.Entries.Where(candidate => candidate.EventId.Id == 4009));

		Assert.Contains("The file is not an override document.", entry.Message);
	}

	[TestMethod]
	public async Task ReloadAsync_OfADocumentThatIsApplied_LogsNoRefusal()
	{
		var logger = new RecordingLogger();
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store, logger: logger);

		store.Next = CreateOverrides(TestCommand.Save, ("F6", (int)KeyModifiers.None));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ReloadAsync());
		Assert.IsEmpty(logger.Entries.Where(candidate => candidate.EventId.Id == 4009));
	}

	[TestMethod]
	public async Task CreateAsync_OfAStoreThatThrowsItsOwnInvalidDataOrIOException_PassesTheExceptionThrough()
	{
		InvalidDataException unreadable = new("The file is not an override document.");
		IOException locked = new("The file is locked.");

		var unreadableStore = new ScriptedOverrideStore(new KeyBindingOverrides()) { LoadFailure = unreadable };
		var lockedStore = new ScriptedOverrideStore(new KeyBindingOverrides()) { LoadFailure = locked };

		InvalidDataException first = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
			KeyBindingService.CreateAsync(CreateCatalog(), unreadableStore)
		);

		IOException second = await Assert.ThrowsExactlyAsync<IOException>(() => KeyBindingService.CreateAsync(CreateCatalog(), lockedStore));

		Assert.AreSame(unreadable, first);
		Assert.AreSame(locked, second);
	}

	[TestMethod]
	public void Create_OverADocumentWithAHole_ThrowsInvalidDataForEachPlaceOfTheGraph()
	{
		var nullStroke = new KeyBindingOverrides();
		var nullBinding = new KeyBindingOverrides();
		var nullCommandId = new KeyBindingOverrides();

		nullStroke.Entries.Add(
			new KeyBindingOverrideEntry
			{
				CommandId = nameof(TestCommand.Save),
				Bindings = [new KeyBindingOverrideChord { Strokes = [null!] }],
			}
		);

		nullBinding.Entries.Add(new KeyBindingOverrideEntry { CommandId = nameof(TestCommand.Save), Bindings = [null!] });
		nullCommandId.Entries.Add(new KeyBindingOverrideEntry { CommandId = null!, Bindings = [] });

		foreach (KeyBindingOverrides document in new[] { nullStroke, nullBinding, nullCommandId })
			Assert.ThrowsExactly<InvalidDataException>(() => KeyBindingService.Create(CreateCatalog(), new RecordingOverrideStore(), document));
	}

	[TestMethod]
	public void Create_ANullCatalogStoreOrDocument_StillThrowsArgumentNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyBindingService.Create(null!, new RecordingOverrideStore(), new KeyBindingOverrides()));
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyBindingService.Create(CreateCatalog(), null!, new KeyBindingOverrides()));
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyBindingService.Create(CreateCatalog(), new RecordingOverrideStore(), null!));
	}

	[TestMethod]
	public async Task ReloadAsync_OfAStoreThatFailsInAnotherWay_PropagatesTheException()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());

		KeyBindingService service = await CreateServiceOverAsync(store);

		store.LoadFailure = new IOException("The disk is gone.");

		await Assert.ThrowsExactlyAsync<IOException>(() => service.ReloadAsync());
	}

	[TestMethod]
	public async Task ReloadAsync_WithACanceledToken_ReportsCanceled()
	{
		KeyBindingService service = await CreateServiceOverAsync(new ScriptedOverrideStore(new KeyBindingOverrides()));
		Assert.AreEqual(KeyBindingOutcome.Canceled, await service.ReloadAsync(new CancellationToken(canceled: true)));
	}

	[TestMethod]
	public async Task ReloadAsyncAndValidateDetailed_ThroughTheInterface_ReachTheService()
	{
		IKeyBindingService service = await CreateServiceOverAsync(new ScriptedOverrideStore(new KeyBindingOverrides()));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ReloadAsync());
		Assert.AreEqual(KeyBindingOutcome.Succeeded, service.ValidateDetailed(TestCommand.Save, [s_f6]).Outcome);
	}

	[TestMethod]
	public void Create_OverAnApplicableDocument_AppliesItWithoutReadingTheStore()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());

		var service = KeyBindingService.Create(CreateCatalog(), store, CreateOverrides(TestCommand.Save, ("F6", (int)KeyModifiers.None)));

		Assert.AreSequenceEqual([s_f6], [.. service.GetBindings(TestCommand.Save)]);
		Assert.AreEqual(0, store.LoadCount);
		Assert.AreEqual(0, store.SaveCount);
	}

	[TestMethod]
	public void Create_OverADocumentThatCannotBeApplied_ThrowsForEachKindOfRejection()
	{
		var version = new KeyBindingOverrides { Version = 99 };
		var malformed = new KeyBindingOverrides { Entries = null! };

		KeyBindingOverrides duplicate = CreateOverrides(TestCommand.Save, ("F6", (int)KeyModifiers.None));
		duplicate.Entries.Add(duplicate.Entries[0].Clone());

		InvalidDataException unsupported = Assert.ThrowsExactly<InvalidDataException>(() =>
			KeyBindingService.Create(CreateCatalog(), new RecordingOverrideStore(), version)
		);

		InvalidDataException invalid = Assert.ThrowsExactly<InvalidDataException>(() =>
			KeyBindingService.Create(CreateCatalog(), new RecordingOverrideStore(), malformed)
		);

		InvalidDataException repeated = Assert.ThrowsExactly<InvalidDataException>(() =>
			KeyBindingService.Create(CreateCatalog(), new RecordingOverrideStore(), duplicate)
		);

		Assert.Contains("99", unsupported.Message);
		Assert.Contains("entry list", invalid.Message);
		Assert.IsFalse(string.IsNullOrWhiteSpace(repeated.Message));
	}

	[TestMethod]
	public async Task Create_AfterARejectedDocumentOverAnEmptyOne_SavesTheLaterRebindingsThroughTheStore()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());

		Assert.ThrowsExactly<InvalidDataException>(() => KeyBindingService.Create(CreateCatalog(), store, new KeyBindingOverrides { Version = 99 }));

		var service = KeyBindingService.Create(CreateCatalog(), store, new KeyBindingOverrides());

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [s_f6]));
		Assert.AreEqual(1, store.SaveCount);
		Assert.AreSequenceEqual([s_f6], [.. service.GetBindings(TestCommand.Save)]);
	}

	[TestMethod]
	public void Create_TheHostChangesTheDocumentAfterwards_TheServiceKeepsItsOwnCopy()
	{
		KeyBindingOverrides document = CreateOverrides(TestCommand.Save, ("F6", (int)KeyModifiers.None));

		var service = KeyBindingService.Create(CreateCatalog(), new RecordingOverrideStore(), document);

		document.Entries.Clear();

		Assert.AreSequenceEqual([s_f6], [.. service.GetBindings(TestCommand.Save)]);
	}

	[TestMethod]
	public void Create_NullArguments_Throw()
	{
		var store = new RecordingOverrideStore();
		var document = new KeyBindingOverrides();

		Assert.ThrowsExactly<ArgumentNullException>(() => KeyBindingService.Create(null!, store, document));
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyBindingService.Create(CreateCatalog(), null!, document));
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyBindingService.Create(CreateCatalog(), store, null!));
	}

	[TestMethod]
	public async Task CreateAsync_OverAStoreThatCannotReadItsDocument_PropagatesTheException()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides())
		{
			LoadFailure = new InvalidDataException("The file is not an override document."),
		};

		await Assert.ThrowsExactlyAsync<InvalidDataException>(() => KeyBindingService.CreateAsync(CreateCatalog(), store));
	}

	[TestMethod]
	public async Task CreateAsync_ACanceledTokenBeforeTheCallOverAStoreThatIgnoresIt_ThrowsWithoutLoading()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			KeyBindingService.CreateAsync(CreateCatalog(), store, cancellationToken: new CancellationToken(canceled: true))
		);

		Assert.AreEqual(0, store.LoadCount);
	}

	[TestMethod]
	public async Task ApplyAsync_OfTheCurrentBindings_WritesAndNotifiesByDefault_AndNeitherWithTheOption()
	{
		var plainStore = new ScriptedOverrideStore(new KeyBindingOverrides());

		KeyBindingService plain = await CreateServiceOverAsync(plainStore);
		int plainRaised = 0;

		plain.BindingsChanged += (_, _) => plainRaised++;

		var quietStore = new ScriptedOverrideStore(new KeyBindingOverrides());

		KeyBindingService quiet = await CreateServiceOverAsync(quietStore, new KeyBindingServiceOptions { SuppressUnchangedApply = true });
		int quietRaised = 0;

		quiet.BindingsChanged += (_, _) => quietRaised++;

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await plain.ApplyAsync(TestCommand.Save, [s_controlS]));
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await quiet.ApplyAsync(TestCommand.Save, [s_controlS]));

		Assert.AreEqual(1, plainStore.SaveCount);
		Assert.AreEqual(1, plainRaised);
		Assert.AreEqual(0, quietStore.SaveCount);
		Assert.AreEqual(0, quietRaised);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await quiet.ApplyAsync(TestCommand.Save, [s_f6]));
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await quiet.ApplyAsync(TestCommand.Save, [s_f6]));

		Assert.AreEqual(1, quietStore.SaveCount, "Only the apply that changed a binding writes.");
		Assert.AreEqual(1, quietRaised);
	}

	[TestMethod]
	public async Task ApplyAsync_WithTheOption_StillWritesWhenAReplaceTakesAChordFromAnotherCommand()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());
		KeyBindingService service = await CreateServiceOverAsync(store, new KeyBindingServiceOptions { SuppressUnchangedApply = true });

		KeyBindingOutcome outcome = await service.ApplyAsync(
			TestCommand.Save,
			[s_controlS, new KeyChord(new KeyStroke(KeyCode.Z, KeyModifiers.Control))],
			KeyBindingConflictPolicy.Replace
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, outcome);
		Assert.AreEqual(1, store.SaveCount);
		Assert.IsEmpty(service.GetBindings(TestCommand.Undo));
	}

	[TestMethod]
	public void ValidateDetailed_OfAChordAnotherCommandOwns_NamesTheOwnerAndTheChord()
	{
		KeyBindingService service = CreateService();
		var owned = new KeyChord(new KeyStroke(KeyCode.Z, KeyModifiers.Control));

		KeyBindingValidationResult result = service.ValidateDetailed(TestCommand.Save, [owned]);

		Assert.AreEqual(KeyBindingOutcome.Conflict, result.Outcome);
		Assert.AreEqual(TestCommand.Undo, result.ConflictingCommandId);
		Assert.AreEqual(owned, result.ConflictingChord);
	}

	[TestMethod]
	public void ValidateDetailed_OfAFreeChord_NamesNoOwner_AndValidateAgrees()
	{
		KeyBindingService service = CreateService();

		KeyBindingValidationResult free = service.ValidateDetailed(TestCommand.Save, [s_f6]);
		KeyBindingValidationResult unknown = service.ValidateDetailed(TestCommand.None, [s_f6]);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, free.Outcome);
		Assert.IsNull(free.ConflictingCommandId);
		Assert.AreEqual(KeyBindingOutcome.UnknownCommand, unknown.Outcome);
		Assert.AreEqual(service.Validate(TestCommand.None, [s_f6]), unknown.Outcome);
	}

	[TestMethod]
	public void ValidateDetailed_WithTheReplacePolicy_NamesNoOwnerForAnAcceptedProposal()
	{
		KeyBindingService service = CreateService();

		KeyBindingValidationResult result = service.ValidateDetailed(
			TestCommand.Save,
			[new KeyChord(new KeyStroke(KeyCode.Z, KeyModifiers.Control))],
			KeyBindingConflictPolicy.Replace
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, result.Outcome);
		Assert.IsNull(result.ConflictingCommandId);
	}

	[TestMethod]
	public async Task AddBindingAsync_AppendsTheChord_AndAnExistingChordIsANoOp()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());
		KeyBindingService service = await CreateServiceOverAsync(store);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.AddBindingAsync(TestCommand.Save, s_f6));
		Assert.AreSequenceEqual([s_controlS, s_f6], [.. service.GetBindings(TestCommand.Save)]);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.AddBindingAsync(TestCommand.Save, s_f6));
		Assert.AreEqual(1, store.SaveCount, "A chord the command already has changes nothing.");
	}

	[TestMethod]
	public async Task AddBindingAsync_OfAChordAnotherCommandOwns_ReportsTheConflict()
	{
		KeyBindingService service = CreateService();

		KeyBindingOutcome rejected = await service.AddBindingAsync(TestCommand.Save, new KeyChord(new KeyStroke(KeyCode.Z, KeyModifiers.Control)));

		Assert.AreEqual(KeyBindingOutcome.Conflict, rejected);
		Assert.HasCount(1, service.GetBindings(TestCommand.Save));
	}

	[TestMethod]
	public async Task RemoveBindingAsync_DropsTheChord_AndTheLastOneUnbindsTheCommand()
	{
		KeyBindingService service = CreateService();

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.AddBindingAsync(TestCommand.Save, s_f6));
		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.RemoveBindingAsync(TestCommand.Save, s_controlS));
		Assert.AreSequenceEqual([s_f6], [.. service.GetBindings(TestCommand.Save)]);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.RemoveBindingAsync(TestCommand.Save, s_f6));
		Assert.IsEmpty(service.GetBindings(TestCommand.Save));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.RemoveBindingAsync(TestCommand.Save, s_f6), "An absent chord is a no-op.");
	}

	[TestMethod]
	public async Task TheHelpers_RejectNullArgumentsAndAnUninitializedChord()
	{
		KeyBindingService service = CreateService();

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => KeyBindingServiceExtensions.AddBindingAsync(null!, TestCommand.Save, s_f6));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => service.AddBindingAsync(null!, s_f6));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => service.AddBindingAsync(TestCommand.Save, default));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => KeyBindingServiceExtensions.RemoveBindingAsync(null!, TestCommand.Save, s_f6));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => service.RemoveBindingAsync(null!, s_f6));
	}
}
