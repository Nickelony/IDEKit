using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Testing;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;
using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Reaches each step of <see cref="KeyBindingMapBuilder.Build"/> on its own, with the inputs the step receives from the one before.
/// </summary>
[TestClass]
public sealed class KeyBindingMapBuilderStepTests
{
	private static readonly KeyChord s_controlS = Chord(KeyCode.S);
	private static readonly KeyChord s_controlQ = Chord(KeyCode.Q);
	private static readonly KeyChord s_controlY = Chord(KeyCode.Y);
	private static readonly KeyChord s_controlK = Chord(KeyCode.K);
	private static readonly KeyChord s_e = new(new KeyStroke(KeyCode.E, KeyModifiers.None));

	private static readonly KeyChord s_controlKThenS = new(
		new KeyStroke(KeyCode.K, KeyModifiers.Control),
		new KeyStroke(KeyCode.S, KeyModifiers.Control)
	);

	private static readonly KeyChord s_controlKThenT = new(
		new KeyStroke(KeyCode.K, KeyModifiers.Control),
		new KeyStroke(KeyCode.T, KeyModifiers.Control)
	);

	private static readonly KeyChord s_controlKThenU = new(
		new KeyStroke(KeyCode.K, KeyModifiers.Control),
		new KeyStroke(KeyCode.U, KeyModifiers.Control)
	);

	[TestMethod]
	public void TryIndexEntries_OneEntryPerCommand_IndexesEachById()
	{
		KeyBindingOverrides overrides = Overrides(Entry(TestCommand.Save, s_controlQ), Entry(TestCommand.Undo, s_controlY));

		Assert.IsTrue(KeyBindingMapBuilder.TryIndexEntries(overrides, out Dictionary<string, KeyBindingOverrideEntry> entriesById, out _));

		Assert.HasCount(2, entriesById);
		Assert.AreSame(overrides.Entries[0], entriesById[TestCommand.Save]);
		Assert.AreSame(overrides.Entries[1], entriesById[TestCommand.Undo]);
	}

	[TestMethod]
	public void TryIndexEntries_TwoEntriesForOneCommand_FailsNamingTheCommand()
	{
		KeyBindingOverrides overrides = Overrides(Entry(TestCommand.Save, s_controlQ), Entry(TestCommand.Save, s_controlY));

		Assert.IsFalse(KeyBindingMapBuilder.TryIndexEntries(overrides, out _, out KeyBindingMapBuilder.MapBuildResult failure));

		Assert.AreEqual(KeyBindingMapBuilder.MapBuildOutcome.DuplicateEntry, failure.Outcome);
		Assert.Contains(TestCommand.Save, failure.Reason);
	}

	[TestMethod]
	public void ResolveBindings_NoEntry_UsesTheCatalogDefaults()
	{
		KeyBindingMapBuilder.ResolvedBindings resolved = Builder().ResolveBindings(Descriptor(TestCommand.Save), entry: null, logDiagnostics: true);

		Assert.IsFalse(resolved.UsesOverride);
		Assert.AreSequenceEqual([s_controlS], [.. resolved.Bindings]);
	}

	[TestMethod]
	public void ResolveBindings_OverrideWithChords_UsesTheOverride()
	{
		KeyBindingMapBuilder.ResolvedBindings resolved = Builder()
			.ResolveBindings(Descriptor(TestCommand.Save), Entry(TestCommand.Save, s_controlQ), logDiagnostics: true);

		Assert.IsTrue(resolved.UsesOverride);
		Assert.AreSequenceEqual([s_controlQ], [.. resolved.Bindings]);
	}

	[TestMethod]
	public void ResolveBindings_OverrideWithoutChords_UnbindsTheCommand()
	{
		KeyBindingMapBuilder.ResolvedBindings resolved = Builder()
			.ResolveBindings(Descriptor(TestCommand.Save), Entry(TestCommand.Save), logDiagnostics: true);

		Assert.IsFalse(resolved.UsesOverride);
		Assert.IsEmpty(resolved.Bindings);
	}

	[TestMethod]
	public void ResolveBindings_OverrideOfAHostReservedCommand_KeepsTheDefaultsEvenWhenItUnbinds()
	{
		KeyBindingMapBuilder.ResolvedBindings resolved = Builder()
			.ResolveBindings(Descriptor(TestCommand.Exit), Entry(TestCommand.Exit), logDiagnostics: false);

		Assert.IsFalse(resolved.UsesOverride);
		Assert.HasCount(1, resolved.Bindings);
	}

	[TestMethod]
	public void ResolveBindings_OverrideOfAHostReservedCommand_WarnsOnlyWhenDiagnosticsAreRequested()
	{
		var logger = new RecordingLogger();
		KeyBindingMapBuilder builder = Builder(logger);

		builder.ResolveBindings(Descriptor(TestCommand.Exit), Entry(TestCommand.Exit, s_controlQ), logDiagnostics: false);

		Assert.IsEmpty(logger.Entries);

		builder.ResolveBindings(Descriptor(TestCommand.Exit), Entry(TestCommand.Exit, s_controlQ), logDiagnostics: true);

		WarningLogTestHelpers.AssertSingleWarning(logger, 4000, nameof(TestCommand.Exit));
	}

	[TestMethod]
	public void ResolveBindings_OverrideWhoseChordsAreAllInvalid_FallsBackToTheDefaultsAndWarns()
	{
		var logger = new RecordingLogger();
		var entry = new KeyBindingOverrideEntry { CommandId = TestCommand.Save };

		entry.Bindings.Add(new KeyBindingOverrideChord { Strokes = [new KeyBindingOverrideStroke { KeyName = "NotAKey", Modifiers = 0 }] });

		KeyBindingMapBuilder.ResolvedBindings resolved = Builder(logger).ResolveBindings(Descriptor(TestCommand.Save), entry, logDiagnostics: true);

		Assert.IsFalse(resolved.UsesOverride);
		Assert.AreSequenceEqual([s_controlS], [.. resolved.Bindings]);

		WarningLogTestHelpers.AssertSingleWarning(logger, 4001, nameof(TestCommand.Save));
	}

	[TestMethod]
	public void TryClaimOverrideChords_AnotherOverrideClaimsTheChordInTheSameContext_FailsNamingBothCommands()
	{
		KeyBindingMapBuilder builder = Builder();
		var overrideClaims = new ClaimSet();

		Assert.IsTrue(builder.TryClaimOverrideChords(Resolved(TestCommand.Save, null, s_controlQ), overrideClaims, out _));

		Assert.IsFalse(
			builder.TryClaimOverrideChords(
				Resolved(TestCommand.Undo, null, s_controlQ),
				overrideClaims,
				out KeyBindingMapBuilder.MapBuildResult failure
			)
		);

		Assert.AreEqual(KeyBindingMapBuilder.MapBuildOutcome.ClaimConflict, failure.Outcome);
		Assert.Contains(TestCommand.Save, failure.Reason);
		Assert.Contains(TestCommand.Undo, failure.Reason);
		Assert.AreEqual(TestCommand.Save, overrideClaims.Owners[new ContextChord(null, s_controlQ)]);
	}

	[TestMethod]
	public void TryClaimOverrideChords_AnotherOverrideClaimsTheChordInAnotherContext_ClaimsBoth()
	{
		var overrideClaims = new ClaimSet();
		KeyBindingMapBuilder builder = Builder();

		Assert.IsTrue(builder.TryClaimOverrideChords(Resolved(TestCommand.Build, KeyBindingTestHelpers.GeometryContext, s_e), overrideClaims, out _));
		Assert.IsTrue(builder.TryClaimOverrideChords(Resolved(TestCommand.Find, KeyBindingTestHelpers.TextureContext, s_e), overrideClaims, out _));

		Assert.HasCount(2, overrideClaims.Owners);
	}

	[TestMethod]
	public void TryClaimChords_EveryCommandResolves_SplitsTheClaimsByTheirSource()
	{
		KeyBindingMapBuilder builder = Builder();
		KeyBindingOverrides overrides = Overrides(Entry(TestCommand.Save, s_controlQ));

		KeyBindingMapBuilder.TryIndexEntries(overrides, out Dictionary<string, KeyBindingOverrideEntry> entriesById, out _);

		Assert.IsTrue(builder.TryClaimChords(entriesById, logDiagnostics: false, out KeyBindingMapBuilder.ClaimTable claims, failure: out _));

		Assert.HasCount(KeyBindingTestHelpers.CreateCatalog().Descriptors.Count, claims.Resolved);
		Assert.AreEqual(TestCommand.Save, claims.OverrideClaims.Owners[new ContextChord(null, s_controlQ)]);
		Assert.HasCount(1, claims.OverrideClaims.Owners);
		Assert.IsFalse(claims.DefaultClaims.Owners.ContainsKey(new ContextChord(null, s_controlS)));
		Assert.AreEqual(TestCommand.Undo, claims.DefaultClaims.Owners[new ContextChord(null, Chord(KeyCode.Z))]);
	}

	[TestMethod]
	public void TryClaimChords_OverridesCollide_StopsBeforeLaterCommandsAreResolved()
	{
		var logger = new RecordingLogger();

		// Save and Undo collide on Control+Q, and the host-reserved Exit, which logs when it is resolved, follows both in the catalog.
		KeyBindingOverrides overrides = Overrides(
			Entry(TestCommand.Save, s_controlQ),
			Entry(TestCommand.Undo, s_controlQ),
			Entry(TestCommand.Exit, s_controlY)
		);

		KeyBindingMapBuilder.TryIndexEntries(overrides, out Dictionary<string, KeyBindingOverrideEntry> entriesById, out _);

		Assert.IsFalse(
			Builder(logger).TryClaimChords(entriesById, logDiagnostics: true, claims: out _, out KeyBindingMapBuilder.MapBuildResult failure)
		);

		Assert.AreEqual(KeyBindingMapBuilder.MapBuildOutcome.ClaimConflict, failure.Outcome);
		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public void TryCheckShadowedDefaults_OverrideTakesAChordOfARemappableDefault_Passes()
	{
		KeyBindingMapBuilder.ClaimTable claims = Claim(KeyBindingTestHelpers.CreateCatalog(), Overrides(Entry(TestCommand.Save, Chord(KeyCode.N))));
		Assert.IsTrue(Builder().TryCheckShadowedDefaults(claims, out _));
	}

	[TestMethod]
	public void TryCheckShadowedDefaults_OverrideTakesAChordOfAHostManagedDefault_FailsNamingTheOwner()
	{
		KeyBindingMapBuilder.ClaimTable claims = Claim(KeyBindingTestHelpers.CreateCatalog(), Overrides(Entry(TestCommand.Save, s_controlY)));

		Assert.IsFalse(Builder().TryCheckShadowedDefaults(claims, out KeyBindingMapBuilder.MapBuildResult failure));

		Assert.AreEqual(KeyBindingMapBuilder.MapBuildOutcome.ClaimConflict, failure.Outcome);
		Assert.Contains(TestCommand.Redo, failure.Reason);
	}

	[TestMethod]
	public void TryCheckShadowedDefaults_AlwaysActiveOverrideOfAContextDefault_Fails()
	{
		KeyBindingCatalog catalog = KeyBindingTestHelpers.CreateContextCatalog();
		KeyBindingMapBuilder.ClaimTable claims = Claim(catalog, Overrides(Entry(TestCommand.Save, s_e)));

		Assert.IsFalse(Builder(catalog: catalog).TryCheckShadowedDefaults(claims, out KeyBindingMapBuilder.MapBuildResult failure));

		Assert.AreEqual(KeyBindingMapBuilder.MapBuildOutcome.ClaimConflict, failure.Outcome);
	}

	[TestMethod]
	public void MergeClaims_OverrideAndDefaultClaimTheSameChord_KeepsTheOverride()
	{
		var defaultClaims = new ClaimSet();
		var overrideClaims = new ClaimSet();

		defaultClaims.Add(new ContextChord(null, s_controlS), TestCommand.Save);
		defaultClaims.Add(new ContextChord(null, s_controlQ), TestCommand.Undo);
		overrideClaims.Add(new ContextChord(null, s_controlS), TestCommand.SaveAll);

		var claims = new KeyBindingMapBuilder.ClaimTable([], defaultClaims, overrideClaims);

		Dictionary<ContextChord, string> commandsByChord = KeyBindingMapBuilder.MergeClaims(claims);

		Assert.AreEqual(TestCommand.SaveAll, commandsByChord[new ContextChord(null, s_controlS)]);
		Assert.AreEqual(TestCommand.Undo, commandsByChord[new ContextChord(null, s_controlQ)]);
	}

	[TestMethod]
	public void KeepOwnedBindings_AnotherCommandOwnsAChord_DropsItFromTheLoser()
	{
		List<KeyBindingMapBuilder.ResolvedBindings> resolved =
		[
			Resolved(TestCommand.Save, null, s_controlS, s_controlQ),
			Resolved(TestCommand.Undo, null, s_controlY),
		];

		var commandsByChord = new Dictionary<ContextChord, string>
		{
			[new ContextChord(null, s_controlS)] = TestCommand.Undo,
			[new ContextChord(null, s_controlQ)] = TestCommand.Save,
			[new ContextChord(null, s_controlY)] = TestCommand.Undo,
		};

		Dictionary<string, ImmutableArray<KeyChord>> bindingsByCommand = KeyBindingMapBuilder.KeepOwnedBindings(resolved, commandsByChord);

		Assert.AreSequenceEqual([s_controlQ], bindingsByCommand[TestCommand.Save]);
		Assert.AreSequenceEqual([s_controlY], bindingsByCommand[TestCommand.Undo]);
	}

	[TestMethod]
	public void FindContextScopedChords_ClaimsInAContextAndInNone_CollectsOnlyTheContextScopedChords()
	{
		var commandsByChord = new Dictionary<ContextChord, string>
		{
			[new ContextChord(null, s_controlS)] = TestCommand.Save,
			[new ContextChord(KeyBindingTestHelpers.GeometryContext, s_e)] = TestCommand.Build,
		};

		HashSet<KeyChord> contextScopedChords = KeyBindingMapBuilder.FindContextScopedChords(commandsByChord);

		Assert.HasCount(1, contextScopedChords);
		Assert.Contains(s_e, contextScopedChords);
	}

	[TestMethod]
	public void TryIndexPrefixes_ChordsShareAPrefix_ListsEachOwnerOnceUnderIt()
	{
		var commandsByChord = new Dictionary<ContextChord, string>
		{
			[new ContextChord(null, s_controlKThenS)] = TestCommand.SaveAll,
			[new ContextChord(null, s_controlKThenT)] = TestCommand.SaveAll,
			[new ContextChord(null, s_controlKThenU)] = TestCommand.Find,
			[new ContextChord(null, s_controlS)] = TestCommand.Save,
		};

		Assert.IsTrue(
			Builder()
				.TryIndexPrefixes(
					commandsByChord,
					contextScopedChords: [],
					out Dictionary<ContextChord, List<string>> commandsByChordPrefix,
					failure: out _
				)
		);

		Assert.HasCount(1, commandsByChordPrefix);
		Assert.AreSequenceEqual([TestCommand.SaveAll, TestCommand.Find], commandsByChordPrefix[new ContextChord(null, s_controlK)]);
	}

	[TestMethod]
	public void TryIndexPrefixes_AChordIsAPrefixOfAnother_FailsNamingBothChords()
	{
		var commandsByChord = new Dictionary<ContextChord, string>
		{
			[new ContextChord(null, s_controlK)] = TestCommand.Undo,
			[new ContextChord(null, s_controlKThenS)] = TestCommand.SaveAll,
		};

		Assert.IsFalse(
			Builder()
				.TryIndexPrefixes(
					commandsByChord,
					contextScopedChords: [],
					commandsByChordPrefix: out _,
					out KeyBindingMapBuilder.MapBuildResult failure
				)
		);

		Assert.AreEqual(KeyBindingMapBuilder.MapBuildOutcome.PrefixConflict, failure.Outcome);
		Assert.Contains("Control+K", failure.Reason);
	}

	[TestMethod]
	public void FindShadowedAlwaysActiveCommands_AContextClaimsTheOnlyChordUnderAPrefix_ShadowsTheAlwaysActiveCommand()
	{
		var commandsByChord = new Dictionary<ContextChord, string>
		{
			[new ContextChord(null, s_controlKThenS)] = TestCommand.SaveAll,
			[new ContextChord(KeyBindingTestHelpers.GeometryContext, s_controlKThenS)] = TestCommand.Find,
		};

		FrozenDictionary<ContextChord, ImmutableArray<string>> shadowed = KeyBindingMapBuilder.FindShadowedAlwaysActiveCommands(commandsByChord);

		Assert.HasCount(1, shadowed);
		Assert.AreSequenceEqual([TestCommand.SaveAll], shadowed[new ContextChord(KeyBindingTestHelpers.GeometryContext, s_controlK)]);
	}

	[TestMethod]
	public void FindShadowedAlwaysActiveCommands_TheCommandKeepsAnotherChordUnderThePrefix_ShadowsNothing()
	{
		var commandsByChord = new Dictionary<ContextChord, string>
		{
			[new ContextChord(null, s_controlKThenS)] = TestCommand.SaveAll,
			[new ContextChord(null, s_controlKThenT)] = TestCommand.SaveAll,
			[new ContextChord(KeyBindingTestHelpers.GeometryContext, s_controlKThenS)] = TestCommand.Find,
		};

		Assert.IsEmpty(KeyBindingMapBuilder.FindShadowedAlwaysActiveCommands(commandsByChord));
	}

	[TestMethod]
	public void FindShadowedAlwaysActiveCommands_NoContextClaimsAnAlwaysActiveChord_ShadowsNothing()
	{
		var commandsByChord = new Dictionary<ContextChord, string>
		{
			[new ContextChord(null, s_controlKThenS)] = TestCommand.SaveAll,
			[new ContextChord(KeyBindingTestHelpers.GeometryContext, s_controlKThenT)] = TestCommand.Find,
		};

		Assert.IsEmpty(KeyBindingMapBuilder.FindShadowedAlwaysActiveCommands(commandsByChord));
	}

	private static KeyBindingMapBuilder Builder(ILogger? logger = null, KeyBindingCatalog? catalog = null)
	{
		return new KeyBindingMapBuilder(
			catalog: catalog ?? KeyBindingTestHelpers.CreateCatalog(),
			logger: logger ?? NullLogger.Instance,
			displayTextFormatter: KeyDisplayTextFormatter.Default,
			overrideCodec: new KeyBindingOverrideCodec(logger ?? NullLogger.Instance)
		);
	}

	private static KeyBindingDescriptor Descriptor(string commandId)
	{
		return KeyBindingTestHelpers.CreateCatalog().TryGetDescriptor(commandId, out KeyBindingDescriptor? descriptor)
			? descriptor
			: throw new AssertFailedException($"The catalog has no command '{commandId}'.");
	}

	private static KeyBindingMapBuilder.ClaimTable Claim(KeyBindingCatalog catalog, KeyBindingOverrides overrides)
	{
		Assert.IsTrue(KeyBindingMapBuilder.TryIndexEntries(overrides, out Dictionary<string, KeyBindingOverrideEntry> entriesById, out _));

		Assert.IsTrue(
			Builder(catalog: catalog).TryClaimChords(entriesById, logDiagnostics: false, out KeyBindingMapBuilder.ClaimTable claims, failure: out _)
		);

		return claims;
	}

	private static KeyBindingMapBuilder.ResolvedBindings Resolved(string commandId, string? context, params KeyChord[] chords) =>
		new(commandId, context, Bindings: chords, UsesOverride: true);

	private static KeyChord Chord(KeyCode key) => new(new KeyStroke(key, KeyModifiers.Control));

	private static KeyBindingOverrideEntry Entry(string command, params KeyChord[] chords) => KeyBindingOverrideCodec.CreateEntry(command, chords);

	private static KeyBindingOverrides Overrides(params KeyBindingOverrideEntry[] entries) => new() { Entries = [.. entries] };
}
