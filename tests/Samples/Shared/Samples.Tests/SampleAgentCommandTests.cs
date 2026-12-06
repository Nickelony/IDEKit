using System.IO;
using System.Text.Json;
using Nickelony.Toolkit.Commands;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the commands an agent edits a document with, and the catalog the agent bridge serves. Each reads the answer
/// as JSON.
/// </summary>
[STATestClass]
public sealed class SampleAgentCommandTests
{
	private static Task<CommandRunResult> RunAsync<TArguments>(SampleWorkbench workbench, string id, TArguments arguments) =>
		workbench.Commands.Runner.RunAsync(CommandRunRequest.Create(id, arguments));

	private static JsonElement Answer(CommandRunResult result)
	{
		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
		return result.Value ?? throw new AssertFailedException("The command answered nothing.");
	}

	[TestMethod]
	public async Task ReplaceRange_ChangesADocumentThatIsNotActive_AsOneUndoStep()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "print(1)\n";
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				JsonElement answer = Answer(
					await RunAsync(
						workbench,
						SampleCommandIds.ReplaceRange,
						new ReplaceRangeArguments(Offset: 6, Length: 1, Text: "two words", Path: pane.FilePath)
					)
				);

				Assert.AreEqual("print(two words)\n", pane.Editor.Text);
				Assert.AreEqual(pane.FilePath, answer.GetProperty("path").GetString());
				Assert.AreEqual(pane.Editor.Text.Length, answer.GetProperty("textLength").GetInt32());

				pane.Editor.Undo();

				Assert.AreEqual("print(1)\n", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ReplaceRange_WithTheVersionTheDocumentHasNow_Applies()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = pane;
				pane.Editor.Text = "one";

				long version = Answer(await RunAsync(workbench, SampleCommandIds.ReadDocument, new ReadDocumentArguments()))
					.GetProperty("version")
					.GetInt64();

				JsonElement first = Answer(
					await RunAsync(
						workbench,
						SampleCommandIds.ReplaceRange,
						new ReplaceRangeArguments(Offset: 0, Length: 3, Text: "two", ExpectedVersion: version)
					)
				);

				long next = first.GetProperty("version").GetInt64();

				Assert.IsGreaterThan(version, next);

				Answer(
					await RunAsync(
						workbench,
						SampleCommandIds.ReplaceRange,
						new ReplaceRangeArguments(Offset: 0, Length: 3, Text: "three", ExpectedVersion: next)
					)
				);

				Assert.AreEqual("three", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ReplaceRange_AfterTheDocumentChanged_IsUnavailableAndLeavesTheText()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = pane;
				pane.Editor.Text = "one";

				long version = Answer(await RunAsync(workbench, SampleCommandIds.ReadDocument, new ReadDocumentArguments()))
					.GetProperty("version")
					.GetInt64();

				pane.Editor.Text = "changed by the user";

				CommandRunResult result = await RunAsync(
					workbench,
					SampleCommandIds.ReplaceRange,
					new ReplaceRangeArguments(Offset: 0, Length: 3, Text: "two", ExpectedVersion: version)
				);

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
				Assert.AreEqual("changed by the user", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	[DataRow(-1, 1)]
	[DataRow(0, -1)]
	[DataRow(4, 0)]
	[DataRow(2, 2)]
	[DataRow(1, int.MaxValue)]
	public async Task ReplaceRange_OutsideTheText_IsUnavailable(int offset, int length)
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = pane;
				pane.Editor.Text = "one";

				CommandRunResult result = await RunAsync(workbench, SampleCommandIds.ReplaceRange, new ReplaceRangeArguments(offset, length, "two"));

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
				Assert.AreEqual("one", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ReplaceText_ThatOccursOnce_ReplacesItAsOneUndoStep()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = pane;
				pane.Editor.Text = "prnt(1)\nprint(2)\n";

				Answer(await RunAsync(workbench, SampleCommandIds.ReplaceText, new ReplaceTextArguments("prnt(1)", "print(1)")));

				Assert.AreEqual("print(1)\nprint(2)\n", pane.Editor.Text);

				JsonElement undone = Answer(await RunAsync(workbench, SampleCommandIds.UndoDocument, new DocumentArguments(pane.FilePath)));

				Assert.AreEqual("prnt(1)\nprint(2)\n", pane.Editor.Text);
				Assert.AreEqual(pane.Editor.Text.Length, undone.GetProperty("textLength").GetInt32());
			}
		);
	}

	[TestMethod]
	[DataRow("print", DisplayName = "more than once")]
	[DataRow("absent", DisplayName = "not at all")]
	[DataRow("", DisplayName = "empty")]
	public async Task ReplaceText_ThatDoesNotOccurOnce_IsUnavailableAndLeavesTheText(string oldText)
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Tabs.ActivePane = pane;
				pane.Editor.Text = "print(1)\nprint(2)\n";

				CommandRunResult result = await RunAsync(workbench, SampleCommandIds.ReplaceText, new ReplaceTextArguments(oldText, "two"));

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
				Assert.AreEqual("print(1)\nprint(2)\n", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ReplaceText_WithARelativePath_StartsAtTheOpenFolder()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "one";
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				Answer(
					await RunAsync(workbench, SampleCommandIds.ReplaceText, new ReplaceTextArguments("one", "two", Path.GetFileName(pane.FilePath)))
				);

				Assert.AreEqual("two", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task Undo_WithNothingToUndo_IsUnavailable()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.Tabs.ActivePane = workbench.LuaPane();

				CommandRunResult result = await RunAsync(workbench, SampleCommandIds.UndoDocument, new DocumentArguments());

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
			}
		);
	}

	[TestMethod]
	public async Task OpenFile_WithARelativePath_StartsAtTheOpenFolder()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string path = Path.Combine(directory.Path, "lib", "extra.lua");

				File.WriteAllText(path, "return 1");

				JsonElement answer = Answer(
					await RunAsync(workbench, SampleCommandIds.OpenFile, new OpenFileArguments(Path.Combine("lib", "extra.lua")))
				);

				Assert.AreEqual(path, answer.GetProperty("path").GetString());
			}
		);
	}

	[TestMethod]
	public async Task SaveAll_AnswersTheFilesItWrote()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "print('all')\n";

				JsonElement answer = Answer(await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.SaveAll)));

				Assert.AreSequenceEqual([pane.FilePath], [.. answer.GetProperty("paths").EnumerateArray().Select(path => path.GetString())]);
				Assert.AreEqual("print('all')\n", File.ReadAllText(pane.FilePath));
			}
		);
	}

	[TestMethod]
	public async Task SaveAll_WithAFileTheSystemRefuses_SavesTheOthersAndIsUnavailable()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane lua = workbench.LuaPane();
				SamplePane settings = workbench.SettingsPane();

				lua.Editor.Text = "print('refused')\n";
				settings.Editor.Text += " ";

				File.SetAttributes(lua.FilePath, FileAttributes.ReadOnly);

				try
				{
					CommandRunResult result = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.SaveAll));

					Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
					Assert.Contains(lua.Title, result.Message!);
					Assert.AreEqual(settings.Editor.Text, File.ReadAllText(settings.FilePath));
				}
				finally
				{
					File.SetAttributes(lua.FilePath, FileAttributes.Normal);
				}
			}
		);
	}

	[TestMethod]
	public async Task SetSelection_InADocumentThatIsNotActive_SelectsTheRangeAndAnswersIt()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "local a = 1\n";
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				JsonElement answer = Answer(await RunAsync(workbench, SampleCommandIds.SetSelection, new SetSelectionArguments(6, 1, pane.FilePath)));

				Assert.AreEqual("a", pane.Editor.SelectedText);
				Assert.AreEqual("a", answer.GetProperty("text").GetString());
				Assert.AreEqual(7, answer.GetProperty("caretOffset").GetInt32());
			}
		);
	}

	[TestMethod]
	public async Task Save_WithAPath_WritesThatDocumentAndNotTheActiveOne()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane lua = workbench.LuaPane();
				SamplePane settings = workbench.SettingsPane();

				string settingsOnDisk = File.ReadAllText(settings.FilePath);

				lua.Editor.Text = "print('saved')\n";
				settings.Editor.Text += " ";
				workbench.Tabs.ActivePane = settings;

				JsonElement answer = Answer(await RunAsync(workbench, SampleCommandIds.Save, new DocumentArguments(lua.FilePath)));

				Assert.AreEqual(lua.FilePath, answer.GetProperty("path").GetString());
				Assert.AreEqual("print('saved')\n", File.ReadAllText(lua.FilePath));
				Assert.AreEqual(settingsOnDisk, File.ReadAllText(settings.FilePath));
			}
		);
	}

	[TestMethod]
	public async Task Save_ThatTheFileSystemRefuses_IsUnavailableWithTheReason()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "print('refused')\n";
				File.SetAttributes(pane.FilePath, FileAttributes.ReadOnly);

				try
				{
					CommandRunResult result = await RunAsync(workbench, SampleCommandIds.Save, new DocumentArguments(pane.FilePath));

					Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
					Assert.Contains("Could not save", result.Message!);
				}
				finally
				{
					File.SetAttributes(pane.FilePath, FileAttributes.Normal);
				}
			}
		);
	}

	[TestMethod]
	public async Task IsExposedToAgents_KeepsTheBridgeCommandsAndTheRunCommandFromAnAgent()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				string[] ids = [.. workbench.Commands.Catalog.Descriptors.Where(SampleAgentBridge.IsExposedToAgents).Select(command => command.Id)];

				foreach (
					string id in new[]
					{
						SampleCommandIds.Run,
						SampleCommandIds.StartAgentBridge,
						SampleCommandIds.StopAgentBridge,
						SampleCommandIds.ShowAgentSetup,
					}
				)
				{
					Assert.DoesNotContain(id, ids);
					Assert.IsTrue(workbench.Commands.Catalog.TryGetDescriptor(id, out _), id);
				}

				foreach (string id in new[] { SampleCommandIds.ReplaceRange, SampleCommandIds.ReadDocument, SampleCommandIds.Save })
					Assert.Contains(id, ids);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task EveryCommandAnAgentReaches_CarriesADescription()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				// The bridge refuses an interactive command and a preset, so an agent never reads their descriptions.
				CommandDescriptor[] reached =
				[
					.. workbench
						.Commands.Catalog.Descriptors.Where(SampleAgentBridge.IsExposedToAgents)
						.Where(command => command is { Kind: not CommandKind.Interactive, IsPreset: false }),
				];

				Assert.IsNotEmpty(reached);

				foreach (CommandDescriptor command in reached)
					Assert.IsFalse(string.IsNullOrWhiteSpace(command.Description), $"{command.Id} has no description.");

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task TheDescriptionOfReplaceText_CallsItTheSafeWayAndTheOneOfReplaceRangePointsAtIt()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.IsTrue(workbench.Commands.Catalog.TryGetDescriptor(SampleCommandIds.ReplaceText, out CommandDescriptor? replaceText));
				Assert.IsTrue(workbench.Commands.Catalog.TryGetDescriptor(SampleCommandIds.ReplaceRange, out CommandDescriptor? replaceRange));
				Assert.Contains("safe way", replaceText.Description!);
				Assert.Contains("exactly once", replaceText.Description!);
				Assert.Contains(SampleCommandIds.ReplaceText, replaceRange.Description!);
				Assert.Contains("Prefer", replaceRange.Description!);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task StartAgentBridge_WhileAnotherWindowServesTheName_ReportsItAndKeepsRunning()
	{
		using var directory = new TemporaryFolder("sample-");
		string name = Guid.NewGuid().ToString("N")[..16];

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				await using var other = Nickelony.Toolkit.Commands.Mcp.CommandMcpServer.Start(
					name,
					workbench.Commands.Runner,
					SampleAgentBridge.IsExposedToAgents,
					new Nickelony.Toolkit.Commands.Mcp.CommandMcpServerOptions { ApproveEveryRun = true }
				);

				var messages = new List<string>();
				workbench.StatusBar.StatusChanged += (_, e) => messages.Add(e.Message);

				workbench.AgentBridge.Start(workbench.Commands.Runner, name);

				Assert.HasCount(1, messages);
				Assert.DoesNotContain("is running", messages[0]);
			}
		);
	}

	[TestMethod]
	public async Task ShowAgentSetup_WithoutARunningBridge_AsksToStartItAndWritesNothing()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				var messages = new List<string>();
				var outputs = new List<OutputChangedEventArgs>();

				workbench.StatusBar.StatusChanged += (_, e) => messages.Add(e.Message);
				workbench.OutputLog.OutputChanged += (_, e) => outputs.Add(e);

				CommandRunResult result = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.ShowAgentSetup));

				Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
				Assert.IsNull(workbench.AgentBridge.DescribeSetup());
				Assert.IsFalse(outputs.Any(output => output.Reveal));
				Assert.IsTrue(messages.Any(message => message.Contains("Start the agent bridge", StringComparison.Ordinal)));
			}
		);
	}

	[TestMethod]
	public async Task ShowAgentSetup_WithARunningBridge_WritesTheLineOfEachAgentWithTheNameOfTheBridge()
	{
		using var directory = new TemporaryFolder("sample-");
		string name = Guid.NewGuid().ToString("N")[..16];

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.AgentBridge.Start(workbench.Commands.Runner, name);

				var outputs = new List<OutputChangedEventArgs>();
				workbench.OutputLog.OutputChanged += (_, e) => outputs.Add(e);

				CommandRunResult result = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.ShowAgentSetup));

				Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
				string setup = outputs.Single(output => output.Reveal).Output;

				Assert.Contains($"claude mcp add {name} --", setup);
				Assert.Contains($"codex mcp add {name} --", setup);
				Assert.Contains($"[mcp_servers.{name}]", setup);
				Assert.Contains(SampleAgentBridge.RelayArgument, setup);
			}
		);
	}
}
