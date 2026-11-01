using Nickelony.Testing;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;
using static Nickelony.Toolkit.KeyBindings.Tests.WarningLogTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

public sealed partial class KeyBindingServiceTests
{
	[TestMethod]
	public void CommandId_ThatDiffersOnlyByCase_IsAnotherCommand()
	{
		KeyBindingService service = CreateService(
			catalog: new CommandCatalog([
				new CommandDescriptor("editor.save", CommandRemappingPolicy.Remappable, new KeyStroke(KeyCode.S, KeyModifiers.Control)),
				new CommandDescriptor("Editor.Save", CommandRemappingPolicy.Remappable, new KeyStroke(KeyCode.F2, KeyModifiers.None)),
			])
		);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings("editor.save")[0]);
		Assert.AreEqual(new KeyStroke(KeyCode.F2, KeyModifiers.None), service.GetBindings("Editor.Save")[0]);
		Assert.IsEmpty(service.GetBindings("EDITOR.SAVE"));
		Assert.AreEqual(KeyBindingOutcome.UnknownCommand, service.Validate("EDITOR.SAVE", []));
	}

	[TestMethod]
	public void Constructor_OverrideEntryThatDiffersOnlyByCase_IsPreservedAndNeverApplied()
	{
		var logger = new RecordingLogger();
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(
			CreateOverrides("SAVE", ("X", (int)KeyModifiers.Control)),

			snapshot =>
			{
				saved = snapshot;
				return true;
			},

			logger
		);

		AssertSingleWarning(logger, 4005, "SAVE");
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, service.Apply(TestCommand.Build, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));

		Assert.IsNotNull(saved);
		Assert.Contains(entry => entry.SerializedId == "SAVE", saved.Entries);
	}

	[TestMethod]
	public void Constructor_OverrideEntriesWithEmptyIds_LoadAndArePreserved()
	{
		var logger = new RecordingLogger();
		KeyBindingOverrides? saved = null;

		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(new KeyBindingOverrideEntry { SerializedId = string.Empty, Bindings = [SingleStroke("X", KeyModifiers.Control)] });
		overrides.Entries.Add(new KeyBindingOverrideEntry { SerializedId = "   ", Bindings = [SingleStroke("Y", KeyModifiers.Control)] });

		KeyBindingService service = CreateService(
			overrides,

			snapshot =>
			{
				saved = snapshot;
				return true;
			},

			logger
		);

		Assert.HasCount(2, logger.Entries.Where(entry => entry.EventId.Id == 4005));
		Assert.AreEqual(KeyBindingOutcome.Succeeded, service.Apply(TestCommand.Build, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));

		Assert.IsNotNull(saved);
		Assert.Contains(entry => entry.SerializedId.Length == 0, saved.Entries);
		Assert.Contains(entry => entry.SerializedId == "   ", saved.Entries);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void EmptyOrWhitespaceCommandId_IsAnUnknownCommand(string commandId)
	{
		KeyBindingService service = CreateService();
		KeyChord[] proposal = [new KeyStroke(KeyCode.F5, KeyModifiers.None)];

		Assert.IsEmpty(service.GetBindings(commandId));
		Assert.AreEqual("unbound", service.GetDisplayText(commandId, "unbound"));
		Assert.AreEqual(KeyBindingOutcome.UnknownCommand, service.Validate(commandId, proposal));
		Assert.AreEqual(KeyBindingOutcome.UnknownCommand, service.Apply(commandId, proposal));
		Assert.AreEqual(KeyBindingOutcome.UnknownCommand, service.Reset(commandId));
	}

	[TestMethod]
	public void NullCommandId_Throws()
	{
		KeyBindingService service = CreateService();
		KeyChord[] proposal = [new KeyStroke(KeyCode.F5, KeyModifiers.None)];

		Assert.ThrowsExactly<ArgumentNullException>(() => service.GetBindings(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => service.GetDisplayText(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => service.Validate(null!, proposal));
		Assert.ThrowsExactly<ArgumentNullException>(() => service.Apply(null!, proposal));
		Assert.ThrowsExactly<ArgumentNullException>(() => service.Reset(null!));
	}
}
