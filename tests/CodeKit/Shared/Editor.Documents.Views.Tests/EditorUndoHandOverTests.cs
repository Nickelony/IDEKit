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

		CollectionAssert.AreEqual(new[] { "Edit" }, second.History.UndoDescriptions.ToArray());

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
	public async Task AViewWithNothingUnpublished_RecordsNoStepWhenItTakesTheRecordingOver()
	{
		await using EditorUndoTestHost host = new();

		DocumentUri uri = host.NewDocument("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync(s_noMerge, uri);
		EditorUndoTestHost.Pane second = await host.OpenAsync(s_noMerge, uri);

		first.Editor.Document.Replace(0, 3, "two");

		_ = await host.Coordinator.PublishPendingEditsAsync(uri, TestContext.CancellationToken);

		int steps = first.History.UndoDescriptions.Count;

		host.Close(first);

		Assert.IsTrue(second.Recorder.IsRecording);
		Assert.HasCount(steps, second.History.UndoDescriptions);
	}
}
