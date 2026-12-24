using System.IO;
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
public sealed class EditorUndoClosedDocumentTests
{
	private static readonly EditorUndoRecorderOptions s_noMerge = new() { TypingMergeWindow = TimeSpan.Zero };

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task ARenameOfAFileThatWasSavedClosedAndReleased_UndoesAndRedoesThroughTheFile()
	{
		using var directory = new TemporaryFolder("undo-closed-");

		string pathA = Path.Combine(directory.Path, "a.txt");
		string pathB = Path.Combine(directory.Path, "b.txt");

		File.WriteAllText(pathA, "alpha");
		File.WriteAllText(pathB, "beta old");

		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane a = await host.OpenFileAsync(pathA, s_noMerge);
		EditorUndoTestHost.Pane b = await host.OpenFileAsync(pathB, s_noMerge);

		b.Editor.Document.Insert(0, "x");

		using (host.Histories.UndoTracker.BeginGroup("Rename symbol"))
		{
			a.Editor.Document.Replace(0, 5, "ALPHA");
			b.Editor.Document.Replace(6, 3, "new");
		}

		_ = await host.Coordinator.PublishPendingEditsAsync(a.Uri, TestContext.CancellationToken);
		_ = await host.Coordinator.PublishPendingEditsAsync(b.Uri, TestContext.CancellationToken);

		await host.SaveCloseAndReleaseAsync(a);

		Assert.IsFalse(host.Store.TryGetSnapshot(a.Uri, out _));

		UndoResult renamed = await host.Histories.UndoAsync(b.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, renamed.Outcome, renamed.Message);
		Assert.AreEqual("xbeta old", b.Editor.Text);
		Assert.AreEqual("alpha", File.ReadAllText(pathA));
		Assert.IsFalse(host.Store.TryGetSnapshot(a.Uri, out _), "The undo releases the document that it opened.");

		// The typing of b sits below the rename, and the engine of b still plays it.
		UndoResult typed = await host.Histories.UndoAsync(b.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, typed.Outcome, typed.Message);
		Assert.AreEqual("beta old", b.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(b.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(b.History, TestContext.CancellationToken)).Outcome);

		Assert.AreEqual("xbeta new", b.Editor.Text);
		Assert.AreEqual("ALPHA", File.ReadAllText(pathA));
	}

	// Each entry of the closed document compares the whole text, which the later one of them changes back first.
	[TestMethod]
	public async Task AStepWithTwoChangesOfAClosedDocument_UndoesAndRedoes()
	{
		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane a = await host.OpenAsync(s_noMerge, host.NewDocument("alpha"));
		EditorUndoTestHost.Pane b = await host.OpenAsync(s_noMerge, host.NewDocument("beta"));

		using (host.Histories.UndoTracker.BeginGroup("Rename symbol"))
		{
			a.Editor.Document.Insert(0, "1 ");
			b.Editor.Document.Insert(0, "1 ");
			a.Editor.Document.Insert(0, "2 ");
		}

		_ = await host.Coordinator.PublishPendingEditsAsync(a.Uri, TestContext.CancellationToken);
		_ = await host.Coordinator.PublishPendingEditsAsync(b.Uri, TestContext.CancellationToken);

		host.Close(a);

		UndoResult undone = await host.Histories.UndoAsync(b.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("alpha", ReadText(a));
		Assert.AreEqual("beta", b.Editor.Text);

		UndoResult redone = await host.Histories.RedoAsync(b.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("2 1 alpha", ReadText(a));

		string? ReadText(EditorUndoTestHost.Pane pane) => host.Store.TryGetSnapshot(pane.Uri, out DocumentSnapshot? snapshot) ? snapshot.Content : null;
	}

	[TestMethod]
	public async Task ARenameOfAFileThatChangedAfterItWasReleased_RefusesAndLeavesEveryFile()
	{
		using var directory = new TemporaryFolder("undo-closed-");

		string pathA = Path.Combine(directory.Path, "a.txt");
		string pathB = Path.Combine(directory.Path, "b.txt");

		File.WriteAllText(pathA, "alpha");
		File.WriteAllText(pathB, "beta old");

		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane a = await host.OpenFileAsync(pathA, s_noMerge);
		EditorUndoTestHost.Pane b = await host.OpenFileAsync(pathB, s_noMerge);

		using (host.Histories.UndoTracker.BeginGroup("Rename symbol"))
		{
			a.Editor.Document.Replace(0, 5, "ALPHA");
			b.Editor.Document.Replace(5, 3, "new");
		}

		_ = await host.Coordinator.PublishPendingEditsAsync(a.Uri, TestContext.CancellationToken);
		_ = await host.Coordinator.PublishPendingEditsAsync(b.Uri, TestContext.CancellationToken);

		await host.SaveCloseAndReleaseAsync(a);
		File.WriteAllText(pathA, "changed by another program");

		UndoResult result = await host.Histories.UndoAsync(b.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("beta new", b.Editor.Text);
		Assert.AreEqual("changed by another program", File.ReadAllText(pathA));
		Assert.IsTrue(b.History.CanUndo);
	}

	[TestMethod]
	public async Task ARedoOfARenameStays_WhenTheClosedFileOpensAgain()
	{
		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane a = await host.OpenAsync(s_noMerge, host.NewDocument("alpha"));
		EditorUndoTestHost.Pane b = await host.OpenAsync(s_noMerge, host.NewDocument("beta old"));

		using (host.Histories.UndoTracker.BeginGroup("Rename symbol"))
		{
			a.Editor.Document.Replace(0, 5, "ALPHA");
			b.Editor.Document.Replace(5, 3, "new");
		}

		_ = await host.Coordinator.PublishPendingEditsAsync(a.Uri, TestContext.CancellationToken);
		_ = await host.Coordinator.PublishPendingEditsAsync(b.Uri, TestContext.CancellationToken);

		host.Close(a);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(b.History, TestContext.CancellationToken)).Outcome);

		EditorUndoTestHost.Pane again = await host.OpenAsync(s_noMerge, a.Uri);

		Assert.AreEqual("alpha", again.Editor.Text);
		Assert.IsTrue(b.History.CanRedo);

		UndoResult redone = await host.Histories.RedoAsync(b.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("beta new", b.Editor.Text);
		Assert.AreEqual("ALPHA", again.Editor.Text);
	}
}
