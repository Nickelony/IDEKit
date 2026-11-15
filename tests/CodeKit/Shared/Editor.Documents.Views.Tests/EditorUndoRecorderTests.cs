using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.Undo;
#if AVALONIA
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Editing;

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Editing;

namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class EditorUndoRecorderTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task AnEdit_IsOneStepThatUndoesAndRedoesThroughTheEngine()
	{
		await using EditorUndoTestHost rig = new("one two");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "uno");

		Assert.AreEqual("uno two", pane.Editor.Text);
		CollectionAssert.AreEqual(new[] { "Edit" }, pane.History.UndoDescriptions.ToArray());

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("one two", pane.Editor.Text);
		Assert.AreEqual("Edit", pane.History.NextRedoDescription);

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.RedoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("uno two", pane.Editor.Text);
	}

	[TestMethod]
	public async Task TwoUndosInARow_TakeBackTwoSteps()
	{
		await using EditorUndoTestHost rig = new("abc");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 1, "x");
		pane.Editor.Document.Replace(2, 1, "y");

		Assert.AreEqual("xby", pane.Editor.Text);

		_ = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("xbc", pane.Editor.Text);

		_ = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("abc", pane.Editor.Text);
		Assert.IsFalse(pane.History.CanUndo);
	}

	[TestMethod]
	public async Task TypedCharacters_WithinTheWindow_JoinIntoOneStep()
	{
		await using EditorUndoTestHost rig = new("");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		TypeCharacters(pane, "abc", rig);

		Assert.AreEqual("abc", pane.Editor.Text);
		CollectionAssert.AreEqual(new[] { "Typing" }, pane.History.UndoDescriptions.ToArray());

		_ = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(string.Empty, pane.Editor.Text);

		_ = await rig.Histories.RedoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("abc", pane.Editor.Text);
	}

	[TestMethod]
	public async Task TypedCharacters_AfterAPauseLongerThanTheWindow_StartANewStep()
	{
		await using EditorUndoTestHost rig = new("");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		TypeCharacters(pane, "ab", rig);

		rig.Clock.Advance(TimeSpan.FromSeconds(2));

		TypeCharacters(pane, characters: "cd", rig, offset: 2);

		Assert.HasCount(2, pane.History.UndoDescriptions);

		_ = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("ab", pane.Editor.Text);
	}

	[TestMethod]
	public async Task ACharacterAwayFromTheRun_StartsANewStep()
	{
		await using EditorUndoTestHost rig = new("xxxx");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Insert(0, "a");
		pane.Editor.Document.Insert(3, "b");

		Assert.HasCount(2, pane.History.UndoDescriptions);
	}

	[TestMethod]
	public async Task ABackspaceRun_JoinsIntoOneStep()
	{
		await using EditorUndoTestHost rig = new("hello");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Remove(4, 1);
		pane.Editor.Document.Remove(3, 1);
		pane.Editor.Document.Remove(2, 1);

		Assert.AreEqual("he", pane.Editor.Text);
		CollectionAssert.AreEqual(new[] { "Typing" }, pane.History.UndoDescriptions.ToArray());

		_ = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("hello", pane.Editor.Text);
	}

	[TestMethod]
	public async Task AMergeWindowOfZero_KeepsEveryCharacterAStep()
	{
		await using EditorUndoTestHost rig = new("");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync(new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.Zero });

		TypeCharacters(pane, "abc", rig);

		Assert.HasCount(3, pane.History.UndoDescriptions);
	}

	[TestMethod]
	public async Task ASave_SealsTheRunOfTyping()
	{
		await using EditorUndoTestHost rig = new("");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		TypeCharacters(pane, "ab", rig);
		pane.History.MarkSaved();
		TypeCharacters(pane, characters: "c", rig, offset: 2);

		Assert.HasCount(2, pane.History.UndoDescriptions);
		Assert.IsTrue(pane.History.HasUnsavedChanges);

		_ = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.IsFalse(pane.History.HasUnsavedChanges);
	}

	[TestMethod]
	public async Task AnUpdateThatChangesNoText_RecordsNothing()
	{
		await using EditorUndoTestHost rig = new("text");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.BeginUpdate();
		pane.Editor.Document.EndUpdate();

		Assert.IsFalse(pane.History.CanUndo);
	}

	[TestMethod]
	public async Task AContinuedGroup_JoinsTheStepBeforeIt()
	{
		await using EditorUndoTestHost rig = new("");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync(new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.Zero });

		pane.Editor.Document.Insert(0, "ab");

		pane.Editor.Document.UndoStack.StartContinuedUndoGroup(UndoGroupDescriptor.Continuation);
		pane.Editor.Document.Replace(0, 2, "AB");
		pane.Editor.Document.UndoStack.EndUndoGroup();

		Assert.HasCount(1, pane.History.UndoDescriptions);

		_ = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(string.Empty, pane.Editor.Text);

		_ = await rig.Histories.RedoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("AB", pane.Editor.Text);
	}

	[TestMethod]
	public async Task AnUndoOfTheEditor_RestoresTheStoreAndEveryOtherView()
	{
		await using EditorUndoTestHost rig = new("one");

		EditorUndoTestHost.Pane first = await rig.OpenAsync();
		EditorUndoTestHost.Pane second = await rig.OpenAsync(uri: first.Uri);

		Assert.IsTrue(first.Recorder.IsRecording);
		Assert.IsFalse(second.Recorder.IsRecording);

		first.Editor.Document.Replace(0, 3, "two");

		_ = await rig.Coordinator.PublishPendingEditsAsync(first.Uri, TestContext.CancellationToken);

		Assert.AreEqual("two", second.Editor.Text);

		_ = await rig.Histories.UndoAsync(first.History, TestContext.CancellationToken);

		Assert.AreEqual("one", first.Editor.Text);
		Assert.AreEqual("one", second.Editor.Text);
		Assert.AreEqual("one", await rig.Histories.ReadTextAsync(first.Uri, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task TypingInAnotherView_IsRecordedWhenTheStoreRefreshesTheRecordingView()
	{
		await using EditorUndoTestHost rig = new("one");

		EditorUndoTestHost.Pane first = await rig.OpenAsync();
		EditorUndoTestHost.Pane second = await rig.OpenAsync(uri: first.Uri);

		second.Editor.Document.Replace(0, 3, "two");

		Assert.IsFalse(first.History.CanUndo);

		UndoResult undone = await rig.Histories.UndoAsync(second.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome);
		Assert.AreEqual("one", second.Editor.Text);
		Assert.AreEqual("one", first.Editor.Text);
	}

	[TestMethod]
	public async Task WhenTheRecordingViewIsDisposed_AnotherViewTakesTheRecordingOver()
	{
		await using EditorUndoTestHost rig = new("one");

		EditorUndoTestHost.Pane first = await rig.OpenAsync();
		EditorUndoTestHost.Pane second = await rig.OpenAsync(uri: first.Uri);

		first.Recorder.Dispose();

		Assert.IsTrue(second.Recorder.IsRecording);

		second.Editor.Document.Replace(0, 3, "two");

		Assert.AreEqual("Edit", second.History.NextUndoDescription);
	}

	[TestMethod]
	public async Task AnEntry_OfADisposedRecorder_UndoesThroughTheStore()
	{
		await using EditorUndoTestHost rig = new("one");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		_ = await rig.Coordinator.PublishPendingEditsAsync(pane.Uri, TestContext.CancellationToken);

		// The second step stands with another history, so the first one cannot be dropped with the view.
		UndoHistory other = rig.Histories.Tracker.CreateHistory("other");

		using (rig.Histories.Tracker.BeginGroup("Spanning"))
		{
			pane.Editor.Document.Replace(0, 3, "six");
			other.Record(UndoEntryFactory.Create("Other part", () => { }, () => { }));
		}

		_ = await rig.Coordinator.PublishPendingEditsAsync(pane.Uri, TestContext.CancellationToken);

		pane.Recorder.Dispose();

		UndoResult result = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("two", pane.Editor.Text);
		Assert.AreEqual("two", await rig.Histories.ReadTextAsync(pane.Uri, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task AnUndoCalledOnTheEngineDirectly_RecordsABarrier()
	{
		await using EditorUndoTestHost rig = new("abc");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 1, "x");
		pane.Editor.Document.UndoStack.Undo();

		Assert.IsFalse(pane.History.CanUndo);
		StringAssert.Contains((await pane.History.UndoAsync(TestContext.CancellationToken)).Message, "undo outside the history");
	}

	[TestMethod]
	public async Task AClearOfTheEngineStack_RecordsABarrier()
	{
		await using EditorUndoTestHost rig = new("abc");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 1, "x");
		pane.Editor.Document.UndoStack.ClearAll();

		Assert.IsFalse(pane.History.CanUndo);
		StringAssert.Contains((await pane.History.UndoAsync(TestContext.CancellationToken)).Message, "cleared its undo stack");
	}

	[TestMethod]
	public async Task TheEngineGesture_UndoesThroughTheHistory()
	{
		await using EditorUndoTestHost rig = new("one");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		Assert.IsTrue(pane.Editor.CanUndo);
		Assert.IsTrue(pane.Editor.Undo());

		Assert.AreEqual("one", pane.Editor.Text);
		Assert.AreEqual("Edit", pane.History.NextRedoDescription);
	}

	[TestMethod]
	public async Task TheLastViewThatCloses_DropsTheTypingOfTheDocument()
	{
		await using EditorUndoTestHost rig = new("one");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		pane.Recorder.Dispose();
		rig.Coordinator.DetachView(pane.View);

		Assert.IsFalse(rig.Histories.TryGetHistory(pane.Uri, out _));
	}

	[TestMethod]
	public async Task TheEngineSizeLimit_FollowsTheEntriesOfTheHistory()
	{
		await using EditorUndoTestHost rig = new("", new UndoHistoryOptions { MaxDepth = 2 });
		EditorUndoTestHost.Pane pane = await rig.OpenAsync(new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.Zero });

		UndoStack stack = pane.Editor.Document.UndoStack;

		pane.Editor.Document.Insert(0, "a");

		Assert.AreEqual(2, stack.SizeLimit, "One entry holds one group, and the limit has one more for the update in flight.");

		pane.Editor.Document.Insert(1, "b");

		Assert.AreEqual(3, stack.SizeLimit);

		pane.Editor.Document.Insert(2, "c");

		Assert.HasCount(2, pane.History.UndoDescriptions);
		Assert.AreEqual(3, stack.SizeLimit, "The history dropped its oldest entry, so the engine drops its oldest group.");

		pane.History.Clear();

		Assert.AreEqual(1, stack.SizeLimit, "No entry is left, so only the update in flight counts.");
	}

	[TestMethod]
	public async Task AClearOfTheRedoStackAlone_IsFoundByTheRedoAndTheEntryGoesOnThroughTheText()
	{
		await using EditorUndoTestHost rig = new("one");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);

		int epoch = pane.Recorder.Epoch;

		// The engine reports this clear as CanRedo alone, which the recorder does not watch.
		pane.Editor.Document.UndoStack.ClearRedoStack();

		Assert.IsTrue(pane.History.CanRedo);

		UndoResult redone = await rig.Histories.RedoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("two", pane.Editor.Text);
		Assert.AreNotEqual(epoch, pane.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AReplacedEngineStack_EndsTheHistoryWithABarrier()
	{
		await using EditorUndoTestHost rig = new("one");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");
		pane.Editor.Document.UndoStack = new UndoStack();

		Assert.IsFalse(pane.History.CanUndo);
		StringAssert.Contains((await pane.History.UndoAsync(TestContext.CancellationToken)).Message, "cleared its undo stack");

		pane.Editor.Document.Replace(0, 3, "six");

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome, "The recorder follows the new stack.");
		Assert.AreEqual("two", pane.Editor.Text);
	}

	private static void TypeCharacters(EditorUndoTestHost.Pane pane, string characters, EditorUndoTestHost rig, int offset = 0)
	{
		foreach (char character in characters)
		{
			pane.Editor.Document.Insert(offset++, character.ToString());
			rig.Clock.Advance(TimeSpan.FromMilliseconds(100));
		}
	}
}
