using System.IO;
using System.Text.Json;
using Nickelony.Toolkit.Commands;
#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the editor commands of the window through its command runner, as an agent reaches them: what they read of the open tabs, how they move
/// the editors, and which paths they refuse.
/// </summary>
[STATestClass]
public sealed class SampleEditorCommandTests
{
	private static async Task<CommandRunResult> RunAsync(SampleWorkbench workbench, string id, string? arguments = null)
	{
		string text = arguments is null ? id : $"{id} {arguments}";

		Assert.IsTrue(CommandRunRequest.TryParse(text, out CommandRunRequest? request, out string? error), error);

		return await workbench.Commands.Runner.RunAsync(request);
	}

	private static JsonElement Answer(CommandRunResult result)
	{
		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
		return result.Value ?? throw new AssertFailedException("The command answered nothing.");
	}

	private static string Json(object arguments) => JsonSerializer.Serialize(arguments);

	[TestMethod]
	public async Task GetContext_OfTheActiveDocument_AnswersItsSelectionTheOpenTabsAndTheirUnsavedState()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "alpha\nbeta gamma\n";
				workbench.Tabs.ActivePane = pane;

				pane.Editor.Select(6, 4);

				JsonElement answer = Answer(await RunAsync(workbench, "editor.getContext"));
				JsonElement active = answer.GetProperty("active");

				Assert.AreEqual(pane.FilePath, active.GetProperty("path").GetString());
				Assert.AreEqual("lua", active.GetProperty("language").GetString());
				Assert.AreEqual("beta", active.GetProperty("selectedText").GetString());
				Assert.AreEqual(1, active.GetProperty("selection").GetProperty("start").GetProperty("line").GetInt32());
				Assert.IsTrue(active.GetProperty("isDirty").GetBoolean());

				JsonElement open = answer.GetProperty("openDocuments");

				Assert.IsGreaterThan(0, open.GetArrayLength());

				JsonElement entry = open.EnumerateArray().Single(document => document.GetProperty("path").GetString() == pane.FilePath);

				Assert.IsTrue(entry.GetProperty("isActive").GetBoolean());
				Assert.IsTrue(entry.GetProperty("isDirty").GetBoolean());
			}
		);
	}

	[TestMethod]
	public async Task GoTo_AndSelect_MoveTheEditorOfTheNamedDocument()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "alpha\nbeta gamma\n";
				workbench.Tabs.ActivePane = pane;

				Answer(await RunAsync(workbench, "editor.goTo", Json(new { line = 1, character = 2, path = pane.FilePath })));

				Assert.AreEqual(8, pane.Editor.CaretOffset);
				Assert.AreEqual(0, pane.Editor.SelectionLength);

				Answer(await RunAsync(workbench, "editor.select", Json(new { startLine = 1, startCharacter = 5, endLine = 1, endCharacter = 10, path = pane.FilePath })));

				Assert.AreEqual("gamma", pane.Editor.SelectedText);

				Answer(await RunAsync(workbench, "editor.revealLine", Json(new { line = 0 })));

				Assert.AreEqual("gamma", pane.Editor.SelectedText);
			}
		);
	}

	[TestMethod]
	public async Task GoTo_APositionOutsideTheDocument_IsRefusedAndMovesNothing()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "alpha\nbeta\n";
				workbench.Tabs.ActivePane = pane;
				pane.Editor.CaretOffset = 2;

				CommandRunResult result = await RunAsync(workbench, "editor.goTo", Json(new { line = 9 }));

				Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
				StringAssert.Contains(result.Message, "lines 0 to 2");
				Assert.AreEqual(2, pane.Editor.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task OpenDocument_OfAFileThatIsNotOpen_ShowsItInATabAndMakesItActive()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string path = Path.Combine(workbench.Files.Root, "other.txt");

				await File.WriteAllTextAsync(path, "one\ntwo\n");

				JsonElement answer = Answer(await RunAsync(workbench, "editor.openDocument", Json(new { path })));

				Assert.AreEqual(path, answer.GetProperty("path").GetString());
				Assert.AreEqual(path, workbench.Tabs.ActivePane!.FilePath);
				Assert.AreEqual("one\ntwo\n", workbench.Tabs.ActivePane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task OpenDocument_OutsideTheOpenFolderOrOfAMissingFile_IsRefused()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string outside = Path.Combine(Path.GetDirectoryName(workbench.Files.Root)!, "outside.txt");

				CommandRunResult outsideResult = await RunAsync(workbench, "editor.openDocument", Json(new { path = outside }));

				Assert.AreEqual(CommandRunOutcome.InvalidArguments, outsideResult.Outcome);
				StringAssert.Contains(outsideResult.Message, "outside the workspace folders");

				CommandRunResult missing = await RunAsync(workbench, "editor.openDocument", Json(new { path = Path.Combine(workbench.Files.Root, "missing.txt") }));

				Assert.AreEqual(CommandRunOutcome.Unavailable, missing.Outcome);
			}
		);
	}

	[TestMethod]
	public async Task RunCommand_RunsAnActionCommandOfTheWindowAndRefusesTheOnesAnAgentMustNotReach()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "local a = 1   \nprint(a)  \n";
				workbench.Tabs.ActivePane = pane;

				Answer(await RunAsync(workbench, "editor.runCommand", Json(new { id = SampleCommandIds.TrimWhitespace })));

				Assert.AreEqual("local a = 1\nprint(a)\n", pane.Editor.Text.Replace("\r\n", "\n", StringComparison.Ordinal));

				foreach (string id in new[] { SampleCommandIds.Run, "editor.goTo", "no.such.command" })
				{
					CommandRunResult refused = await RunAsync(workbench, "editor.runCommand", Json(new { id }));
					Assert.AreEqual(CommandRunOutcome.InvalidArguments, refused.Outcome, id);
				}
			}
		);
	}
}
