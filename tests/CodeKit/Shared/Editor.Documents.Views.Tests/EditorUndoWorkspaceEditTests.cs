using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;
#if AVALONIA
namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class EditorUndoWorkspaceEditTests
{
	private static readonly EditorUndoRecorderOptions s_noMerge = new() { TypingMergeWindow = TimeSpan.Zero };

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task UndoHereOnly_InTheViewOfAWorkspaceEdit_CutsTheViewAndKeepsTheClosedFilesAsOneStep()
	{
		using var directory = new TemporaryFolder("undo-workspace-");
		(string pathA, string pathB, string pathC) = WriteThreeFiles(directory);

		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane a = await host.OpenFileAsync(pathA, s_noMerge);

		await ApplyAsync(host, pathA, pathB, pathC);

		Assert.AreEqual("-- alpha", a.Editor.Text);
		Assert.AreEqual("-- beta", File.ReadAllText(pathB));

		UndoHistory historyB = host.Histories.GetOrCreateHistory(DocumentUri.FromLocalPath(pathB));
		UndoHistory historyC = host.Histories.GetOrCreateHistory(DocumentUri.FromLocalPath(pathC));

		historyC.Record(UndoEntryFactory.Create("Typing in c", () => { }, () => { }));

		Assert.AreEqual(UndoOutcome.Refused, (await host.Histories.UndoAsync(a.History, TestContext.CancellationToken)).Outcome);

		UndoResult here = await a.History.UndoHereOnlyAsync(a.History.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, here.Outcome, here.Message);
		Assert.AreEqual("alpha", a.Editor.Text);
		Assert.AreEqual("-- beta", File.ReadAllText(pathB));
		Assert.AreEqual("-- gamma", File.ReadAllText(pathC));

		Assert.AreSequenceEqual(["Rename symbol"], [.. historyB.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Typing in c", "Rename symbol"], [.. historyC.UndoSteps.Select(step => step.Description)]);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(historyC, TestContext.CancellationToken)).Outcome);

		UndoResult closed = await host.Histories.UndoAsync(historyC, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, closed.Outcome, closed.Message);
		Assert.AreEqual("beta", File.ReadAllText(pathB));
		Assert.AreEqual("gamma", File.ReadAllText(pathC));
	}

	[TestMethod]
	public async Task UndoHereOnly_InAClosedFileOfAWorkspaceEdit_IsRefusedBecauseTheClosedFilesAreOneChange()
	{
		using var directory = new TemporaryFolder("undo-workspace-");
		(string pathA, string pathB, string pathC) = WriteThreeFiles(directory);

		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane a = await host.OpenFileAsync(pathA, s_noMerge);

		await ApplyAsync(host, pathA, pathB, pathC);

		UndoHistory historyB = host.Histories.GetOrCreateHistory(DocumentUri.FromLocalPath(pathB));
		UndoHistory historyC = host.Histories.GetOrCreateHistory(DocumentUri.FromLocalPath(pathC));

		a.Editor.Document.Insert(0, "typed ");

		UndoResult here = await historyB.UndoHereOnlyAsync(historyB.UndoSteps[0], TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, here.Outcome);
		Assert.Contains("cannot be cut", here.Message!);

		Assert.AreEqual("-- beta", File.ReadAllText(pathB));
		Assert.AreEqual("-- gamma", File.ReadAllText(pathC));
		Assert.AreEqual("typed -- alpha", a.Editor.Text);

		Assert.AreSequenceEqual(["Rename symbol"], [.. historyB.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Rename symbol"], [.. historyC.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Edit", "Rename symbol"], [.. a.History.UndoSteps.Select(step => step.Description)]);
	}

	private static (string A, string B, string C) WriteThreeFiles(TemporaryFolder directory)
	{
		string pathA = Path.Combine(directory.Path, "a.txt");
		string pathB = Path.Combine(directory.Path, "b.txt");
		string pathC = Path.Combine(directory.Path, "c.txt");

		File.WriteAllText(pathA, "alpha");
		File.WriteAllText(pathB, "beta");
		File.WriteAllText(pathC, "gamma");

		return (pathA, pathB, pathC);
	}

	private async Task ApplyAsync(EditorUndoTestHost host, params string[] paths)
	{
		var applier = new WorkspaceEditApplier(
			host.Coordinator,

			new WorkspaceEditApplierOptions
			{
				OpenOptions = DocumentOpenOptions.Default,
				SaveUnattachedDocuments = true,
				Histories = host.Histories,
				UndoDescription = "Rename symbol",
			}
		);

		var edit = new WorkspaceEdit([.. paths.Select(path => InsertInto(path, "-- "))]);

		_ = await applier.ApplyAsync(edit, TestContext.CancellationToken);
	}

	private static TextDocumentEdit InsertInto(string path, string text) =>
		new(DocumentUri.FromLocalPath(path), [new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), text)]);
}
