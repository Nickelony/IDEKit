using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Commands.Surface;
using Nickelony.Toolkit.KeyBindings;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Verifies how the sample uses the details of a command: a former id, a search alias, a title that follows the caret,
/// a single run and the context menu of an editor.
/// </summary>
[STATestClass]
public sealed class SampleCommandLookupTests
{
	[TestMethod]
	public async Task GoToDefinition_StillAnswersToItsFormerId_InTheCatalogAndInTheKeyBindings()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.IsTrue(workbench.Commands.Catalog.TryGetDescriptor(SampleCommandIds.FormerGoToDefinition, out CommandDescriptor? found));
				Assert.AreEqual(SampleCommandIds.GoToDefinition, found.Id);

				KeyBindingDescriptor descriptor = workbench.Commands.KeyBindings.Descriptors.Single(entry =>
					entry.CommandId == SampleCommandIds.GoToDefinition
				);

				Assert.AreSequenceEqual([SampleCommandIds.FormerGoToDefinition], descriptor.FormerCommandIds);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	[DataRow(SampleCommandIds.TransposeCharacters, SampleCommandIds.FormerTransposeCharacters)]
	[DataRow(SampleCommandIds.TransposeWords, SampleCommandIds.FormerTransposeWords)]
	public async Task ATransposeCommand_StillAnswersToItsFormerId_InTheCatalogAndInTheKeyBindings(string commandId, string formerId)
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.IsTrue(workbench.Commands.Catalog.TryGetDescriptor(formerId, out CommandDescriptor? found));
				Assert.AreEqual(commandId, found.Id);

				KeyBindingDescriptor descriptor = workbench.Commands.KeyBindings.Descriptors.Single(entry => entry.CommandId == commandId);

				Assert.AreSequenceEqual([formerId], descriptor.FormerCommandIds);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ToggleBookmark_IsTitledByWhatItDoesToTheCaretLine_AndTheSearchFindsItByAnAlias()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.Tabs.ActivePane = workbench.LuaPane();

				CommandDescriptor bookmark = workbench.Commands.Catalog.Descriptors.Single(descriptor =>
					descriptor.Id == SampleCommandIds.ToggleBookmark
				);

				Assert.AreEqual("Add bookmark", bookmark.GetContextTitle());

				workbench.Commands.RunCommand(SampleCommandIds.ToggleBookmark);

				Assert.AreEqual("Remove bookmark", bookmark.GetContextTitle());

				SurfaceCommand item = workbench
					.Commands.Surface.Menus.SelectMany(menu => menu.Entries.OfType<SurfaceCommand>())
					.Single(command => command.CommandId == SampleCommandIds.ToggleBookmark);

				workbench.Commands.Surface.Refresh();

				Assert.AreEqual("Remove bookmark", item.Title);

				workbench.Commands.QuickPick.Controller.Open(">mark line");

				Assert.IsTrue(await workbench.Commands.QuickPick.Controller.AcceptAsync());
				Assert.AreEqual("Add bookmark", bookmark.GetContextTitle(), "The alias found the command, and accepting it ran it again.");
			}
		);
	}

	[TestMethod]
	public async Task RunCommand_IsASingleRunCommand()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.IsTrue(workbench.Commands.Catalog.Descriptors.Single(descriptor => descriptor.Id == SampleCommandIds.Run).IsSingleRun);
				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task EditorContextMenu_ListsOnlyCommandsOfTheCatalog_WithTheClipboardFirst()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				workbench.Tabs.ActivePane = workbench.LuaPane();

				using SurfaceContextMenu menu = workbench.Commands.Surface.CreateContextMenu(workbench.Commands.EditorContextMenu);

				string[] ids = [.. menu.Entries.OfType<SurfaceCommand>().Select(command => command.CommandId)];

				Assert.AreSequenceEqual([SampleCommandIds.Cut, SampleCommandIds.Copy, SampleCommandIds.Paste], ids.Take(3));
				Assert.Contains(SampleCommandIds.GoToDefinition, ids);
				Assert.IsFalse(menu.Entries[0] is SurfaceSeparator || menu.Entries[^1] is SurfaceSeparator);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task TheGestures_DoubleShiftOpensThePalette_AndTheMiddleButtonIsABindingOfGoToDefinition()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				var ran = new List<string>();

				workbench.Commands.Runner.CommandRunCompleted += (_, e) => ran.Add(e.Request.CommandId);

				Assert.AreEqual(
					KeyStrokeDispatchOutcome.Dispatched,
					workbench.Commands.KeyBindings.Dispatch(new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.None))
				);

				Assert.AreSequenceEqual([SampleCommandIds.CommandPalette], ran);

				KeyBindingDescriptor definition = workbench.Commands.KeyBindings.Descriptors.Single(entry =>
					entry.CommandId == SampleCommandIds.GoToDefinition
				);

				Assert.Contains(
					new KeyStroke(KeyCode.MouseMiddle, KeyModifiers.None),
					[.. definition.DefaultBindings.Select(chord => chord.Strokes[0])]
				);

				Assert.IsNotEmpty(workbench.Commands.KeyBindings.GetShortcutText(SampleCommandIds.CommandPalette), "The palette shows its shortcut.");

				return Task.CompletedTask;
			}
		);
	}
}
