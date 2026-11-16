using System.IO;
using Nickelony.Toolkit.Commands;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers what a save writes: the pass before it takes the final newline, the trim and the line endings
/// from the <c>.editorconfig</c> of the file.
/// </summary>
[STATestClass]
public sealed class SampleSavePassTests
{
	private static Task<CommandRunResult> SaveAsync(SampleWorkbench workbench, SamplePane pane) =>
		workbench.Commands.Runner.RunAsync(CommandRunRequest.Create(SampleCommandIds.Save, new DocumentArguments(pane.FilePath)));

	[TestMethod]
	public async Task Save_WithAnEditorConfig_WritesTheFinalNewlineTheTrimAndTheLineEndingsItAsksFor()
	{
		using var directory = new TemporaryDirectory("sample-");

		File.WriteAllText(
			Path.Combine(directory.Path, ".editorconfig"),
			"root = true\n[*]\ninsert_final_newline = true\ntrim_trailing_whitespace = true\nend_of_line = crlf\n"
		);

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "a  \nb\t\r\nc ";
				pane.Editor.CaretOffset = 0;

				CommandRunResult result = await SaveAsync(workbench, pane);

				Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
				Assert.AreEqual("a  \r\nb\r\nc\r\n", File.ReadAllText(pane.FilePath));
				Assert.AreEqual("a  \r\nb\r\nc\r\n", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task Save_WithAnEditorConfigThatSetsNothing_TrimsBecauseTheSettingsAskForIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		// A file that sets nothing stops the walk up, so no .editorconfig above the temporary folder reaches the test.
		File.WriteAllText(Path.Combine(directory.Path, ".editorconfig"), "root = true\n");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "a  \nb\t\nc ";
				pane.Editor.CaretOffset = pane.Editor.Text.Length;

				CommandRunResult result = await SaveAsync(workbench, pane);

				Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
				Assert.AreEqual("a\nb\nc ", File.ReadAllText(pane.FilePath));
			}
		);
	}

	[TestMethod]
	public async Task Save_WithAnEditorConfigThatKeepsTrailingWhitespace_LeavesIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		File.WriteAllText(Path.Combine(directory.Path, ".editorconfig"), "root = true\n[*]\ntrim_trailing_whitespace = false\n");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "a  \nb\t\n";

				CommandRunResult result = await SaveAsync(workbench, pane);

				Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
				Assert.AreEqual("a  \nb\t\n", File.ReadAllText(pane.FilePath));
			}
		);
	}
}
