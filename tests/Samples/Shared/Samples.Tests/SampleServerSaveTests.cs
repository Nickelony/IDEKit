using System.IO;
using Nickelony.Toolkit.Commands;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the save of a tab reaching a real Lua language server, which then diagnoses the other tabs of the folder.
/// </summary>
/// <remarks>
/// The test needs the LuaLS archive that <c>NICKELONY_LUA_LANGUAGE_SERVER_ARCHIVE</c> names, and it is inconclusive
/// without one.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.Integration)]
public sealed class SampleServerSaveTests
{
	// LuaLS waits 3 seconds by default (Lua.diagnostics.workspaceDelay) before it diagnoses the workspace after a save.
	private static readonly TimeSpan s_workspaceDiagnosticsWindow = TimeSpan.FromSeconds(5);

	private const int ServerTimeoutMilliseconds = 30_000;

	[TestMethod]
	public async Task Save_OfATabWhileTheLuaServerRuns_MakesTheServerDiagnoseTheOtherTab()
	{
		string? archive = Environment.GetEnvironmentVariable(SampleServerOptions.LuaArchiveVariable);

		if (archive is null || !File.Exists(archive))
		{
			Assert.Inconclusive(
				$"Set {SampleServerOptions.LuaArchiveVariable} to the LuaLS archive you downloaded; this repository does not provide one."
			);
		}

		using var directory = new TemporaryDirectory("sample-");
		string modulePath = Path.Combine(directory.Path, "lib", "util.lua");

		// The script calls a global that the module defines and one that nothing defines, which tells that the server analyzed the script.
		Directory.CreateDirectory(Path.GetDirectoryName(modulePath) ?? directory.Path);

		File.WriteAllText(Path.Combine(directory.Path, SampleFiles.LuaFileName), "defined_global()\nundefined_global()\n");
		File.WriteAllText(modulePath, "function defined_global() end\n");

		await SampleTestHost.RunAsync(async () =>
		{
			SampleWorkbench workbench = await SampleWorkbench.CreateAsync(new SampleFiles(directory.Path), new SampleServerOptions(archive, null));

			try
			{
				SamplePane script = workbench.LuaPane();
				SamplePane module = await workbench.Tabs.OpenAsync(modulePath);

				workbench.Tabs.ActivePane = script;

				await SampleTestHost.WaitUntilAsync(
					() => UndefinedGlobals(script).Contains("undefined_global"),
					"The server did not report the global that nothing defines.",
					ServerTimeoutMilliseconds
				);

				Assert.AreSequenceEqual(["undefined_global"], UndefinedGlobals(script));

				// A rename in the module leaves the script calling a global that nothing defines, but the server diagnoses the other tabs only on a save.
				await RunAsync(
					workbench,
					SampleCommandIds.ReplaceText,
					new ReplaceTextArguments("defined_global", "renamed_global", module.FilePath)
				);

				await Task.Delay(s_workspaceDiagnosticsWindow);

				Assert.AreSequenceEqual(
					["undefined_global"],
					UndefinedGlobals(script),
					"A change alone must not make the server diagnose the other tab."
				);

				await RunAsync(workbench, SampleCommandIds.Save, new DocumentArguments(module.FilePath));

				await SampleTestHost.WaitUntilAsync(
					() => UndefinedGlobals(script).Contains("defined_global"),
					"The save did not make the server diagnose the tab that calls the renamed global.",
					ServerTimeoutMilliseconds
				);
			}
			finally
			{
				await workbench.DisposeAsync();
			}
		});
	}

	// The names that the server reports as globals nothing defines in the diagnostics of the tab, which read "Undefined global `name`."
	private static string[] UndefinedGlobals(SamplePane pane)
	{
		return
		[
			.. (pane.Session.Language.Diagnostics?.Current ?? [])
				.Where(diagnostic => diagnostic.Code == "undefined-global")
				.Select(diagnostic => diagnostic.Message.Split('`')[1])
				.Order(StringComparer.Ordinal),
		];
	}

	private static async Task RunAsync<TArguments>(SampleWorkbench workbench, string id, TArguments arguments)
	{
		CommandRunResult result = await workbench.Commands.Runner.RunAsync(CommandRunRequest.Create(id, arguments));
		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
	}
}
