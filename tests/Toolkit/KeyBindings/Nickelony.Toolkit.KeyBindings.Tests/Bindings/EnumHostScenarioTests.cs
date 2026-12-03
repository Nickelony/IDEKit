using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Pins the enum host of the key bindings guide: a host that keeps its commands in an enum converts to the string
/// ids of the key bindings through a table of literals, so the override file holds the literal and not the name
/// of the member.
/// </summary>
[TestClass]
public sealed class EnumHostScenarioTests
{
	private enum EditorCommand
	{
		None,
		Save,
		SaveAll,
		Undo,
	}

	private static class EditorCommandIds
	{
		private static readonly Dictionary<EditorCommand, string> s_ids = new()
		{
			[EditorCommand.Save] = "editor.save",
			[EditorCommand.SaveAll] = "editor.saveAll",
			[EditorCommand.Undo] = "editor.undo",
		};

		private static readonly Dictionary<string, EditorCommand> s_commands = s_ids.ToDictionary(
			pair => pair.Value,
			pair => pair.Key,
			StringComparer.Ordinal
		);

		internal static string IdOf(EditorCommand command) => s_ids[command];

		internal static bool TryGetCommand(string id, out EditorCommand command) => s_commands.TryGetValue(id, out command);
	}

	private static KeyBindingCatalog CreateCatalog()
	{
		return new([
			new KeyBindingDescriptor(
				EditorCommandIds.IdOf(EditorCommand.Save),
				KeyBindingRemappingPolicy.Remappable,
				new KeyStroke(KeyCode.S, KeyModifiers.Control)
			),

			new KeyBindingDescriptor(
				EditorCommandIds.IdOf(EditorCommand.Undo),
				KeyBindingRemappingPolicy.Remappable,
				new KeyStroke(KeyCode.Z, KeyModifiers.Control)
			),
		]);
	}

	private static KeyBindingDispatcher CreateDispatcher(KeyBindingService service, Func<EditorCommand, bool> canRun, List<EditorCommand> run)
	{
		return new KeyBindingDispatcher(
			service,

			new KeyBindingDispatcherHooks(
				id => EditorCommandIds.TryGetCommand(id, out EditorCommand command) && canRun(command),

				id =>
				{
					if (EditorCommandIds.TryGetCommand(id, out EditorCommand command))
						run.Add(command);
				}
			)
		);
	}

	[TestMethod]
	public void Dispatch_AnEnumHost_RunsTheCommandOfTheChordThroughItsTable()
	{
		KeyBindingService service = KeyBindingTestHelpers.CreateService(catalog: CreateCatalog());
		List<EditorCommand> run = [];

		KeyBindingDispatcher dispatcher = CreateDispatcher(service, _ => true, run);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.Control), context: null));
		Assert.AreSequenceEqual([EditorCommand.Save], [.. run]);
	}

	[TestMethod]
	public void Dispatch_AnEnumHostWhoseCommandCannotRun_LeavesTheStrokeUnhandled()
	{
		KeyBindingService service = KeyBindingTestHelpers.CreateService(catalog: CreateCatalog());
		List<EditorCommand> run = [];

		KeyBindingDispatcher dispatcher = CreateDispatcher(service, command => command != EditorCommand.Undo, run);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.Z, KeyModifiers.Control), context: null));
		Assert.IsEmpty(run);
	}

	[TestMethod]
	public void GetShortcutText_AnEnumHost_ReadsTheShortcutByTheIdOfTheCommand()
	{
		KeyBindingService service = KeyBindingTestHelpers.CreateService(catalog: CreateCatalog());
		Assert.AreEqual("Control+S", service.GetShortcutText(EditorCommandIds.IdOf(EditorCommand.Save)));
	}

	[TestMethod]
	public async Task Apply_AnEnumHost_PersistsTheLiteralOfTheTableAndNotTheNameOfTheMember()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = KeyBindingTestHelpers.CreateService(
			catalog: CreateCatalog(),

			saveOverrides: snapshot =>
			{
				saved = snapshot;
				return true;
			}
		);

		string id = EditorCommandIds.IdOf(EditorCommand.Save);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(id, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));

		Assert.IsNotNull(saved);
		Assert.AreEqual("editor.save", saved.Entries.Single().CommandId);
		Assert.AreNotEqual(nameof(EditorCommand.Save), saved.Entries.Single().CommandId);
	}

	[TestMethod]
	public void Constructor_AnEnumHost_AppliesTheSavedBindingsOfTheLiteralId()
	{
		KeyBindingService service = KeyBindingTestHelpers.CreateService(
			CreateOverrides("editor.save", ("F6", (int)KeyModifiers.None)),
			catalog: CreateCatalog()
		);

		Assert.AreEqual(new KeyStroke(KeyCode.F6, KeyModifiers.None), service.GetBindings(EditorCommandIds.IdOf(EditorCommand.Save))[0]);
	}

	[TestMethod]
	public void Constructor_AnEnumHost_IgnoresSavedBindingsOfTheNameOfTheMember()
	{
		KeyBindingService service = KeyBindingTestHelpers.CreateService(
			CreateOverrides(nameof(EditorCommand.Save), ("F6", (int)KeyModifiers.None)),
			catalog: CreateCatalog()
		);

		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(EditorCommandIds.IdOf(EditorCommand.Save))[0]);
	}

	[TestMethod]
	public void Table_NamesEveryMemberOfTheEnumExceptNoneWithAnIdOfItsOwn()
	{
		EditorCommand[] commands = [.. Enum.GetValues<EditorCommand>().Where(command => command != EditorCommand.None)];
		string[] ids = [.. commands.Select(EditorCommandIds.IdOf)];

		Assert.HasCount(ids.Distinct(StringComparer.Ordinal).Count(), ids);

		foreach (EditorCommand command in commands)
		{
			Assert.IsTrue(EditorCommandIds.TryGetCommand(EditorCommandIds.IdOf(command), out EditorCommand roundTrip));
			Assert.AreEqual(command, roundTrip);
		}

		Assert.IsFalse(EditorCommandIds.TryGetCommand("editor.unknown", out _));
	}
}
