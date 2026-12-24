using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;
#if AVALONIA
using AvaloniaEdit.Document;

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Document;

namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class EditorUndoHandOverTests
{
	private static readonly EditorUndoRecorderOptions s_noMerge = new() { TypingMergeWindow = TimeSpan.Zero };

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task TypingInTheViewThatDoesNotRecord_IsAStepOnceThatViewTakesTheRecordingOver()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(s_noMerge, uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(s_noMerge, uri);

		second.Editor.Document.Insert(3, " two");

		host.Close(first);

		Assert.IsTrue(second.Recorder.IsRecording);
		Assert.AreEqual("one two", second.Editor.Text);

		Assert.AreSequenceEqual(["Edit"], [.. second.History.UndoSteps.Select(step => step.Description)]);

		UndoResult undone = await host.Histories.UndoAsync(second.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("one", second.Editor.Text);

		UndoResult redone = await host.Histories.RedoAsync(second.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("one two", second.Editor.Text);
	}

	[TestMethod]
	public async Task TypingInTheViewThatDoesNotRecord_KeepsTheEarlierStepsUndoableWhenThatViewTakesTheRecordingOver()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(s_noMerge, uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(s_noMerge, uri);

		first.Editor.Document.Replace(0, 3, "two");

		_ = await host.Coordinator.PublishPendingEditsAsync(uri, TestContext.CancellationToken);

		second.Editor.Document.Insert(3, "!");

		host.Close(first);

		Assert.AreEqual("two!", second.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(second.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("two", second.Editor.Text);

		UndoResult earlier = await host.Histories.UndoAsync(second.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, earlier.Outcome, earlier.Message);
		Assert.AreEqual("one", second.Editor.Text);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task TheStepsThatAClosedViewLeft_FollowTheDocumentToTheNewNameAndLeaveTheOldFile(bool isSaveAs)
	{
		using var directory = new TemporaryFolder("undo-hand-over-");

		string oldPath = Path.Combine(directory.Path, "a.txt");
		string newPath = Path.Combine(directory.Path, "b.txt");

		File.WriteAllText(oldPath, "one");

		await using EditorUndoTestHost host = new();

		EditorUndoTestHost.Pane first = await host.OpenFileAsync(oldPath, s_noMerge);
		first.Editor.Document.Insert(3, " two");
		await host.SaveAsync(first);

		EditorUndoTestHost.Pane second = await host.OpenFileAsync(oldPath, s_noMerge);
		second.Editor.Document.Insert(7, " three");
		host.Close(first);

		// A run before the move must not tie the entries to the old name.
		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(second.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(second.History, TestContext.CancellationToken)).Outcome);

		await host.SaveAsync(second);
		await host.MoveAsync(second, newPath, isSaveAs);

		// Another file has the old name now, as a save-as leaves it.
		File.WriteAllText(oldPath, "one two three");

		UndoResult typed = await host.Histories.UndoAsync(second.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, typed.Outcome, typed.Message);
		Assert.AreEqual("one two", second.Editor.Text);

		UndoResult earlier = await host.Histories.UndoAsync(second.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, earlier.Outcome, earlier.Message);
		Assert.AreEqual("one", second.Editor.Text);
		Assert.AreEqual("one two three", File.ReadAllText(oldPath));
	}

	[TestMethod]
	public async Task AViewWithNothingUnpublished_RecordsNoStepWhenItTakesTheRecordingOver()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(s_noMerge, uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(s_noMerge, uri);

		first.Editor.Document.Replace(0, 3, "two");

		_ = await host.Coordinator.PublishPendingEditsAsync(uri, TestContext.CancellationToken);

		int steps = first.History.UndoSteps.Count;

		host.Close(first);

		Assert.IsTrue(second.Recorder.IsRecording);
		Assert.HasCount(steps, second.History.UndoSteps.Select(step => step.Description));
	}

	[TestMethod]
	public async Task TheRecordingViewClosingWithTypingItHadNotPublished_RecordsTheLostTypingAsAStepAndUndoesItConsistently()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(s_noMerge, uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(s_noMerge, uri);

		first.Editor.Document.Insert(3, " two");

		Assert.AreEqual("one", second.Editor.Text, "The typing of the recording view is not published yet.");

		host.Close(first);

		Assert.IsTrue(second.Recorder.IsRecording);
		Assert.AreEqual("one", second.Editor.Text, "The closing view took its typing with it.");

		// The typing is the first step, and the hand-over records the text that the history expected against the text of the view as the second.
		Assert.AreSequenceEqual(["Edit", "Edit"], [.. second.History.UndoSteps.Select(step => step.Description)]);

		UndoResult lost = await host.Histories.UndoAsync(second.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, lost.Outcome, lost.Message);
		Assert.AreEqual("one two", second.Editor.Text, "Undoing the loss brings the typing back.");

		UndoResult typing = await host.Histories.UndoAsync(second.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, typing.Outcome, typing.Message);
		Assert.AreEqual("one", second.Editor.Text);
		Assert.IsFalse(second.History.CanUndo);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(second.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(second.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("one", second.Editor.Text);
	}
}
