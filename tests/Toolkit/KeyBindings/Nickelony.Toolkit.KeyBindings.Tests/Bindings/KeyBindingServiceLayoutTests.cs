using System.Runtime.CompilerServices;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;
using Nickelony.Toolkit.KeyBindings.Testing;
using Nickelony.Toolkit.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the key binding service under a keyboard layout: the conflict rule that pairs a stroke by position
/// with the stroke by character of its key, the read-only collision query, the shortcut text, and the rebuild
/// that a layout change causes.
/// </summary>
[TestClass]
public sealed class KeyBindingServiceLayoutTests
{
	private static KeyStroke Position(KeyCode key, KeyModifiers modifiers = KeyModifiers.Control) => new(key, modifiers, KeyStrokeKind.Position);

	private static KeyStroke Character(KeyCode key, KeyModifiers modifiers = KeyModifiers.Control) => new(key, modifiers);

	private static KeyBindingDescriptor Describe(string commandId, params KeyChord[] defaults) =>
		new(commandId, KeyBindingRemappingPolicy.Remappable, defaults);

	private static KeyBindingDescriptor DescribeIn(string context, string commandId, params KeyChord[] defaults) =>
		new(commandId, KeyBindingRemappingPolicy.Remappable, defaults) { Context = context };

	private static KeyBindingService Create(
		KeyBindingCatalog catalog,
		FakeKeyboard? keyboard = null,
		KeyBindingOverrides? overrides = null,
		RecordingOverrideStore? store = null,
		KeyBindingServiceOptions? options = null
	)
	{
		KeyBindingServiceOptions withSource = (options ?? KeyBindingServiceOptions.Default) with { LayoutSource = keyboard };

		return KeyBindingService.Create(
			catalog,
			overridesStore: store ?? new RecordingOverrideStore(),
			initialOverrides: overrides ?? new KeyBindingOverrides(),
			options: withSource
		);
	}

	/// <summary>
	/// The place Z holds Z on QWERTY, W on AZERTY and Y on QWERTZ, so the proposal Control+[Z]
	/// collides with a different key on each layout.
	/// </summary>
	[TestMethod]
	[DataRow("Qwerty", KeyCode.Z, KeyBindingOutcome.Conflict)]
	[DataRow("Qwerty", KeyCode.W, KeyBindingOutcome.Succeeded)]
	[DataRow("Qwerty", KeyCode.Y, KeyBindingOutcome.Succeeded)]
	[DataRow("Azerty", KeyCode.Z, KeyBindingOutcome.Succeeded)]
	[DataRow("Azerty", KeyCode.W, KeyBindingOutcome.Conflict)]
	[DataRow("Azerty", KeyCode.Y, KeyBindingOutcome.Succeeded)]
	[DataRow("Qwertz", KeyCode.Z, KeyBindingOutcome.Succeeded)]
	[DataRow("Qwertz", KeyCode.W, KeyBindingOutcome.Succeeded)]
	[DataRow("Qwertz", KeyCode.Y, KeyBindingOutcome.Conflict)]
	public void Validate_AProposalByPosition_ConflictsWithTheKeyThatTheActiveLayoutGivesThePlace(
		string layoutName,
		KeyCode other,
		KeyBindingOutcome expected
	)
	{
		var catalog = new KeyBindingCatalog([Describe("Other", Character(other)), Describe("Proposal", Character(KeyCode.F9, KeyModifiers.None))]);
		KeyBindingService service = Create(catalog, new FakeKeyboard(GetLayout(layoutName)));

		Assert.AreEqual(expected, service.Validate("Proposal", [new KeyChord(Position(KeyCode.Z))]));
	}

	[TestMethod]
	public void ValidateDetailed_AConflictUnderTheLayout_NamesTheOwnerAndTheProposedChord()
	{
		var catalog = new KeyBindingCatalog([Describe("Find", Character(KeyCode.W)), Describe("Proposal", Character(KeyCode.F9, KeyModifiers.None))]);
		KeyBindingService service = Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty));

		var proposed = new KeyChord(Position(KeyCode.Z));

		KeyBindingValidationResult result = service.ValidateDetailed("Proposal", [proposed]);

		Assert.AreEqual(KeyBindingOutcome.Conflict, result.Outcome);
		Assert.AreEqual("Find", result.ConflictingCommandId);
		Assert.AreEqual(proposed, result.ConflictingChord);
	}

	[TestMethod]
	public void Validate_AProposalByCharacter_ConflictsWithABindingByPositionUnderTheLayout()
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Position(KeyCode.Z)), Describe("Proposal", Character(KeyCode.F9, KeyModifiers.None))]);

		Assert.AreEqual(
			KeyBindingOutcome.Conflict,
			Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty)).Validate("Proposal", [new KeyChord(Character(KeyCode.W))])
		);

		Assert.AreEqual(
			KeyBindingOutcome.Succeeded,
			Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty)).Validate("Proposal", [new KeyChord(Character(KeyCode.Z))])
		);
	}

	/// <summary>
	/// Two places that a layout maps to one key are two places, so a conflict between them would be false.
	/// </summary>
	[TestMethod]
	public void Validate_TwoPlacesThatTheLayoutMapsToOneKey_DoNotConflict()
	{
		var catalog = new KeyBindingCatalog([Describe("First", Position(KeyCode.Q)), Describe("Proposal", Character(KeyCode.F9, KeyModifiers.None))]);
		KeyBindingService service = Create(catalog, new FakeKeyboard(TestKeyLayouts.TwoPlacesOneKey));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, service.Validate("Proposal", [new KeyChord(Position(KeyCode.A))]));
		Assert.AreEqual(KeyBindingOutcome.Conflict, service.Validate("Proposal", [new KeyChord(Position(KeyCode.Q))]));
	}

	[TestMethod]
	public void Validate_AChordWhosePrefixPairsWithABoundChord_IsAPrefixConflictUnderTheLayoutOnly()
	{
		var catalog = new KeyBindingCatalog([
			Describe("Short", Character(KeyCode.W)),
			Describe("Proposal", Character(KeyCode.F9, KeyModifiers.None)),
		]);

		var longer = new KeyChord(Position(KeyCode.Z), Character(KeyCode.S));

		Assert.AreEqual(KeyBindingOutcome.PrefixConflict, Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty)).Validate("Proposal", [longer]));
		Assert.AreEqual(KeyBindingOutcome.Succeeded, Create(catalog, new FakeKeyboard(TestKeyLayouts.Qwerty)).Validate("Proposal", [longer]));
	}

	[TestMethod]
	public void Validate_AProposedChordThatIsAPrefixOfABoundChordUnderTheLayout_IsAPrefixConflict()
	{
		var catalog = new KeyBindingCatalog([
			Describe("Longer", new KeyChord(Character(KeyCode.W), Character(KeyCode.S))),
			Describe("Proposal", Character(KeyCode.F9, KeyModifiers.None)),
		]);

		Assert.AreEqual(
			KeyBindingOutcome.PrefixConflict,
			Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty)).Validate("Proposal", [new KeyChord(Position(KeyCode.Z))])
		);
	}

	/// <summary>A service with no layout source reads US QWERTY, under which a place names its own key.</summary>
	[TestMethod]
	public void Validate_WithNoLayoutSource_ReadsUsQwerty()
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Character(KeyCode.Z)), Describe("Proposal", Character(KeyCode.F9, KeyModifiers.None))]);
		KeyBindingService service = Create(catalog);

		Assert.AreEqual(KeyBindingOutcome.Conflict, service.Validate("Proposal", [new KeyChord(Position(KeyCode.Z))]));
		Assert.AreEqual(KeyBindingOutcome.Succeeded, service.Validate("Proposal", [new KeyChord(Position(KeyCode.W))]));
	}

	[TestMethod]
	public async Task ApplyAsync_AConflictingProposalUnderTheLayout_IsRefusedAndLeavesTheBindingsAlone()
	{
		var store = new RecordingOverrideStore();
		var catalog = new KeyBindingCatalog([Describe("Find", Character(KeyCode.W)), Describe("Proposal", Character(KeyCode.F9, KeyModifiers.None))]);

		KeyBindingService service = Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty), store: store);

		Assert.AreEqual(KeyBindingOutcome.Conflict, await service.ApplyAsync("Proposal", [new KeyChord(Position(KeyCode.Z))]));

		Assert.AreEqual(0, store.SaveCount);
		Assert.AreSequenceEqual([new KeyChord(Character(KeyCode.W))], [.. service.GetBindings("Find")]);
	}

	/// <summary>
	/// Replace takes a claim away from its owner in the owner's own spelling: the proposal Control+[Z]
	/// shadows no catalog default that is spelled Control+W, so the owner gives it up through an entry
	/// of its own and the proposal then wins the dispatch.
	/// </summary>
	[TestMethod]
	public async Task ApplyAsync_ReplaceOverACatalogDefaultThatTheLayoutMakesCollide_TakesTheDefaultFromItsOwner()
	{
		var catalog = new KeyBindingCatalog([
			Describe("Find", Character(KeyCode.W), Character(KeyCode.F, KeyModifiers.Alt)),
			Describe("Proposal", Character(KeyCode.F9, KeyModifiers.None)),
		]);

		KeyBindingService service = Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty));
		var proposed = new KeyChord(Position(KeyCode.Z));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync("Proposal", [proposed], KeyBindingConflictPolicy.Replace));

		Assert.AreSequenceEqual([proposed], [.. service.GetBindings("Proposal")]);
		Assert.AreSequenceEqual([new KeyChord(Character(KeyCode.F, KeyModifiers.Alt))], [.. service.GetBindings("Find")]);
	}

	/// <summary>
	/// A command that holds Control+[Z] loses that stroke, and not a stroke by character that it never held.
	/// </summary>
	[TestMethod]
	public async Task ApplyAsync_ReplaceOverAnOverrideByPosition_RemovesTheStrokeTheOwnerHolds()
	{
		var catalog = new KeyBindingCatalog([Describe("Find", Character(KeyCode.F)), Describe("Proposal", Character(KeyCode.F9, KeyModifiers.None))]);
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(KeyBindingOverrideCodec.CreateEntry("Find", [new KeyChord(Position(KeyCode.Z)), new KeyChord(Character(KeyCode.G))]));

		KeyBindingService service = Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty), overrides);

		Assert.AreEqual(
			KeyBindingOutcome.Succeeded,
			await service.ApplyAsync("Proposal", [new KeyChord(Character(KeyCode.W))], KeyBindingConflictPolicy.Replace)
		);

		Assert.AreSequenceEqual([new KeyChord(Character(KeyCode.G))], [.. service.GetBindings("Find")]);
		Assert.AreSequenceEqual([new KeyChord(Character(KeyCode.W))], [.. service.GetBindings("Proposal")]);
	}

	[TestMethod]
	public void GetLayoutCollisions_TwoBindingsThatTheLayoutMakesNameOneKey_AreReportedWithBothChordsAsSpelled()
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Position(KeyCode.Z)), Describe("Find", Character(KeyCode.W))]);
		var keyboard = new FakeKeyboard(TestKeyLayouts.Qwerty);

		KeyBindingService service = Create(catalog, keyboard);

		Assert.IsEmpty(service.GetLayoutCollisions());

		keyboard.Switch(TestKeyLayouts.Azerty);

		KeyBindingLayoutCollision collision = Assert.ContainsSingle(service.GetLayoutCollisions());

		Assert.AreEqual("Find", collision.FirstCommandId);
		Assert.AreEqual(new KeyChord(Character(KeyCode.W)), collision.FirstChord);
		Assert.AreEqual("Undo", collision.SecondCommandId);
		Assert.AreEqual(new KeyChord(Position(KeyCode.Z)), collision.SecondChord);
	}

	[TestMethod]
	public void GetLayoutCollisions_TheBindingsOfOneCommand_AreNeverACollision()
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Position(KeyCode.Z), Character(KeyCode.W))]);
		Assert.IsEmpty(Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty)).GetLayoutCollisions());
	}

	[TestMethod]
	public void GetLayoutCollisions_TheSameChordInTwoContexts_IsNoCollision()
	{
		var catalog = new KeyBindingCatalog([
			DescribeIn("geometry", "InGeometry", Position(KeyCode.Z)),
			DescribeIn("texture", "InTexture", Character(KeyCode.W)),
		]);

		Assert.IsEmpty(Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty)).GetLayoutCollisions());
	}

	[TestMethod]
	public void GetLayoutCollisions_ABindingOfAContextAndAnAlwaysActiveBinding_AreCoActiveAndCollide()
	{
		var catalog = new KeyBindingCatalog([DescribeIn("geometry", "InGeometry", Position(KeyCode.Z)), Describe("Always", Character(KeyCode.W))]);
		Assert.HasCount(1, Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty)).GetLayoutCollisions());
	}

	[TestMethod]
	public void GetLayoutCollisions_ChangesNothingAndRaisesNothing()
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Position(KeyCode.Z)), Describe("Find", Character(KeyCode.W))]);
		var store = new RecordingOverrideStore();

		KeyBindingService service = Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty), store: store);

		int raised = 0;
		service.BindingsChanged += (_, _) => raised++;

		_ = service.GetLayoutCollisions();

		Assert.AreEqual(0, raised);
		Assert.AreEqual(0, store.SaveCount);
	}

	[TestMethod]
	public void GetShortcutText_ABindingByPosition_ShowsTheKeyThatTheLayoutGivesThePlace()
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Position(KeyCode.W))]);

		Assert.AreEqual("Control+W", Create(catalog, new FakeKeyboard(TestKeyLayouts.Qwerty)).GetShortcutText("Undo"));
		Assert.AreEqual("Control+Z", Create(catalog, new FakeKeyboard(TestKeyLayouts.Azerty)).GetShortcutText("Undo"));
		Assert.AreEqual("Control+W", Create(catalog).GetShortcutText("Undo"), "A service with no layout source reads US QWERTY.");
	}

	[TestMethod]
	public void GetShortcutText_APlaceThatTheLayoutDoesNotKnow_ShowsTheCanonicalText()
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Position(KeyCode.W))]);
		var layout = new KeyLayout(new Dictionary<KeyCode, KeyCode>(), new Dictionary<KeyCode, string>());

		Assert.AreEqual("Control+[W]", Create(catalog, new FakeKeyboard(layout)).GetShortcutText("Undo"));
	}

	[TestMethod]
	public async Task LayoutChange_BuildsTheShortcutTextAgainAndRaisesBindingsChangedForEveryCommandWithoutTouchingTheBindings()
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Position(KeyCode.W)), Describe("Find", Character(KeyCode.F))]);
		var keyboard = new FakeKeyboard(TestKeyLayouts.Qwerty);
		var store = new RecordingOverrideStore();

		KeyBindingService service = Create(catalog, keyboard, store: store);

		var changed = new TaskCompletionSource<BindingsChangedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
		service.BindingsChanged += (_, args) => changed.TrySetResult(args);

		Assert.AreEqual("Control+W", service.GetShortcutText("Undo"));

		keyboard.Switch(TestKeyLayouts.Azerty);

		BindingsChangedEventArgs args = await changed.Task.WaitAsync(TimeSpan.FromSeconds(10));

		Assert.IsTrue(args.AffectsAllCommands);
		Assert.AreEqual("Control+Z", service.GetShortcutText("Undo"));
		Assert.AreEqual("Control+F", service.GetShortcutText("Find"));
		Assert.AreEqual(0, store.SaveCount, "A layout change rewrites no document.");

		Assert.AreSequenceEqual([new KeyChord(Position(KeyCode.W))], [.. service.GetBindings("Undo")], "A stored binding keeps its kind.");
	}

	[TestMethod]
	public async Task LayoutChange_AFormatterThatFails_LeavesTheBindingsAndTheTextAsTheyWereAndLogsIt()
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Position(KeyCode.W))]);
		var keyboard = new FakeKeyboard(TestKeyLayouts.Qwerty);
		var logger = new RecordingLogger();
		var formatter = new ThrowingAfterTheFirstBuildFormatter();

		KeyBindingService service = await KeyBindingService.CreateAsync(
			catalog,
			overridesStore: new RecordingOverrideStore(),
			options: new KeyBindingServiceOptions { LayoutSource = keyboard, DisplayTextFormatter = formatter },
			logger,
			cancellationToken: TestContext.CancellationToken
		);

		keyboard.Switch(TestKeyLayouts.Azerty);

		await Task.Delay(50, TestContext.CancellationToken);

		Assert.AreEqual("Control+W", service.GetShortcutText("Undo"));
		Assert.HasCount(1, logger.Entries.Where(entry => entry.EventId.Id == 4008).ToList());
	}

	[TestMethod]
	public async Task LayoutChange_AHandlerThatThrows_IsLoggedAndContainedAfterTheTextWasBuiltAgain()
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Position(KeyCode.W))]);
		var keyboard = new FakeKeyboard(TestKeyLayouts.Qwerty);
		var logger = new RecordingLogger();

		KeyBindingService service = await KeyBindingService.CreateAsync(
			catalog,
			overridesStore: new RecordingOverrideStore(),
			options: new KeyBindingServiceOptions { LayoutSource = keyboard },
			logger,
			cancellationToken: TestContext.CancellationToken
		);

		service.BindingsChanged += (_, _) => throw new InvalidOperationException("The handler failed.");

		keyboard.Switch(TestKeyLayouts.Azerty);

		for (int attempt = 0; attempt < 400 && !logger.Entries.Any(entry => entry.EventId.Id == 4008); attempt++)
			await Task.Delay(25, TestContext.CancellationToken);

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(logger.Entries.Where(candidate => candidate.EventId.Id == 4008));

		Assert.Contains("a handler of BindingsChanged threw after the text was rebuilt", entry.Message);
		Assert.Contains("The handler failed.", entry.ExceptionMessage ?? string.Empty);
		Assert.AreEqual("Control+Z", service.GetShortcutText("Undo"));
	}

	/// <summary>
	/// The service is not disposable, so a source that outlives it must not keep it alive through its event.
	/// </summary>
	[TestMethod]
	public void LayoutSource_ThatOutlivesTheService_DoesNotKeepItAlive()
	{
		var keyboard = new FakeKeyboard(TestKeyLayouts.Qwerty);

		WeakReference<KeyBindingService> weak = CreateServiceOnly(keyboard);

		Assert.AreEqual(1, keyboard.SubscriberCount);

		for (int attempt = 0; attempt < 5 && IsAlive(weak); attempt++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		Assert.IsFalse(IsAlive(weak), "The source holds only a weak reference to the service.");

		keyboard.Switch(TestKeyLayouts.Azerty);

		Assert.AreEqual(0, keyboard.SubscriberCount, "A subscription whose service was collected removes itself on the next change.");
	}

	// The probe sits in a method of its own, because a debug build keeps the target of TryGetTarget alive until the end of the method that asks.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static bool IsAlive(WeakReference<KeyBindingService> reference) => reference.TryGetTarget(out _);

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference<KeyBindingService> CreateServiceOnly(FakeKeyboard keyboard)
	{
		var catalog = new KeyBindingCatalog([Describe("Undo", Position(KeyCode.W))]);
		return new WeakReference<KeyBindingService>(Create(catalog, keyboard));
	}

	public required TestContext TestContext { get; set; }

	private static KeyLayout GetLayout(string name)
	{
		return name switch
		{
			"Azerty" => TestKeyLayouts.Azerty,
			"Qwertz" => TestKeyLayouts.Qwertz,
			_ => TestKeyLayouts.Qwerty,
		};
	}

	/// <summary>
	/// A formatter that renders the first build and throws on every later one, as a host formatter that fails
	/// on a state it cannot read does.
	/// </summary>
	private sealed class ThrowingAfterTheFirstBuildFormatter : IKeyDisplayTextFormatter
	{
		private int _builds;

		public string GetDisplayText(KeyStroke keyStroke, KeyLayout? layout) => KeyDisplayTextFormatter.Default.GetDisplayText(keyStroke, layout);

		public string GetDisplayText(KeyChord keyChord, KeyLayout? layout)
		{
			if (Interlocked.Increment(ref _builds) > 1)
				throw new InvalidOperationException("The formatter failed.");

			return KeyDisplayTextFormatter.Default.GetDisplayText(keyChord, layout);
		}
	}
}
