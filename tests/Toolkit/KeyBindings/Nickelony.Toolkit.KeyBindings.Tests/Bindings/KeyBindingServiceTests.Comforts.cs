using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the comforts of a remap surface: reload, creation with a result, unchanged applies, conflict owners and one-binding helpers.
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
	public async Task ReloadAsync_WithACanceledToken_ReportsCanceled()
	{
		KeyBindingService service = await CreateServiceOverAsync(new ScriptedOverrideStore(new KeyBindingOverrides()));
		Assert.AreEqual(KeyBindingOutcome.Canceled, await service.ReloadAsync(new CancellationToken(canceled: true)));
	}

	[TestMethod]
	public async Task ReloadAsync_ThroughTheInterfaceOfAServiceThatDoesNotReload_Throws()
	{
		IKeyBindingService service = new StubKeyBindingService();
		await Assert.ThrowsExactlyAsync<NotSupportedException>(() => service.ReloadAsync());
	}

	[TestMethod]
	public async Task CreateOrReportAsync_OverAnApplicableDocument_ReturnsTheService()
	{
		KeyBindingServiceCreateResult result = await KeyBindingService.CreateOrReportAsync(CreateCatalog(), new ScriptedOverrideStore(new KeyBindingOverrides()));

		Assert.AreEqual(KeyBindingServiceCreateOutcome.Created, result.Outcome);
		Assert.IsNotNull(result.Service);
		Assert.IsNull(result.Message);
	}

	[TestMethod]
	public async Task CreateOrReportAsync_OverADocumentThatCannotBeApplied_ReportsWhyInsteadOfThrowing()
	{
		KeyBindingServiceCreateResult version = await KeyBindingService.CreateOrReportAsync(
			CreateCatalog(),
			new ScriptedOverrideStore(new KeyBindingOverrides { Version = 99 })
		);

		var malformed = new KeyBindingOverrides { Entries = null! };
		KeyBindingServiceCreateResult nulls = await KeyBindingService.CreateOrReportAsync(CreateCatalog(), new ScriptedOverrideStore(malformed));

		Assert.AreEqual(KeyBindingServiceCreateOutcome.Rejected, version.Outcome);
		Assert.IsNull(version.Service);
		Assert.IsInstanceOfType<NotSupportedException>(version.Exception);

		StringAssert.Contains(version.Message, "99");
		Assert.AreEqual(KeyBindingServiceCreateOutcome.Rejected, nulls.Outcome);
	}

	[TestMethod]
	public async Task CreateOrReportAsync_WithACanceledToken_ReportsCanceled()
	{
		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();
		var store = new CancellingOverrideStore();

		KeyBindingServiceCreateResult result = await KeyBindingService.CreateOrReportAsync(CreateCatalog(), store, cancellationToken: canceled.Token);

		Assert.AreEqual(KeyBindingServiceCreateOutcome.Canceled, result.Outcome);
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

		KeyBindingOutcome outcome = await service.ApplyAsync(TestCommand.Save, [s_controlS, new KeyChord(new KeyStroke(KeyCode.Z, KeyModifiers.Control))], KeyBindingConflictPolicy.Replace);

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

	// A host's own implementation of the interface, which has no reload and no detailed validation of its own.
	private sealed class StubKeyBindingService : IKeyBindingService
	{
		public event EventHandler<BindingsChangedEventArgs>? BindingsChanged
		{
			add { }
			remove { }
		}

		public IReadOnlySet<string> Contexts { get; } = new HashSet<string>();

		public bool TryGetCommandId(KeyChord keyChord, string? context, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? commandId)
		{
			commandId = null;
			return false;
		}

		public bool IsChordPrefix(KeyChord keyChord, string? context, Func<string, bool> commandPredicate) => false;

		public IReadOnlyList<KeyChord> GetBindings(string commandId) => [];

		public string GetDisplayText(string commandId, string fallbackDisplayText = "") => fallbackDisplayText;

		public KeyBindingOutcome Validate(string commandId, IReadOnlyList<KeyChord> bindings, KeyBindingConflictPolicy conflictPolicy) =>
			KeyBindingOutcome.Conflict;

		public Task<KeyBindingOutcome> ApplyAsync(
			string commandId,
			IReadOnlyList<KeyChord> bindings,
			KeyBindingConflictPolicy conflictPolicy,
			CancellationToken cancellationToken
		)
		{
			return Task.FromResult(KeyBindingOutcome.Succeeded);
		}

		public Task<KeyBindingOutcome> ResetAsync(string commandId, CancellationToken cancellationToken) =>
			Task.FromResult(KeyBindingOutcome.Succeeded);

		public Task<KeyBindingOutcome> ResetAllAsync(CancellationToken cancellationToken) => Task.FromResult(KeyBindingOutcome.Succeeded);
	}

	private sealed class CancellingOverrideStore : IKeyBindingOverrideStore
	{
		public Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken) => Task.FromCanceled<KeyBindingOverrides>(cancellationToken);
		public Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken) => Task.FromResult(true);
	}
}
