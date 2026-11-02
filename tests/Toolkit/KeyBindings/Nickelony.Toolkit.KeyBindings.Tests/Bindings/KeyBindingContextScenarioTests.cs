using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers context-scoped bindings: the declared token set, context-scoped lookup and prefix probes, validation and replacement across contexts,
/// and the persistence round trip.
/// </summary>
[TestClass]
public sealed class KeyBindingContextScenarioTests
{
	private static readonly KeyStroke ExtrudeOrPaint = new(KeyCode.E, KeyModifiers.None);
	private static readonly KeyStroke SaveStroke = new(KeyCode.S, KeyModifiers.Control);
	private static readonly KeyStroke UndoStroke = new(KeyCode.Z, KeyModifiers.Control);
	private static readonly KeyStroke ChordPrefix = new(KeyCode.K, KeyModifiers.Control);
	private static readonly KeyStroke FindStroke = new(KeyCode.F, KeyModifiers.Control);

	/// <summary>
	/// Builds a catalog in which the <c>geometry</c> and <c>texture</c> commands are not co-active, so they may claim the same chord,
	/// while the always-active command competes with both.
	/// </summary>
	private static KeyBindingCatalog CreateTwoContextCatalog()
	{
		return new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, ExtrudeOrPaint)
			{
				Context = GeometryContext,
			},

			new KeyBindingDescriptor(TestCommand.Find, KeyBindingRemappingPolicy.Remappable, FindStroke)
			{
				Context = TextureContext,
			},

			new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, UndoStroke),
		]);
	}

	// ---- The declared token set ----

	[TestMethod]
	public void Contexts_ListsExactlyTheDeclaredTokens()
	{
		KeyBindingService service = CreateService(catalog: CreateTwoContextCatalog());

		Assert.HasCount(2, service.Contexts);
		Assert.Contains(GeometryContext, service.Contexts);
		Assert.Contains(TextureContext, service.Contexts);
	}

	/// <summary>
	/// Pins the declared set as a set of tokens: two commands scoped to the same token contribute one entry, so the set describes the contexts a host
	/// can publish rather than the commands in them.
	/// </summary>
	[TestMethod]
	public void Contexts_SharedTokenAcrossCommands_IsListedOnce()
	{
		KeyBindingService service = CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(
					TestCommand.Build,
					KeyBindingRemappingPolicy.Remappable,
					new KeyStroke(KeyCode.E, KeyModifiers.None)
				)
				{
					Context = GeometryContext,
				},

				new KeyBindingDescriptor(
					TestCommand.Save,
					KeyBindingRemappingPolicy.Remappable,
					new KeyStroke(KeyCode.S, KeyModifiers.Control)
				)
				{
					Context = GeometryContext,
				},
			])
		);

		Assert.HasCount(1, service.Contexts);
		Assert.Contains(GeometryContext, service.Contexts);
	}

	[TestMethod]
	public void Contexts_WithoutContextScopedCommands_IsEmpty() => Assert.IsEmpty(CreateService().Contexts);

	// ---- Lookup ----

	[TestMethod]
	public void TryGetCommandId_ContextScopedBinding_ResolvesOnlyInItsContext()
	{
		KeyBindingService service = CreateContextService();

		Assert.IsTrue(service.TryGetCommandId(ExtrudeOrPaint, GeometryContext, out string? geometryCommand));
		Assert.AreEqual(TestCommand.Build, geometryCommand);

		Assert.IsTrue(service.TryGetCommandId(ExtrudeOrPaint, TextureContext, out string? textureCommand));
		Assert.AreEqual(TestCommand.Find, textureCommand);

		// An undeclared token and the always-active context resolve no context-scoped binding.
		Assert.IsFalse(service.TryGetCommandId(ExtrudeOrPaint, "lighting", out _));
		Assert.IsFalse(service.TryGetCommandId(ExtrudeOrPaint, null, out _));
	}

	[TestMethod]
	public void TryGetCommandId_AlwaysActiveBinding_ResolvesInEveryContext()
	{
		KeyBindingService service = CreateContextService();

		Assert.IsTrue(service.TryGetCommandId(SaveStroke, GeometryContext, out string? geometryCommand));
		Assert.AreEqual(TestCommand.Save, geometryCommand);

		Assert.IsTrue(service.TryGetCommandId(SaveStroke, TextureContext, out string? textureCommand));
		Assert.AreEqual(TestCommand.Save, textureCommand);

		Assert.IsTrue(service.TryGetCommandId(SaveStroke, null, out string? alwaysCommand));
		Assert.AreEqual(TestCommand.Save, alwaysCommand);
	}

	[TestMethod]
	public void TryGetCommandId_TokenComparison_IsOrdinal()
	{
		KeyBindingService service = CreateContextService();

		// A token that differs only in case is a different token, which is why the declared set exists.
		Assert.IsFalse(service.TryGetCommandId(ExtrudeOrPaint, "Geometry", out _));
		Assert.DoesNotContain("Geometry", service.Contexts);
	}

	[TestMethod]
	public void IsChordPrefix_PrefixDeclaredInAnotherContext_IsNotReported()
	{
		KeyBindingService service = CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(
					TestCommand.SaveAll,
					KeyBindingRemappingPolicy.Remappable,
					new KeyChord(ChordPrefix, SaveStroke)
				)
				{
					Context = GeometryContext,
				},
			])
		);

		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, GeometryContext, _ => true));
		Assert.IsFalse(service.IsChordPrefix(ChordPrefix, TextureContext, _ => true));
		Assert.IsFalse(service.IsChordPrefix(ChordPrefix, null, _ => true));
	}

	[TestMethod]
	public void IsChordPrefix_AlwaysActivePrefix_IsReportedInEveryContext()
	{
		KeyBindingService service = CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(
					TestCommand.SaveAll,
					KeyBindingRemappingPolicy.Remappable,
					new KeyChord(ChordPrefix, SaveStroke)
				),
			])
		);

		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, GeometryContext, _ => true));
		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, TextureContext, _ => true));
		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, null, _ => true));

		// A bound chord is never reported as a prefix of itself.
		Assert.IsFalse(service.IsChordPrefix(new KeyChord(ChordPrefix, SaveStroke), GeometryContext, _ => true));
	}

	[TestMethod]
	public void IsChordPrefix_ContextBucketRejectsEveryCommand_StillOffersTheAlwaysActiveOnes()
	{
		KeyBindingService service = CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(
					TestCommand.SaveAll,
					KeyBindingRemappingPolicy.Remappable,
					new KeyChord(ChordPrefix, SaveStroke)
				),

				new KeyBindingDescriptor(
					TestCommand.Find,
					KeyBindingRemappingPolicy.Remappable,
					new KeyChord(ChordPrefix, FindStroke)
				)
				{
					Context = GeometryContext,
				},
			])
		);

		var offered = new List<string>();

		bool result = service.IsChordPrefix(
			ChordPrefix,
			GeometryContext,

			command =>
			{
				offered.Add(command);
				return command == TestCommand.SaveAll;
			}
		);

		// The geometry bucket holds only Find, which the predicate rejects, so the probe goes on to the always-active bucket.
		Assert.IsTrue(result);
		Assert.AreSequenceEqual([TestCommand.Find, TestCommand.SaveAll], offered);
	}

	[TestMethod]
	public void IsChordPrefix_AlwaysActiveChordThatAContextOverrideShadows_IsNotOfferedThatCommandInThatContext()
	{
		KeyBindingService service = CreateShadowedChordService();

		// SaveAll owns the chord everywhere except geometry, where the override of Find resolves it.
		Assert.IsFalse(service.IsChordPrefix(ChordPrefix, GeometryContext, command => command == TestCommand.SaveAll));
		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, GeometryContext, command => command == TestCommand.Find));
		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, TextureContext, command => command == TestCommand.SaveAll));
		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, null, command => command == TestCommand.SaveAll));
	}

	[TestMethod]
	public void IsChordPrefix_AlwaysActiveRepeatingChordThatAContextOverrideShadows_IsNotOfferedThatCommandInThatContext()
	{
		KeyBindingService service = CreateShadowedChordService(repeatsTheStroke: true);

		Assert.IsFalse(service.IsChordPrefix(ChordPrefix, GeometryContext, command => command == TestCommand.SaveAll));
		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, GeometryContext, command => command == TestCommand.Find));
		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, TextureContext, command => command == TestCommand.SaveAll));
		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, null, command => command == TestCommand.SaveAll));
	}

	[TestMethod]
	public void IsChordPrefix_ShadowedCommandWithAnotherChordUnderThePrefix_IsStillOffered()
	{
		KeyBindingService service = CreateShadowedChordService(saveAllKeepsASecondChord: true);

		Assert.IsTrue(service.IsChordPrefix(ChordPrefix, GeometryContext, command => command == TestCommand.SaveAll));
	}

	[TestMethod]
	public void IsChordPrefix_ShadowedCommand_IsNotOfferedToThePredicate()
	{
		KeyBindingService service = CreateShadowedChordService();
		var offered = new List<string>();

		service.IsChordPrefix(
			ChordPrefix,
			GeometryContext,

			command =>
			{
				offered.Add(command);
				return false;
			}
		);

		Assert.AreSequenceEqual([TestCommand.Find], offered);
	}

	// ---- Validation ----

	[TestMethod]
	public void Validate_ChordUsedByAnotherContext_IsAccepted()
	{
		KeyBindingService service = CreateService(catalog: CreateTwoContextCatalog());

		// Find may take E, which Build claims in the geometry context, because the two contexts are never
		// active at the same time - so even the Reject policy accepts the proposal.
		Assert.AreEqual(KeyBindingOutcome.Succeeded, service.Validate(TestCommand.Find, [ExtrudeOrPaint]));
	}

	[TestMethod]
	public void Validate_ChordUsedByAnAlwaysActiveCommand_ReturnsConflict()
	{
		KeyBindingService service = CreateService(catalog: CreateTwoContextCatalog());

		// Undo is always active, so it competes with every context.
		Assert.AreEqual(KeyBindingOutcome.Conflict, service.Validate(TestCommand.Find, [UndoStroke]));
	}

	[TestMethod]
	public void Validate_ChordUsedByAnotherCommandInTheSameContext_ReturnsConflict()
	{
		KeyBindingService service = CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, ExtrudeOrPaint)
				{
					Context = GeometryContext,
				},

				new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, UndoStroke)
				{
					Context = GeometryContext,
				},
			])
		);

		Assert.AreEqual(KeyBindingOutcome.Conflict, service.Validate(TestCommand.Undo, [ExtrudeOrPaint]));
	}

	[TestMethod]
	public void Validate_PrefixOfAChordInAnotherContext_IsAccepted()
	{
		KeyBindingService service = CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(
					TestCommand.SaveAll,
					KeyBindingRemappingPolicy.Remappable,
					new KeyChord(ChordPrefix, SaveStroke)
				)
				{
					Context = GeometryContext,
				},

				new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, UndoStroke)
				{
					Context = TextureContext,
				},
			])
		);

		// The chord lives in the geometry context, so binding its prefix in the texture context leaves
		// both chords reachable.
		Assert.AreEqual(KeyBindingOutcome.Succeeded, service.Validate(TestCommand.Undo, [ChordPrefix], KeyBindingConflictPolicy.Replace));
	}

	[TestMethod]
	public void Validate_PrefixOfAnAlwaysActiveChord_ReturnsPrefixConflict()
	{
		KeyBindingService service = CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(
					TestCommand.SaveAll,
					KeyBindingRemappingPolicy.Remappable,
					new KeyChord(ChordPrefix, SaveStroke)
				),

				new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, UndoStroke)
				{
					Context = GeometryContext,
				},
			])
		);

		// An always-active chord is active in every context, so its prefix can never be bound anywhere.
		Assert.AreEqual(KeyBindingOutcome.PrefixConflict, service.Validate(TestCommand.Undo, [ChordPrefix]));
		Assert.AreEqual(KeyBindingOutcome.PrefixConflict, service.Validate(TestCommand.Undo, [ChordPrefix], KeyBindingConflictPolicy.Replace));
	}

	[TestMethod]
	public void Validate_AlwaysActiveProposalCollidingWithAContextScopedBinding_ReturnsConflict()
	{
		KeyBindingService service = CreateService(catalog: CreateTwoContextCatalog());

		// Undo is always active, so taking Control+E would leave its binding unreachable in the geometry
		// context; a context-scoped binding cannot be displaced by an always-active proposal.
		Assert.AreEqual(KeyBindingOutcome.Conflict, service.Validate(TestCommand.Undo, [ExtrudeOrPaint]));
		Assert.AreEqual(KeyBindingOutcome.Conflict, service.Validate(TestCommand.Undo, [ExtrudeOrPaint], KeyBindingConflictPolicy.Replace));
	}

	[TestMethod]
	public void Validate_AlwaysActiveProposalWithAContextScopedPrefix_ReturnsPrefixConflict()
	{
		KeyBindingService service = CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, ChordPrefix)
				{
					Context = GeometryContext,
				},

				new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, UndoStroke),
			])
		);

		// The prefix belongs to a context the always-active proposal is active in.
		Assert.AreEqual(KeyBindingOutcome.PrefixConflict, service.Validate(TestCommand.Undo, [new KeyChord(ChordPrefix, SaveStroke)]));
	}

	[TestMethod]
	public void Validate_ChordClaimedByAPreservedEntry_ReturnsConflictInEveryContext()
	{
		// The preserved entry names a command the catalog does not contain, so its chord stays blocked in
		// every context until that command is cataloged.
		KeyBindingOverrides overrides = CreateOverrides("editor.unknown", ("E", (int)KeyModifiers.None));
		KeyBindingService service = CreateService(overrides, catalog: CreateTwoContextCatalog());

		Assert.AreEqual(KeyBindingOutcome.Conflict, service.Validate(TestCommand.Find, [ExtrudeOrPaint]));
		Assert.AreEqual(KeyBindingOutcome.Conflict, service.Validate(TestCommand.Find, [ExtrudeOrPaint], KeyBindingConflictPolicy.Replace));
	}

	// ---- Mutation ----

	[TestMethod]
	public void Apply_ReplaceOverAnAlwaysActiveDefault_ShadowsItOnlyInTheProposingContext()
	{
		KeyBindingService service = CreateService(catalog: CreateTwoContextCatalog());

		Assert.AreEqual(KeyBindingOutcome.Succeeded, service.Apply(TestCommand.Find, [UndoStroke], KeyBindingConflictPolicy.Replace));

		// Control+Z resolves to Find in the texture context and still to Undo in every other context.
		Assert.IsTrue(service.TryGetCommandId(UndoStroke, TextureContext, out string? textureCommand));
		Assert.AreEqual(TestCommand.Find, textureCommand);

		Assert.IsTrue(service.TryGetCommandId(UndoStroke, GeometryContext, out string? geometryCommand));
		Assert.AreEqual(TestCommand.Undo, geometryCommand);

		Assert.IsTrue(service.TryGetCommandId(UndoStroke, null, out string? alwaysCommand));
		Assert.AreEqual(TestCommand.Undo, alwaysCommand);

		// The owner's catalog default is shadowed, never rewritten.
		Assert.AreEqual(UndoStroke, service.GetBindings(TestCommand.Undo)[0]);
	}

	[TestMethod]
	public void Apply_ContextScopedOverride_RoundTripsThroughTheSnapshot()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(
			null,

			snapshot =>
			{
				saved = snapshot;
				return true;
			},

			catalog: CreateTwoContextCatalog()
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, service.Apply(TestCommand.Find, [SaveStroke]));

		Assert.IsNotNull(saved);

		// The context lives on the catalog descriptor, so the persisted override resolves only in the
		// context of the command it belongs to.
		KeyBindingService reloaded = CreateService(saved.Clone(), catalog: CreateTwoContextCatalog());

		Assert.IsTrue(reloaded.TryGetCommandId(SaveStroke, TextureContext, out string? textureCommand));
		Assert.AreEqual(TestCommand.Find, textureCommand);
		Assert.IsFalse(reloaded.TryGetCommandId(SaveStroke, GeometryContext, out _));
		Assert.IsFalse(reloaded.TryGetCommandId(SaveStroke, null, out _));
	}

	[TestMethod]
	public void Reset_ContextScopedOverride_FallsBackToTheCatalogDefault()
	{
		KeyBindingService service = CreateService(
			CreateOverrides(nameof(TestCommand.Find), ("S", (int)KeyModifiers.Control)),
			catalog: CreateTwoContextCatalog()
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, service.Reset(TestCommand.Find));

		Assert.IsTrue(service.TryGetCommandId(FindStroke, TextureContext, out string? textureCommand));
		Assert.AreEqual(TestCommand.Find, textureCommand);
	}
}
