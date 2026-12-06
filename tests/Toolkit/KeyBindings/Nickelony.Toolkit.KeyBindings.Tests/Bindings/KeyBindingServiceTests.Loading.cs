using System.Globalization;
using Microsoft.Extensions.Logging;
using Nickelony.Testing;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;
using static Nickelony.Toolkit.KeyBindings.Tests.WarningLogTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>Covers construction from an overrides document, including the loading-time throws.</summary>
public partial class KeyBindingServiceTests
{
	[TestMethod]
	public void Constructor_OverrideForHostManagedCommand_IsHonored()
	{
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Redo), ("U", (int)KeyModifiers.Control)));
		Assert.AreEqual(new KeyStroke(KeyCode.U, KeyModifiers.Control), service.GetBindings(TestCommand.Redo)[0]);
	}

	/// <summary>
	/// Pins the counterpart of the host-reserved case: an empty override binding list is an explicit unbind
	/// even for a host-managed command, because the host owns those bindings but asked for none.
	/// </summary>
	[TestMethod]
	public void Constructor_EmptyOverrideForHostManagedCommand_UnbindsIt()
	{
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Redo)));
		Assert.IsEmpty(service.GetBindings(TestCommand.Redo));
	}

	[TestMethod]
	[DataRow(true, DisplayName = "With bindings")]
	[DataRow(false, DisplayName = "With empty binding list")]
	public void Constructor_OverrideForHostReservedCommand_IsIgnored(bool hasBindings)
	{
		var logger = new RecordingLogger();
		(string KeyName, int Modifiers)[] bindings = hasBindings ? [("X", (int)KeyModifiers.Control)] : [];

		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Exit), bindings), logger: logger);

		Assert.AreEqual(new KeyStroke(KeyCode.F4, KeyModifiers.Alt), service.GetBindings(TestCommand.Exit)[0]);
		AssertSingleWarning(logger, 4000, nameof(TestCommand.Exit));
	}

	[TestMethod]
	[DataRow("62")]
	[DataRow("s")]
	[DataRow("Oem1")]
	[DataRow("OemQuestion")]
	[DataRow("99999")]
	[DataRow("S ")]
	public void Constructor_InvalidKeyName_FallsBackToDefaults(string keyName)
	{
		var logger = new RecordingLogger();

		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Save), (keyName, (int)KeyModifiers.Control)), logger: logger);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);

		AssertSingleWarning(logger, 4003, nameof(TestCommand.Save), keyName);
		AssertSingleWarning(logger, 4001, nameof(TestCommand.Save));
	}

	[TestMethod]
	public void Constructor_EmptyKeyName_FallsBackToDefaults()
	{
		var logger = new RecordingLogger();

		KeyBindingService service = CreateService(
			CreateOverrides(nameof(TestCommand.Save), (string.Empty, (int)KeyModifiers.Control)),
			logger: logger
		);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
		AssertSingleWarning(logger, 4002, nameof(TestCommand.Save));
	}

	[TestMethod]
	public void Constructor_UnknownModifierBitsOfAVersion4Number_FallsBackToDefaults()
	{
		var logger = new RecordingLogger();
		string modifiers = ((int)KeyModifiers.Control | 1024).ToString(CultureInfo.InvariantCulture);

		KeyBindingOverrides overrides = CreateOverridesWithModifierText(nameof(TestCommand.Save), "S", modifiers);
		overrides.Version = KeyBindingOverrides.CurrentVersion - 1;

		KeyBindingService service = CreateService(overrides, logger: logger);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
		AssertSingleWarning(logger, 4004, nameof(TestCommand.Save), modifiers);
	}

	/// <summary>Pins that the flag number of the version before the names reads as the flags it names.</summary>
	[TestMethod]
	[DataRow("0", KeyModifiers.None)]
	[DataRow("2", KeyModifiers.Control)]
	[DataRow("6", KeyModifiers.Control | KeyModifiers.Shift)]
	[DataRow("15", KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta)]
	public void Constructor_AFlagNumberOfTheVersionBefore_ReadsAsItsFlags(string modifiers, KeyModifiers expected)
	{
		KeyBindingOverrides overrides = CreateOverridesWithModifierText(nameof(TestCommand.Save), "F9", modifiers);
		overrides.Version = KeyBindingOverrides.CurrentVersion - 1;

		KeyBindingService service = CreateService(overrides);

		Assert.AreEqual(new KeyStroke(KeyCode.F9, expected), service.GetBindings(TestCommand.Save)[0]);
		Assert.AreEqual(modifiers, overrides.Entries[0].Bindings[0].Strokes[0].Modifiers, "The document the host holds is not changed.");
	}

	/// <summary>
	/// Pins that a flag number is an unknown word in a document of the current version, so the numbering of the flags is
	/// no part of the format.
	/// </summary>
	[TestMethod]
	[DataRow("2")]
	[DataRow("6")]
	public void Constructor_AFlagNumberOfTheCurrentVersion_IsAnUnknownWord_FallsBackToDefaults(string modifiers)
	{
		var logger = new RecordingLogger();

		KeyBindingService service = CreateService(CreateOverridesWithModifierText(nameof(TestCommand.Save), "F9", modifiers), logger: logger);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
		AssertSingleWarning(logger, 4004, nameof(TestCommand.Save), modifiers);
	}

	[TestMethod]
	public void Constructor_AnUnknownModifierName_FallsBackToDefaults()
	{
		var logger = new RecordingLogger();

		KeyBindingService service = CreateService(CreateOverridesWithModifierText(nameof(TestCommand.Save), "S", "Control, Hyper"), logger: logger);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
		AssertSingleWarning(logger, 4004, nameof(TestCommand.Save), "Control, Hyper");
	}

	[TestMethod]
	public void Constructor_PartiallyInvalidOverride_KeepsValidBindings()
	{
		var logger = new RecordingLogger();

		KeyBindingService service = CreateService(
			CreateOverrides(nameof(TestCommand.Save), ("S", (int)KeyModifiers.Control), ("nope", 0)),
			logger: logger
		);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
		AssertSingleWarning(logger, 4003, nameof(TestCommand.Save), "nope");
		Assert.AreEqual(0, logger.Entries.Count(entry => entry.EventId.Id == 4001 && entry.Level == LogLevel.Warning));
	}

	/// <summary>
	/// Pins that a declared binding with no strokes is not a chord, so the entry falls back to the catalog defaults
	/// with a diagnostic.
	/// </summary>
	[TestMethod]
	public void Constructor_BindingWithNoStrokes_LogsAndFallsBackToDefaults()
	{
		var logger = new RecordingLogger();
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(new KeyBindingOverrideEntry { CommandId = nameof(TestCommand.Save), Bindings = [new KeyBindingOverrideChord()] });

		KeyBindingService service = CreateService(overrides, logger: logger);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
		AssertSingleWarning(logger, 4001, nameof(TestCommand.Save));
	}

	[TestMethod]
	public void Constructor_EmptyBindingListForARemappableCommand_UnbindsIt()
	{
		var logger = new RecordingLogger();
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Save)), logger: logger);

		Assert.IsEmpty(service.GetBindings(TestCommand.Save));

		// An explicitly empty list is a meaningful unbind, not an invalid entry, so nothing is logged.
		Assert.AreEqual(0, logger.Entries.Count(entry => entry.EventId.Id == 4001));
	}

	[TestMethod]
	public void Constructor_DuplicateBindingsInOverride_AreDeduplicated()
	{
		KeyBindingService service = CreateService(
			CreateOverrides(nameof(TestCommand.Save), ("S", (int)KeyModifiers.Control), ("S", (int)KeyModifiers.Control))
		);

		Assert.HasCount(1, service.GetBindings(TestCommand.Save));
	}

	[TestMethod]
	public void Constructor_OverrideShadowingOtherDefault_LoadsAndShadows()
	{
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Save), ("Z", (int)KeyModifiers.Control)));

		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.Z, KeyModifiers.Control), null, out string? ownerCommand));
		Assert.AreEqual(TestCommand.Save, ownerCommand);
		Assert.IsEmpty(service.GetBindings(TestCommand.Undo));
	}

	[TestMethod]
	public void Constructor_DuplicateCommandEntries_Throws()
	{
		KeyBindingOverrides overrides = CreateOverrides(nameof(TestCommand.Save), ("X", (int)KeyModifiers.Control));

		overrides.Entries.Add(
			new KeyBindingOverrideEntry { CommandId = nameof(TestCommand.Save), Bindings = [SingleStroke("Q", KeyModifiers.Control)] }
		);

		Assert.ThrowsExactly<InvalidDataException>(() => CreateService(overrides));
	}

	[TestMethod]
	public void Constructor_OverlappingOverrideClaims_Throws()
	{
		KeyBindingOverrides overrides = CreateOverrides(nameof(TestCommand.Save), ("X", (int)KeyModifiers.Control));

		overrides.Entries.Add(
			new KeyBindingOverrideEntry { CommandId = nameof(TestCommand.Undo), Bindings = [SingleStroke("X", KeyModifiers.Control)] }
		);

		Assert.ThrowsExactly<InvalidDataException>(() => CreateService(overrides));
	}

	[TestMethod]
	public async Task Constructor_UnknownCommandId_LogsAndPreservesTheEntry()
	{
		var logger = new RecordingLogger();

		KeyBindingOverrides overrides = CreateOverrides("editor.unknown", ("X", (int)KeyModifiers.Control));
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(
			overrides,

			snapshot =>
			{
				saved = snapshot;
				return true;
			},

			logger
		);

		AssertSingleWarning(logger, 4005, "editor.unknown");

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));

		Assert.IsNotNull(saved);
		Assert.HasCount(2, saved.Entries);
		Assert.Contains(entry => entry.CommandId == "editor.unknown", saved.Entries);
	}

	[TestMethod]
	public void Constructor_UnsupportedSchemaVersion_Throws()
	{
		Assert.ThrowsExactly<InvalidDataException>(() => CreateService(new KeyBindingOverrides { Version = 0 }));
		Assert.ThrowsExactly<InvalidDataException>(() => CreateService(new KeyBindingOverrides { Version = 1 }));

		Assert.ThrowsExactly<InvalidDataException>(() =>
			CreateService(new KeyBindingOverrides { Version = KeyBindingOverrides.CurrentVersion + 1 })
		);

		Assert.ThrowsExactly<InvalidDataException>(() =>
			CreateService(new KeyBindingOverrides { Version = KeyBindingOverrides.CurrentVersion - 2 })
		);
	}

	[TestMethod]
	public void Constructor_TheVersionBeforeTheCurrentOne_LoadsAndWritesTheCurrentVersion()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingOverrides overrides = CreateOverrides(TestCommand.Save, (nameof(KeyCode.F5), 0));
		overrides.Version = KeyBindingOverrides.CurrentVersion - 1;

		KeyBindingService service = CreateService(overrides, saveOverrides: snapshot => (saved = snapshot) is not null);

		Assert.AreEqual(new KeyStroke(KeyCode.F5, KeyModifiers.None), service.GetBindings(TestCommand.Save)[0]);

		Assert.AreEqual(
			KeyBindingOutcome.Succeeded,
			service.ApplyAsync(TestCommand.Find, [new KeyStroke(KeyCode.F6, KeyModifiers.None)]).GetAwaiter().GetResult()
		);

		Assert.IsNotNull(saved);
		Assert.AreEqual(KeyBindingOverrides.CurrentVersion, saved.Version);
		Assert.AreEqual(KeyBindingOverrides.CurrentVersion - 1, overrides.Version, "The document the host holds is not changed.");
	}

	[TestMethod]
	public void Constructor_CurrentSchemaVersion_Loads()
	{
		var overrides = new KeyBindingOverrides { Version = KeyBindingOverrides.CurrentVersion };

		KeyBindingService service = CreateService(overrides);

		// The empty document loads over the catalog, so the catalog default is the one that dispatches.
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public void Constructor_NullOverrideGraph_Throws()
	{
		var nullList = new KeyBindingOverrides { Entries = null! };
		var nullEntry = new KeyBindingOverrides();

		nullEntry.Entries.Add(null!);
		var nullBindings = new KeyBindingOverrides();
		nullBindings.Entries.Add(new KeyBindingOverrideEntry { CommandId = "Save", Bindings = null! });
		var nullBindingEntry = new KeyBindingOverrides();
		nullBindingEntry.Entries.Add(new KeyBindingOverrideEntry { CommandId = "Save", Bindings = [null!] });
		var nullCommandId = new KeyBindingOverrides();
		nullCommandId.Entries.Add(new KeyBindingOverrideEntry { CommandId = null!, Bindings = [] });

		Assert.ThrowsExactly<InvalidDataException>(() => CreateService(nullList));
		Assert.ThrowsExactly<InvalidDataException>(() => CreateService(nullEntry));
		Assert.ThrowsExactly<InvalidDataException>(() => CreateService(nullBindings));
		Assert.ThrowsExactly<InvalidDataException>(() => CreateService(nullBindingEntry));
		Assert.ThrowsExactly<InvalidDataException>(() => CreateService(nullCommandId));
	}

	[TestMethod]
	public void Constructor_OverridesBindingAChordAndItsPrefix_Throws()
	{
		KeyBindingOverrides overrides = CreateChordOverrides(
			nameof(TestCommand.Save),
			[("K", (int)KeyModifiers.Control)],
			[("K", (int)KeyModifiers.Control), ("S", (int)KeyModifiers.Control)]
		);

		Assert.ThrowsExactly<InvalidDataException>(() => CreateChordService(overrides));
	}

	[TestMethod]
	public void Constructor_OverrideWithAnUnparsableStroke_SkipsTheWholeBinding()
	{
		// A chord with a missing stroke is not the declared chord, so the binding is dropped as a whole
		// and the command falls back to its catalog defaults.
		KeyBindingOverrides overrides = CreateChordOverrides(
			nameof(TestCommand.Save),
			[("nope", (int)KeyModifiers.Control), ("S", (int)KeyModifiers.Control)]
		);

		KeyBindingService service = CreateService(overrides);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	/// <summary>
	/// Pins that a binding which repeats a stroke loads as the chord it declares, with both strokes,
	/// and does not collapse into a one-stroke chord that would silently rebind the command.
	/// </summary>
	[TestMethod]
	public void Constructor_RepeatedStrokeInsideOneBinding_LoadsTheRepeatingChord()
	{
		KeyBindingOverrides overrides = CreateChordOverrides(
			nameof(TestCommand.Save),
			[("K", (int)KeyModifiers.Control), ("K", (int)KeyModifiers.Control)]
		);

		KeyBindingService service = CreateService(overrides);
		var expected = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.K, KeyModifiers.Control));

		Assert.HasCount(1, service.GetBindings(TestCommand.Save));
		Assert.AreEqual(expected, service.GetBindings(TestCommand.Save)[0]);
		Assert.IsTrue(service.TryGetCommandId(expected, null, out string? commandId));
		Assert.AreEqual(TestCommand.Save, commandId);
	}

	[TestMethod]
	public void Constructor_RepeatingChordOverrideBesideAChordThatSharesItsPrefix_LoadsBoth()
	{
		int control = (int)KeyModifiers.Control;
		KeyBindingOverrides overrides = CreateChordOverrides(nameof(TestCommand.Save), [("K", control), ("K", control)]);

		overrides.Entries.AddRange(CreateChordOverrides(nameof(TestCommand.Undo), [("K", control), ("Z", control)]).Entries);

		KeyBindingService service = CreateService(overrides);

		Assert.HasCount(1, service.GetBindings(TestCommand.Save));
		Assert.HasCount(1, service.GetBindings(TestCommand.Undo));
		Assert.IsTrue(service.IsChordPrefix(new KeyStroke(KeyCode.K, KeyModifiers.Control), null, _ => true));
	}

	[TestMethod]
	public void Constructor_OverrideThatMakesAChordTheStrictPrefixOfARepeatingChord_IsRejected()
	{
		int control = (int)KeyModifiers.Control;
		KeyBindingOverrides overrides = CreateChordOverrides(nameof(TestCommand.Save), [("K", control), ("K", control)]);

		overrides.Entries.AddRange(CreateOverrides(nameof(TestCommand.Undo), ("K", control)).Entries);

		Assert.ThrowsExactly<InvalidDataException>(() => CreateService(overrides));
	}
}
