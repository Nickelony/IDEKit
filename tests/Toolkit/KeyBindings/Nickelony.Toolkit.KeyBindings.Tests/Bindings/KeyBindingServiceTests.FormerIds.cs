using Nickelony.Testing;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;
using static Nickelony.Toolkit.KeyBindings.Tests.WarningLogTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Pins how the overrides a user saved under the former id of a command bind the command that has the id now.
/// </summary>
public sealed partial class KeyBindingServiceTests
{
	private static KeyBindingCatalog CreateRenamedCatalog(params string[] formerSaveIds)
	{
		return new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.Save, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.S, KeyModifiers.Control))
			{
				FormerCommandIds = formerSaveIds,
			},

			new KeyBindingDescriptor(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.Z, KeyModifiers.Control)),
		]);
	}

	[TestMethod]
	public void Constructor_AnOverrideSavedUnderAFormerId_BindsTheCommandThatHasTheIdNow()
	{
		var logger = new RecordingLogger();

		KeyBindingService service = CreateService(
			CreateOverrides("editor.save", ("F6", (int)KeyModifiers.None)),
			catalog: CreateRenamedCatalog("editor.save"),
			logger: logger
		);

		Assert.AreSequenceEqual(
			[new KeyStroke(KeyCode.F6, KeyModifiers.None)],
			[.. service.GetBindings(TestCommand.Save).Select(chord => chord.Strokes[0])]
		);

		Assert.IsTrue(service.TryGetCommandId(new KeyStroke(KeyCode.F6, KeyModifiers.None), context: null, out string? commandId));
		Assert.AreEqual(TestCommand.Save, commandId);

		Assert.IsEmpty(
			logger.Entries.Where(entry => entry.EventId.Id == 4005),
			"The entry is read as the entry of the current id, so it is no unknown command."
		);
	}

	[TestMethod]
	public async Task Apply_AfterAnEntryOfAFormerIdWasRead_SavesTheEntryUnderTheCurrentIdOnly()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(
			CreateOverrides("editor.save", ("F6", (int)KeyModifiers.None)),

			snapshot =>
			{
				saved = snapshot;
				return true;
			},

			catalog: CreateRenamedCatalog("editor.save")
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Undo, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));

		Assert.IsNotNull(saved);
		Assert.AreSequenceEqual([TestCommand.Save, TestCommand.Undo], [.. saved.Entries.Select(entry => entry.CommandId)], SequenceOrder.InAnyOrder);
	}

	[TestMethod]
	public async Task Reset_OfACommandWhoseOverrideWasSavedUnderAFormerId_RestoresTheDefaults()
	{
		KeyBindingService service = CreateService(
			CreateOverrides("editor.save", ("F6", (int)KeyModifiers.None)),
			catalog: CreateRenamedCatalog("editor.save")
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ResetAsync(TestCommand.Save));
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public void Constructor_EntriesForTheCurrentIdAndAFormerId_TakeTheCurrentOne()
	{
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(new KeyBindingOverrideEntry { CommandId = "editor.save", Bindings = [SingleStroke("F6", KeyModifiers.None)] });
		overrides.Entries.Add(new KeyBindingOverrideEntry { CommandId = TestCommand.Save, Bindings = [SingleStroke("F7", KeyModifiers.None)] });

		KeyBindingService service = CreateService(overrides, catalog: CreateRenamedCatalog("editor.save"));

		Assert.AreEqual(new KeyStroke(KeyCode.F7, KeyModifiers.None), service.GetBindings(TestCommand.Save).Single());
	}

	[TestMethod]
	public void Constructor_EntriesForSeveralFormerIds_TakeTheFirstOneTheDescriptorLists()
	{
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(new KeyBindingOverrideEntry { CommandId = "file.save", Bindings = [SingleStroke("F8", KeyModifiers.None)] });
		overrides.Entries.Add(new KeyBindingOverrideEntry { CommandId = "editor.save", Bindings = [SingleStroke("F6", KeyModifiers.None)] });

		KeyBindingService service = CreateService(overrides, catalog: CreateRenamedCatalog("editor.save", "file.save"));

		Assert.AreEqual(new KeyStroke(KeyCode.F6, KeyModifiers.None), service.GetBindings(TestCommand.Save).Single());
	}

	[TestMethod]
	public void Constructor_AnEntryForAnIdNeitherCurrentNorFormer_IsStillAnUnknownCommand()
	{
		var logger = new RecordingLogger();

		CreateService(CreateOverrides("editor.other", ("F6", (int)KeyModifiers.None)), catalog: CreateRenamedCatalog("editor.save"), logger: logger);

		AssertSingleWarning(logger, 4005, "editor.other");
	}

	[TestMethod]
	public void Constructor_TheDocumentTheHostPassed_IsLeftAsItWas()
	{
		KeyBindingOverrides overrides = CreateOverrides("editor.save", ("F6", (int)KeyModifiers.None));

		CreateService(overrides, catalog: CreateRenamedCatalog("editor.save"));

		Assert.AreEqual("editor.save", overrides.Entries.Single().CommandId);
	}

	[TestMethod]
	public async Task ReloadAsync_ADocumentWithAFormerId_BindsTheCommandThatHasTheIdNow()
	{
		var store = new ScriptedOverrideStore(new KeyBindingOverrides());
		KeyBindingService service = await KeyBindingService.CreateAsync(CreateRenamedCatalog("editor.save"), store);

		store.Next = CreateOverrides("editor.save", ("F6", (int)KeyModifiers.None));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ReloadAsync());
		Assert.AreEqual(new KeyStroke(KeyCode.F6, KeyModifiers.None), service.GetBindings(TestCommand.Save).Single());
	}

	[TestMethod]
	public void Validate_AFormerId_IsNoCallOfTheCurrentCommand()
	{
		KeyBindingService service = CreateService(
			CreateOverrides("editor.save", ("F6", (int)KeyModifiers.None)),
			catalog: CreateRenamedCatalog("editor.save")
		);

		Assert.AreEqual(
			KeyBindingOutcome.UnknownCommand,
			service.Validate("editor.save", []),
			"A call by a former id is no call of the current command."
		);
	}

	[TestMethod]
	public void FormerCommandIds_AreEmptyUntilSet()
	{
		var descriptor = new KeyBindingDescriptor(TestCommand.Save, KeyBindingRemappingPolicy.Remappable);
		Assert.IsEmpty(descriptor.FormerCommandIds);
	}

	[TestMethod]
	public void FormerCommandIds_NullEmptyTheIdOrARepeat_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new KeyBindingDescriptor(TestCommand.Save, KeyBindingRemappingPolicy.Remappable) { FormerCommandIds = null! }
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			_ = new KeyBindingDescriptor(TestCommand.Save, KeyBindingRemappingPolicy.Remappable) { FormerCommandIds = [" "] }
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			_ = new KeyBindingDescriptor(TestCommand.Save, KeyBindingRemappingPolicy.Remappable) { FormerCommandIds = [TestCommand.Save] }
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			_ = new KeyBindingDescriptor(TestCommand.Save, KeyBindingRemappingPolicy.Remappable) { FormerCommandIds = ["a", "a"] }
		);
	}

	[TestMethod]
	public void Catalog_AFormerIdThatIsTheIdOfAnotherCommandOrAFormerIdOfOne_Throws()
	{
		static KeyBindingDescriptor SaveFormerly(params string[] former) =>
			new(TestCommand.Save, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.S, KeyModifiers.Control)) { FormerCommandIds = former };

		static KeyBindingDescriptor UndoFormerly(params string[] former) =>
			new(TestCommand.Undo, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.Z, KeyModifiers.Control)) { FormerCommandIds = former };

		Assert.ThrowsExactly<ArgumentException>(() => new KeyBindingCatalog([SaveFormerly(TestCommand.Undo), UndoFormerly()]));
		Assert.ThrowsExactly<ArgumentException>(() => new KeyBindingCatalog([UndoFormerly(), SaveFormerly(TestCommand.Undo)]));
		Assert.ThrowsExactly<ArgumentException>(() => new KeyBindingCatalog([SaveFormerly("old"), UndoFormerly("old")]));
	}
}
