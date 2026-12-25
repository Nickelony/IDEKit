using Nickelony.Toolkit.AsyncCoordination.Threading;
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
		await using EditorUndoTestHost host = new("one two");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "uno");

		Assert.AreEqual("uno two", pane.Editor.Text);
		Assert.AreSequenceEqual(["Edit"], [.. pane.History.UndoSteps.Select(step => step.Description)]);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("one two", pane.Editor.Text);
		Assert.AreEqual("Edit", pane.History.NextRedo?.Description);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("uno two", pane.Editor.Text);
	}

	[TestMethod]
	public async Task TheRecorder_RecordsTheEditorOfTheViewItIsGiven()
	{
		await using EditorUndoTestHost host = new("one two");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		Assert.AreSame(pane.Editor, pane.View.Editor);

		pane.View.Editor.Document.Replace(0, 3, "uno");

		Assert.AreSequenceEqual(["Edit"], [.. pane.History.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void Options_ANegativeTypingMergeWindow_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.FromTicks(-1) });
		Assert.AreEqual(TimeSpan.Zero, new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.Zero }.TypingMergeWindow);
		Assert.AreEqual(TimeSpan.FromSeconds(1), EditorUndoRecorderOptions.Default.TypingMergeWindow);
	}

	[TestMethod]
	public async Task TwoUndosInARow_TakeBackTwoSteps()
	{
		await using EditorUndoTestHost host = new("abc");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Replace(0, 1, "x");
		pane.Editor.Document.Replace(2, 1, "y");

		Assert.AreEqual("xby", pane.Editor.Text);

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("xbc", pane.Editor.Text);

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("abc", pane.Editor.Text);
		Assert.IsFalse(pane.History.CanUndo);
	}

	[TestMethod]
	public async Task TypedCharacters_WithinTheWindow_JoinIntoOneStep()
	{
		await using EditorUndoTestHost host = new("");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		TypeCharacters(pane, "abc", host);

		Assert.AreEqual("abc", pane.Editor.Text);
		Assert.AreSequenceEqual(["Typing"], [.. pane.History.UndoSteps.Select(step => step.Description)]);

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(string.Empty, pane.Editor.Text);

		_ = await host.Histories.RedoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("abc", pane.Editor.Text);
	}

	[TestMethod]
	public async Task TypedCharacters_AfterAPauseLongerThanTheWindow_StartANewStep()
	{
		await using EditorUndoTestHost host = new("");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		TypeCharacters(pane, "ab", host);

		host.Clock.Advance(TimeSpan.FromSeconds(2));

		TypeCharacters(pane, characters: "cd", host, offset: 2);

		Assert.HasCount(2, pane.History.UndoSteps.Select(step => step.Description));

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("ab", pane.Editor.Text);
	}

	[TestMethod]
	public async Task ACharacterAwayFromTheRun_StartsANewStep()
	{
		await using EditorUndoTestHost host = new("xxxx");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Insert(0, "a");
		pane.Editor.Document.Insert(3, "b");

		Assert.HasCount(2, pane.History.UndoSteps.Select(step => step.Description));
	}

	[TestMethod]
	public async Task ABackspaceRun_JoinsIntoOneStep()
	{
		await using EditorUndoTestHost host = new("hello");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Remove(4, 1);
		pane.Editor.Document.Remove(3, 1);
		pane.Editor.Document.Remove(2, 1);

		Assert.AreEqual("he", pane.Editor.Text);
		Assert.AreSequenceEqual(["Typing"], [.. pane.History.UndoSteps.Select(step => step.Description)]);

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("hello", pane.Editor.Text);
	}

	[TestMethod]
	public async Task AMergeWindowOfZero_KeepsEveryCharacterAStep()
	{
		await using EditorUndoTestHost host = new("");
		EditorUndoTestHost.Pane pane = await host.OpenAsync(new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.Zero });

		TypeCharacters(pane, "abc", host);

		Assert.HasCount(3, pane.History.UndoSteps.Select(step => step.Description));
	}

	[TestMethod]
	public async Task ASave_SealsTheRunOfTyping()
	{
		await using EditorUndoTestHost host = new("");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		TypeCharacters(pane, "ab", host);
		pane.History.MarkSaved();
		TypeCharacters(pane, characters: "c", host, offset: 2);

		Assert.HasCount(2, pane.History.UndoSteps.Select(step => step.Description));
		Assert.IsTrue(pane.History.IsDirty);

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.IsFalse(pane.History.IsDirty);
	}

	[TestMethod]
	public async Task AnUpdateThatChangesNoText_RecordsNothing()
	{
		await using EditorUndoTestHost host = new("text");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.BeginUpdate();
		pane.Editor.Document.EndUpdate();

		Assert.IsFalse(pane.History.CanUndo);
	}

	[TestMethod]
	public async Task AContinuedGroup_JoinsTheStepBeforeIt()
	{
		await using EditorUndoTestHost host = new("");
		EditorUndoTestHost.Pane pane = await host.OpenAsync(new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.Zero });

		pane.Editor.Document.Insert(0, "ab");

		pane.Editor.Document.UndoStack.StartContinuedUndoGroup(UndoGroupDescriptor.Continuation);
		pane.Editor.Document.Replace(0, 2, "AB");
		pane.Editor.Document.UndoStack.EndUndoGroup();

		Assert.HasCount(1, pane.History.UndoSteps.Select(step => step.Description));

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(string.Empty, pane.Editor.Text);

		_ = await host.Histories.RedoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual("AB", pane.Editor.Text);
	}

	[TestMethod]
	public async Task AnUndoOfTheEditor_RestoresTheStoreAndEveryOtherView()
	{
		await using EditorUndoTestHost host = new("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync();
		EditorUndoTestHost.Pane second = await host.OpenAsync(uri: first.Uri);

		Assert.IsTrue(first.Recorder.IsRecording);
		Assert.IsFalse(second.Recorder.IsRecording);

		first.Editor.Document.Replace(0, 3, "two");

		_ = await host.Coordinator.PublishPendingEditsAsync(first.Uri, TestContext.CancellationToken);

		Assert.AreEqual("two", second.Editor.Text);

		_ = await host.Histories.UndoAsync(first.History, TestContext.CancellationToken);

		Assert.AreEqual("one", first.Editor.Text);
		Assert.AreEqual("one", second.Editor.Text);
		Assert.AreEqual("one", await host.Histories.PublishAndReadTextAsync(first.Uri, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task TypingInAnotherView_IsRecordedWhenTheStoreRefreshesTheRecordingView()
	{
		await using EditorUndoTestHost host = new("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync();
		EditorUndoTestHost.Pane second = await host.OpenAsync(uri: first.Uri);

		second.Editor.Document.Replace(0, 3, "two");

		Assert.IsFalse(first.History.CanUndo);

		UndoResult undone = await host.Histories.UndoAsync(second.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome);
		Assert.AreEqual("one", second.Editor.Text);
		Assert.AreEqual("one", first.Editor.Text);
	}

	[TestMethod]
	public async Task WhenTheRecordingViewIsDisposed_AnotherViewTakesTheRecordingOver()
	{
		await using EditorUndoTestHost host = new("one");

		EditorUndoTestHost.Pane first = await host.OpenAsync();
		EditorUndoTestHost.Pane second = await host.OpenAsync(uri: first.Uri);

		first.Recorder.Dispose();

		Assert.IsTrue(second.Recorder.IsRecording);

		second.Editor.Document.Replace(0, 3, "two");

		Assert.AreEqual("Edit", second.History.NextUndo?.Description);
	}

	[TestMethod]
	public async Task AnEntry_OfADisposedRecorder_UndoesThroughTheStore()
	{
		await using EditorUndoTestHost host = new("one");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		_ = await host.Coordinator.PublishPendingEditsAsync(pane.Uri, TestContext.CancellationToken);

		// The second step stands with another history, so the first one cannot be dropped with the view.
		UndoHistory other = host.Histories.UndoTracker.CreateHistory("other");

		using (host.Histories.UndoTracker.BeginGroup("Spanning"))
		{
			pane.Editor.Document.Replace(0, 3, "six");
			other.Record(UndoEntryFactory.Create("Other part", () => { }, () => { }));
		}

		_ = await host.Coordinator.PublishPendingEditsAsync(pane.Uri, TestContext.CancellationToken);

		pane.Recorder.Dispose();

		UndoResult result = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("two", pane.Editor.Text);
		Assert.AreEqual("two", await host.Histories.PublishAndReadTextAsync(pane.Uri, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task AnUndoCalledOnTheEngineDirectly_RecordsABarrier()
	{
		await using EditorUndoTestHost host = new("abc");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Replace(0, 1, "x");
		pane.Editor.Document.UndoStack.Undo();

		Assert.IsFalse(pane.History.CanUndo);
		Assert.Contains("undo outside the history", (await pane.History.UndoAsync(TestContext.CancellationToken)).Message!);
	}

	[TestMethod]
	public async Task AClearOfTheEngineStack_RecordsABarrier()
	{
		await using EditorUndoTestHost host = new("abc");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Replace(0, 1, "x");
		pane.Editor.Document.UndoStack.ClearAll();

		Assert.IsFalse(pane.History.CanUndo);
		Assert.Contains("cleared its undo stack", (await pane.History.UndoAsync(TestContext.CancellationToken)).Message!);
	}

	[TestMethod]
	public async Task TheEngineGesture_UndoesThroughTheHistory()
	{
		await using EditorUndoTestHost host = new("one");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		Assert.IsTrue(pane.Editor.CanUndo);
		Assert.IsTrue(pane.Editor.Undo());

		Assert.AreEqual("one", pane.Editor.Text);
		Assert.AreEqual("Edit", pane.History.NextRedo?.Description);
	}

	[TestMethod]
	public async Task TheEngineGesture_RunsTheEntryOnTheThreadOfTheEditor_AlsoWhenAViewBelongsToAnotherWindow()
	{
		using var window = new DedicatedThreadDispatcher("window");

		await using EditorUndoTestHost host = new("one");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		_ = await host.Coordinator.AttachViewAsync(pane.Uri, new FakeWindowTextView("window", window), TestContext.CancellationToken);

		int editorThread = Environment.CurrentManagedThreadId;
		var entryThread = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

		pane.History.Record(UndoEntryFactory.Create("Bookmark", () => entryThread.TrySetResult(Environment.CurrentManagedThreadId), () => { }));

		_ = pane.Editor.Undo();

		Assert.AreEqual(editorThread, await entryThread.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken));
	}

	// A key in the editor does the same as a menu item of the undo commands, for whoever the host names.
	[TestMethod]
	public async Task TheEngineGestureOfAnAuthor_TakesBackOnlyTheStepsOfThatAuthor()
	{
		string? author = "ada";

		await using EditorUndoTestHost host = new("one");
		EditorUndoTestHost.Pane pane = await host.OpenAsync(new EditorUndoRecorderOptions { ResolveAuthor = () => author });

		pane.Editor.Document.Replace(0, 3, "two");
		author = "grace";
		pane.Editor.Document.Replace(0, 3, "three");

		Assert.AreSequenceEqual(["grace", "ada"], [.. pane.History.UndoSteps.Select(step => step.Authors.Single())]);

		author = "linus";
		Assert.IsFalse(pane.Editor.CanUndo, "An author without a step has nothing to undo.");

		author = "ada";
		Assert.IsTrue(pane.Editor.CanUndo);
		_ = pane.Editor.Undo();
		Assert.AreEqual("three", pane.Editor.Text, "The step of the other author lies over the own one.");

		author = "grace";
		_ = pane.Editor.Undo();
		Assert.AreEqual("two", pane.Editor.Text);

		author = "ada";
		_ = pane.Editor.Undo();
		Assert.AreEqual("one", pane.Editor.Text);
		Assert.IsTrue(pane.Editor.CanRedo);
		_ = pane.Editor.Redo();
		Assert.AreEqual("two", pane.Editor.Text);
	}

	// The store reports a clean document in the middle of the undo.
	[TestMethod]
	public async Task AnUndoToTheSavedText_ReadsAsSavedEachTime()
	{
		await using EditorUndoTestHost host = new("one");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.History.MarkSaved();
		pane.Editor.Document.Replace(0, 3, "two");

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);
		Assert.IsFalse(pane.History.IsDirty);

		_ = await host.Histories.RedoAsync(pane.History, TestContext.CancellationToken);
		Assert.IsTrue(pane.History.IsDirty);

		_ = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);
		Assert.IsFalse(pane.History.IsDirty);
	}

	[TestMethod]
	public async Task TheLastViewThatCloses_DropsTheTypingOfTheDocument()
	{
		await using EditorUndoTestHost host = new("one");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		pane.Recorder.Dispose();
		host.Coordinator.DetachView(pane.View);

		Assert.IsFalse(host.Histories.TryGetHistory(pane.Uri, out _));
	}

	[TestMethod]
	public async Task TheEngineSizeLimit_FollowsTheEntriesOfTheHistory()
	{
		await using EditorUndoTestHost host = new("", new UndoHistoryOptions { MaxDepth = 2 });
		EditorUndoTestHost.Pane pane = await host.OpenAsync(new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.Zero });

		UndoStack stack = pane.Editor.Document.UndoStack;

		pane.Editor.Document.Insert(0, "a");

		Assert.AreEqual(2, stack.SizeLimit, "One entry holds one group, and the limit has one more for the update in flight.");

		pane.Editor.Document.Insert(1, "b");

		Assert.AreEqual(3, stack.SizeLimit);

		pane.Editor.Document.Insert(2, "c");

		Assert.HasCount(2, pane.History.UndoSteps.Select(step => step.Description));
		Assert.AreEqual(3, stack.SizeLimit, "The history dropped its oldest entry, so the engine drops its oldest group.");

		pane.History.Clear();

		Assert.AreEqual(1, stack.SizeLimit, "No entry is left, so only the update in flight counts.");
	}

	[TestMethod]
	public async Task AClearOfTheRedoStackAlone_IsFoundByTheRedoAndTheEntryGoesOnThroughTheText()
	{
		await using EditorUndoTestHost host = new("one");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);

		int epoch = pane.Recorder.Epoch;

		// The engine reports this clear as CanRedo alone, which the recorder does not watch.
		pane.Editor.Document.UndoStack.ClearRedoStack();

		Assert.IsTrue(pane.History.CanRedo);

		UndoResult redone = await host.Histories.RedoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("two", pane.Editor.Text);
		Assert.AreNotEqual(epoch, pane.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AClearOfTheEngineStack_WhileTheHostBlocksTheUndo_StillEndsTheHistory()
	{
		await using EditorUndoTestHost host = new("one");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		using (pane.History.BlockUndo("Edit in a window"))
			pane.Editor.Document.UndoStack.ClearAll();

		Assert.IsEmpty(pane.History.UndoSteps);
		Assert.Contains("cleared its undo stack", pane.History.BarrierDescription!);
	}

	[TestMethod]
	public async Task AReplacedEngineStack_EndsTheHistoryWithABarrier()
	{
		await using EditorUndoTestHost host = new("one");
		EditorUndoTestHost.Pane pane = await host.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");
		pane.Editor.Document.UndoStack = new UndoStack();

		Assert.IsFalse(pane.History.CanUndo);
		Assert.Contains("cleared its undo stack", (await pane.History.UndoAsync(TestContext.CancellationToken)).Message!);

		pane.Editor.Document.Replace(0, 3, "six");

		Assert.AreEqual(
			UndoOutcome.Applied,
			(await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome,
			"The recorder follows the new stack."
		);

		Assert.AreEqual("two", pane.Editor.Text);
	}

	private static void TypeCharacters(EditorUndoTestHost.Pane pane, string characters, EditorUndoTestHost host, int offset = 0)
	{
		foreach (char character in characters)
		{
			pane.Editor.Document.Insert(offset++, character.ToString());
			host.Clock.Advance(TimeSpan.FromMilliseconds(100));
		}
	}
}
