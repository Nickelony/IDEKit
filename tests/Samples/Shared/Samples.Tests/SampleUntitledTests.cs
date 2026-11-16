using System.IO;
using Nickelony.Toolkit.Commands;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the documents that have no file yet: the new file command, and what a save, a save as and a close
/// do with them.
/// </summary>
[STATestClass]
public sealed class SampleUntitledTests
{
	private static Task<CommandRunResult> RunAsync(SampleWorkbench workbench, string id) =>
		workbench.Commands.Runner.RunAsync(new CommandRunRequest(id));

	private static Task<CommandRunResult> RunAsync<TArguments>(SampleWorkbench workbench, string id, TArguments arguments) =>
		workbench.Commands.Runner.RunAsync(CommandRunRequest.Create(id, arguments));

	private static async Task<SamplePane> NewFileAsync(SampleWorkbench workbench)
	{
		CommandRunResult result = await RunAsync(workbench, SampleCommandIds.NewFile);

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);

		OpenedFile opened = result.ReadValue<OpenedFile>()!;

		return workbench.Tabs.Panes.Find(opened.Path) ?? throw new AssertFailedException($"No tab shows {opened.Path}.");
	}

	private static async Task WaitForTextAsync(SamplePane pane, string text)
	{
		for (int attempt = 0; attempt < 400 && pane.Editor.Text != text; attempt++)
			await Task.Delay(25);

		Assert.AreEqual(text, pane.Editor.Text);
	}

	[TestMethod]
	public async Task NewFile_OpensAnUntitledTabThatIsCleanAndNamedFromItsUri()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				int tabs = workbench.Tabs.Panes.Count;

				CommandRunResult first = await RunAsync(workbench, SampleCommandIds.NewFile);
				OpenedFile opened = first.ReadValue<OpenedFile>()!;
				SamplePane pane = workbench.Tabs.Panes.Find(opened.Path)!;

				Assert.AreEqual(CommandRunOutcome.Completed, first.Outcome, first.Message);
				Assert.AreEqual("untitled:Untitled-1", opened.Path);
				Assert.AreEqual("Untitled-1", opened.Title);
				Assert.AreEqual("Untitled-1", pane.Title);
				Assert.IsTrue(pane.IsUntitled);
				Assert.AreEqual(tabs + 1, workbench.Tabs.Panes.Count);
				Assert.AreSame(pane, workbench.Tabs.ActivePane);
				Assert.AreEqual(string.Empty, pane.Editor.Text);
				Assert.IsFalse(pane.View.IsDirty);

				SamplePane second = await NewFileAsync(workbench);

				Assert.AreEqual("Untitled-2", second.Title);
			}
		);
	}

	[TestMethod]
	public async Task ASplitOfAnUntitledDocument_ShowsTheSameDocument_AndFollowsItsSaveAs()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await NewFileAsync(workbench);
				SamplePane split = (await workbench.Tabs.SplitAsync(pane))!;

				Assert.AreEqual("Untitled-1 (2)", split.Title);
				Assert.IsTrue(split.IsUntitled);

				pane.Editor.Text = "typed";
				await WaitForTextAsync(split, "typed");

				string path = Path.Combine(directory.Path, "saved.txt");

				CommandRunResult saved = await RunAsync(workbench, SampleCommandIds.SaveAsTo, new SaveAsToArguments(path));

				Assert.AreEqual(CommandRunOutcome.Completed, saved.Outcome, saved.Message);
				Assert.AreEqual(path, saved.ReadValue<SavedFile>()!.Path);
				Assert.AreEqual("typed", await File.ReadAllTextAsync(path));

				foreach (SamplePane view in new[] { pane, split })
				{
					Assert.AreEqual(path, view.FilePath);
					Assert.IsFalse(view.IsUntitled);
					Assert.IsFalse(view.View.IsDirty);
				}

				Assert.AreEqual("saved.txt", pane.Title);
				Assert.AreEqual("saved.txt (2)", split.Title);
			}
		);
	}

	[TestMethod]
	public async Task SaveAs_GivesTheTabTheFile_AndTheNameOfTheUntitledDocumentIsFreeAgain()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await NewFileAsync(workbench);
				string path = Path.Combine(directory.Path, "script.lua");

				pane.Editor.Text = "print(1)";

				CommandRunResult saved = await RunAsync(workbench, SampleCommandIds.SaveAsTo, new SaveAsToArguments(path, pane.FilePath));

				Assert.AreEqual(CommandRunOutcome.Completed, saved.Outcome, saved.Message);
				Assert.AreEqual(path, pane.FilePath);
				Assert.AreEqual("script.lua", pane.Title);
				Assert.AreEqual(SampleDocumentKind.Lua, pane.Session.Kind);
				Assert.AreSame(pane, workbench.Tabs.Panes.Find(path));
				Assert.IsNull(workbench.Tabs.Panes.Find("untitled:Untitled-1"));

				// The saved text is the baseline now, so the change markers are clear and a later edit is the only dirty state.
				Assert.IsEmpty(pane.Session.LineStatus.ChangedLines);

				pane.Editor.Text = "print(2)";
				Assert.IsTrue(pane.View.IsDirty);

				SamplePane next = await NewFileAsync(workbench);

				Assert.AreEqual("untitled:Untitled-1", next.FilePath);
			}
		);
	}

	[TestMethod]
	public async Task SaveAs_ToAFileThatExists_IsUnavailable_AndTheDocumentStaysUntitled()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await NewFileAsync(workbench);
				string path = Path.Combine(directory.Path, "taken.txt");

				await File.WriteAllTextAsync(path, "other");
				pane.Editor.Text = "typed";

				CommandRunResult saved = await RunAsync(workbench, SampleCommandIds.SaveAsTo, new SaveAsToArguments(path));

				Assert.AreEqual(CommandRunOutcome.Unavailable, saved.Outcome, saved.Message);
				Assert.Contains("DestinationExists", saved.Message!);
				Assert.AreEqual("other", await File.ReadAllTextAsync(path));
				Assert.IsTrue(pane.IsUntitled);
				Assert.AreEqual("typed", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task Save_OfAnUntitledDocument_AsksForAFile_AndWritesIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await NewFileAsync(workbench);
				string path = Path.Combine(directory.Path, "chosen.md");

				var asked = new List<SamplePane>();

				workbench.Persister.ChooseSavePathAsync = askedPane =>
				{
					asked.Add(askedPane);
					return Task.FromResult<string?>(path);
				};

				pane.Editor.Text = "# typed";

				CommandRunResult saved = await RunAsync(workbench, SampleCommandIds.Save);

				Assert.AreEqual(CommandRunOutcome.Completed, saved.Outcome, saved.Message);
				Assert.AreSame(pane, asked.Single());
				Assert.AreEqual("# typed", await File.ReadAllTextAsync(path));
				Assert.AreEqual(path, pane.FilePath);
				Assert.AreEqual(SampleDocumentKind.Markdown, pane.Session.Kind);
			}
		);
	}

	[TestMethod]
	public async Task Save_OfAnUntitledDocumentWhenNoFileIsChosen_IsUnavailable_AndWritesNothing()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await NewFileAsync(workbench);
				string[] files = [.. Directory.EnumerateFiles(directory.Path, "*", SearchOption.AllDirectories)];

				pane.Editor.Text = "typed";

				CommandRunResult saved = await RunAsync(workbench, SampleCommandIds.Save);

				Assert.AreEqual(CommandRunOutcome.Unavailable, saved.Outcome, saved.Message);
				Assert.Contains("no file was chosen", saved.Message!);
				Assert.IsTrue(pane.IsUntitled);
				Assert.AreSequenceEqual(files, Directory.EnumerateFiles(directory.Path, "*", SearchOption.AllDirectories));
			}
		);
	}

	[TestMethod]
	public async Task SaveAs_ThroughTheMenuCommand_AsksForAFile_AndACanceledQuestionChangesNothing()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await NewFileAsync(workbench);
				string path = Path.Combine(directory.Path, "menu.txt");
				string? answer = null;

				workbench.Persister.ChooseSavePathAsync = _ => Task.FromResult(answer);
				pane.Editor.Text = "typed";

				CommandRunResult canceled = await RunAsync(workbench, SampleCommandIds.SaveAs);

				Assert.AreEqual(CommandRunOutcome.Completed, canceled.Outcome, canceled.Message);
				Assert.IsTrue(pane.IsUntitled);
				Assert.IsFalse(File.Exists(path));

				answer = path;

				CommandRunResult saved = await RunAsync(workbench, SampleCommandIds.SaveAs);

				Assert.AreEqual(CommandRunOutcome.Completed, saved.Outcome, saved.Message);
				Assert.AreEqual(path, pane.FilePath);
				Assert.AreEqual("typed", await File.ReadAllTextAsync(path));
			}
		);
	}

	[TestMethod]
	public async Task ClosingADirtyUntitledTab_AsksAsADirtyFileDoes()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await NewFileAsync(workbench);

				var asked = new List<SamplePane>();
				var decision = SampleSaveDecision.Cancel;

				workbench.Persister.DecideSaveAsync = askedPane =>
				{
					asked.Add(askedPane);
					return Task.FromResult(decision);
				};

				pane.Editor.Text = "typed";

				Assert.IsFalse(await workbench.Persister.CloseAsync(pane));
				Assert.AreSame(pane, asked.Single());
				Assert.Contains(pane, workbench.Tabs.Panes);
				Assert.AreEqual("typed", pane.Editor.Text);

				decision = SampleSaveDecision.Discard;

				Assert.IsTrue(await workbench.Persister.CloseAsync(pane));
				Assert.DoesNotContain(pane, workbench.Tabs.Panes);

				// The closed document is gone, so its name is free for the next one.
				Assert.AreEqual("untitled:Untitled-1", (await NewFileAsync(workbench)).FilePath);
			}
		);
	}

	[TestMethod]
	public async Task ClosingADirtyUntitledTabWithSave_WritesTheChosenFile_AndAKeptAnswerKeepsTheTabOpen()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await NewFileAsync(workbench);
				string path = Path.Combine(directory.Path, "closed.txt");
				string? answer = null;

				workbench.Persister.DecideSaveAsync = _ => Task.FromResult(SampleSaveDecision.Save);
				workbench.Persister.ChooseSavePathAsync = _ => Task.FromResult(answer);
				pane.Editor.Text = "typed";

				// A question that chose no file keeps the tab and its text.
				Assert.IsFalse(await workbench.Persister.CloseAsync(pane));
				Assert.Contains(pane, workbench.Tabs.Panes);
				Assert.IsTrue(pane.View.IsDirty);

				answer = path;

				Assert.IsTrue(await workbench.Persister.CloseAsync(pane));
				Assert.DoesNotContain(pane, workbench.Tabs.Panes);
				Assert.AreEqual("typed", await File.ReadAllTextAsync(path));
			}
		);
	}

	[TestMethod]
	public async Task ACleanUntitledTab_ClosesWithoutAQuestion()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await NewFileAsync(workbench);
				int asked = 0;

				workbench.Persister.DecideSaveAsync = _ =>
				{
					asked++;
					return Task.FromResult(SampleSaveDecision.Cancel);
				};

				Assert.IsTrue(await workbench.Persister.CloseAsync(pane));
				Assert.AreEqual(0, asked);
				Assert.DoesNotContain(pane, workbench.Tabs.Panes);
			}
		);
	}

	[TestMethod]
	public async Task AnUntitledTab_IsNotRememberedWithTheOpenTabs()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string stateFile = Path.Combine(workbench.Files.State.StateFolderPath, SampleFiles.TabsStateFileName);

				await NewFileAsync(workbench);
				await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));

				await SampleTestHost.WaitUntilAsync(
					() => File.Exists(stateFile) && File.ReadAllText(stateFile).Contains("README.md"),
					"The tabs were not written."
				);

				Assert.DoesNotContain("untitled", await File.ReadAllTextAsync(stateFile));
			}
		);
	}

	[TestMethod]
	public async Task ACommandThatTakesAPath_AcceptsTheUriOfAnUntitledDocument()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await NewFileAsync(workbench);
				SamplePane other = workbench.LuaPane();

				workbench.Tabs.ActivePane = other;
				pane.Editor.Text = "typed";

				CommandRunResult read = await RunAsync(workbench, SampleCommandIds.ReadDocument, new ReadDocumentArguments(pane.FilePath));

				Assert.AreEqual(CommandRunOutcome.Completed, read.Outcome, read.Message);
				Assert.AreEqual("typed", read.ReadValue<DocumentReading>()!.Text);
			}
		);
	}
}
