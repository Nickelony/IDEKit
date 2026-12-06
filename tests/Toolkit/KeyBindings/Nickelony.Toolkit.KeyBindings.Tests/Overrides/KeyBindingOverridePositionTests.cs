using System.Text.Json;
using System.Xml.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Testing;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;
using Nickelony.Toolkit.KeyBindings.Testing;
using Nickelony.Toolkit.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers how the override document stores a stroke by position, and the schema version that makes a reader
/// of an earlier build refuse it.
/// </summary>
[TestClass]
public sealed class KeyBindingOverridePositionTests
{
	private static KeyStroke Position(KeyCode key, KeyModifiers modifiers = KeyModifiers.Control) => new(key, modifiers, KeyStrokeKind.Position);

	private static KeyBindingOverrideCodec CreateCodec(ILogger? logger = null) => new(logger ?? NullLogger.Instance);

	[TestMethod]
	public void CreateBinding_AStrokeByPosition_StoresTheBracketedMemberName()
	{
		KeyBindingOverrideChord binding = KeyBindingOverrideCodec.CreateBinding(new KeyChord(Position(KeyCode.W)));

		KeyBindingOverrideStroke stroke = Assert.ContainsSingle(binding.Strokes);

		Assert.AreEqual("[W]", stroke.KeyName);
		Assert.AreEqual("Control", stroke.Modifiers);
	}

	[TestMethod]
	public void CreateBinding_AMainRowDigitByPosition_StoresTheMemberNameAndNotTheNumeral()
	{
		KeyBindingOverrideChord binding = KeyBindingOverrideCodec.CreateBinding(new KeyChord(Position(KeyCode.D1, KeyModifiers.None)));
		Assert.AreEqual("[D1]", binding.Strokes[0].KeyName);
	}

	[TestMethod]
	public void EveryKeyOfThePositionSet_RoundTripsByPositionThroughTheCodec()
	{
		KeyBindingOverrideCodec codec = CreateCodec();

		foreach (KeyCode place in Enum.GetValues<KeyCode>().Where(TestKeyLayouts.IsPlace))
		{
			var chord = new KeyChord(Position(place, KeyModifiers.Control | KeyModifiers.Shift));

			KeyChord? parsed = codec.ParseBinding(KeyBindingOverrideCodec.CreateBinding(chord), "Save", logDiagnostics: false);

			Assert.IsNotNull(parsed, place.ToString());
			Assert.AreEqual(chord, parsed.Value, place.ToString());
		}
	}

	[TestMethod]
	public void ParseBinding_AChordOfBothKinds_KeepsEachKind()
	{
		var chord = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), Position(KeyCode.W, KeyModifiers.None));

		KeyChord? parsed = CreateCodec().ParseBinding(KeyBindingOverrideCodec.CreateBinding(chord), "Save", logDiagnostics: false);

		Assert.AreEqual(chord, parsed);
	}

	/// <summary>
	/// The codec reads the bracketed form strictly: a bracket, the exact member name of a key of the position set,
	/// a bracket.
	/// </summary>
	[TestMethod]
	[DataRow("[F5]")]
	[DataRow("[Enter]")]
	[DataRow("[Oem8]")]
	[DataRow("[1]")]
	[DataRow("[w]")]
	[DataRow("[ W]")]
	[DataRow("[W ]")]
	[DataRow("[62]")]
	[DataRow("[]")]
	[DataRow("[W")]
	[DataRow("W]")]
	[DataRow("[[W]]")]
	public void ParseBinding_ABracketedNameThatIsNoMemberOfThePositionSet_SkipsTheBindingWithTheDiagnosticOfAnInvalidKeyName(string keyName)
	{
		var logger = new RecordingLogger();
		var binding = new KeyBindingOverrideChord();

		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = keyName, Modifiers = "" });

		Assert.IsNull(CreateCodec(logger).ParseBinding(binding, "Save", logDiagnostics: true));
		AssertSingleWarning(logger, eventId: 4003, commandId: "Save", keyName);
	}

	private static void AssertSingleWarning(RecordingLogger logger, int eventId, string commandId, string keyName)
	{
		RecordingLogger.LogEntry entry = Assert.ContainsSingle(
			candidate => candidate.EventId.Id == eventId && candidate.Level == LogLevel.Warning,
			logger.Entries
		);

		Assert.Contains(commandId, entry.Message);
		Assert.Contains(keyName, entry.Message);
	}

	[TestMethod]
	public void SerializedDocument_OfAStrokeByPosition_HasTheBracketedKeyInBothFormats()
	{
		var overrides = new KeyBindingOverrides();
		overrides.Entries.Add(KeyBindingOverrideCodec.CreateEntry("Forward", [new KeyChord(Position(KeyCode.W, KeyModifiers.None))]));

		string json = JsonSerializer.Serialize(overrides);

		Assert.Contains("\"key\":\"[W]\"", json);

		var serializer = new XmlSerializer(typeof(KeyBindingOverrides));
		using var writer = new StringWriter();

		serializer.Serialize(writer, overrides);

		Assert.Contains("Key=\"[W]\"", writer.ToString());

		KeyBindingOverrides loaded = JsonSerializer.Deserialize<KeyBindingOverrides>(json)!;

		Assert.AreEqual("[W]", loaded.Entries[0].Bindings[0].Strokes[0].KeyName);
	}

	[TestMethod]
	public void CurrentVersion_IsOneAboveTheVersionThatStoredTheModifiersAsNumbers() => Assert.AreEqual(5, KeyBindingOverrides.CurrentVersion);

	/// <summary>
	/// A document of the version before stores the modifiers as numbers and reads unchanged, and the next write stamps
	/// the current version.
	/// </summary>
	[TestMethod]
	public async Task ADocumentOfTheVersionBefore_ReadsUnchangedAndIsWrittenAtTheCurrentVersion()
	{
		KeyBindingOverrides? saved = null;

		var document = new KeyBindingOverrides { Version = KeyBindingOverrides.CurrentVersion - 1 };
		document.Entries.Add(KeyBindingOverrideCodec.CreateEntry(TestCommand.Save, [new KeyChord(new KeyStroke(KeyCode.F5, KeyModifiers.None))]));

		var store = new RecordingOverrideStore(document, snapshot => (saved = snapshot) is not null);

		KeyBindingService service = await KeyBindingService.CreateAsync(
			KeyBindingTestHelpers.CreateCatalog(),
			store,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreSequenceEqual([new KeyChord(new KeyStroke(KeyCode.F5, KeyModifiers.None))], [.. service.GetBindings(TestCommand.Save)]);

		await service.ApplyAsync(
			TestCommand.Build,
			[new KeyChord(new KeyStroke(KeyCode.F8, KeyModifiers.None))],
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsNotNull(saved);
		Assert.AreEqual(KeyBindingOverrides.CurrentVersion, saved.Version);
	}

	/// <summary>
	/// A document of the version before keeps the entry of a command the catalog lacks, and the next write stamps the
	/// current version over it, so its flag numbers become names and a stroke that did not read stays as stored.
	/// </summary>
	[TestMethod]
	public async Task ADocumentOfTheVersionBefore_IsWrittenWithTheFlagNumbersOfItsKeptEntriesAsNames()
	{
		KeyBindingOverrides? saved = null;

		var document = new KeyBindingOverrides { Version = KeyBindingOverrides.CurrentVersion - 1 };
		document.Entries.Add(KeyBindingTestHelpers.CreateOverridesWithModifierText("editor.unknown", "K", "6").Entries[0]);
		document.Entries.Add(KeyBindingTestHelpers.CreateOverridesWithModifierText("editor.other", "K", "99").Entries[0]);

		var store = new RecordingOverrideStore(document, snapshot => (saved = snapshot) is not null);

		KeyBindingService service = await KeyBindingService.CreateAsync(
			KeyBindingTestHelpers.CreateCatalog(),
			store,
			cancellationToken: TestContext.CancellationToken
		);

		await service.ApplyAsync(
			TestCommand.Build,
			[new KeyChord(new KeyStroke(KeyCode.F8, KeyModifiers.None))],
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsNotNull(saved);
		Assert.AreEqual("Control, Shift", saved.Find("editor.unknown")?.Bindings[0].Strokes[0].Modifiers);
		Assert.AreEqual("99", saved.Find("editor.other")?.Bindings[0].Strokes[0].Modifiers);
		Assert.AreEqual("6", document.Entries[0].Bindings[0].Strokes[0].Modifiers, "The document the host holds is not changed.");
	}

	[TestMethod]
	public async Task ADocumentTwoVersionsBack_IsRefusedWhole()
	{
		var store = new RecordingOverrideStore(new KeyBindingOverrides { Version = KeyBindingOverrides.CurrentVersion - 2 });

		await Assert.ThrowsExactlyAsync<NotSupportedException>(async () =>
			await KeyBindingService.CreateAsync(KeyBindingTestHelpers.CreateCatalog(), store, cancellationToken: TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task ReloadAsync_ADocumentTwoVersionsBack_AnswersInvalidOverridesAndKeepsTheBindings()
	{
		var current = new KeyBindingOverrides();
		var store = new ScriptedOverrideStore(current);

		KeyBindingService service = await KeyBindingService.CreateAsync(
			KeyBindingTestHelpers.CreateCatalog(),
			store,
			cancellationToken: TestContext.CancellationToken
		);

		store.Next = new KeyBindingOverrides { Version = KeyBindingOverrides.CurrentVersion - 2 };

		Assert.AreEqual(KeyBindingOutcome.InvalidOverrides, await service.ReloadAsync(TestContext.CancellationToken));
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task ReloadAsync_ADocumentOfTheVersionBefore_IsApplied()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());

		KeyBindingService service = await KeyBindingService.CreateAsync(
			KeyBindingTestHelpers.CreateCatalog(),
			store,
			cancellationToken: TestContext.CancellationToken
		);

		store.Next = KeyBindingTestHelpers.CreateOverrides(TestCommand.Save, (nameof(KeyCode.F5), 0));
		store.Next.Version = KeyBindingOverrides.CurrentVersion - 1;

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ReloadAsync(TestContext.CancellationToken));
		Assert.AreEqual(new KeyStroke(KeyCode.F5, KeyModifiers.None), service.GetBindings(TestCommand.Save)[0]);
	}

	/// <summary>A document of strokes by character loads as it did before the version rose.</summary>
	[TestMethod]
	public async Task ADocumentOfCharacterStrokesOnly_LoadsUnchanged()
	{
		KeyBindingOverrides overrides = KeyBindingTestHelpers.CreateOverrides(TestCommand.Save, (nameof(KeyCode.F5), 0));

		KeyBindingService service = await KeyBindingService.CreateAsync(
			KeyBindingTestHelpers.CreateCatalog(),
			new RecordingOverrideStore(overrides),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(new KeyStroke(KeyCode.F5, KeyModifiers.None), service.GetBindings(TestCommand.Save)[0]);
		Assert.AreEqual(KeyStrokeKind.Character, service.GetBindings(TestCommand.Save)[0].Strokes[0].Kind);
	}

	[TestMethod]
	public async Task ADocumentWithAPositionStroke_LoadsTheBindingByPosition()
	{
		KeyBindingOverrides overrides = KeyBindingTestHelpers.CreateOverrides(TestCommand.Save, ("[W]", (int)KeyModifiers.Control));

		KeyBindingService service = await KeyBindingService.CreateAsync(
			KeyBindingTestHelpers.CreateCatalog(),
			new RecordingOverrideStore(overrides),
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(Position(KeyCode.W), service.GetBindings(TestCommand.Save)[0].Strokes[0]);
	}

	/// <summary>
	/// A document whose map build reads no layout loads the same under every layout, so a document written under QWERTZ
	/// does not fail under QWERTY.
	/// </summary>
	[TestMethod]
	public async Task ADocumentWithCollidingSpellings_LoadsUnderAnyLayout()
	{
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(KeyBindingOverrideCodec.CreateEntry(TestCommand.Save, [new KeyChord(Position(KeyCode.Z))]));
		overrides.Entries.Add(KeyBindingOverrideCodec.CreateEntry(TestCommand.Undo, [new KeyChord(new KeyStroke(KeyCode.W, KeyModifiers.Control))]));

		foreach (KeyLayout layout in new[] { TestKeyLayouts.Qwerty, TestKeyLayouts.Azerty, TestKeyLayouts.Qwertz })
		{
			KeyBindingService service = await KeyBindingService.CreateAsync(
				catalog: KeyBindingTestHelpers.CreateCatalog(),
				overridesStore: new RecordingOverrideStore(overrides),
				options: new KeyBindingServiceOptions { LayoutSource = new FakeKeyboard(layout) },
				cancellationToken: TestContext.CancellationToken
			);

			Assert.AreEqual(Position(KeyCode.Z), service.GetBindings(TestCommand.Save)[0].Strokes[0]);
		}
	}

	public required TestContext TestContext { get; set; }
}
