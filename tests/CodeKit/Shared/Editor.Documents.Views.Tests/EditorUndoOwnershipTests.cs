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
public sealed class EditorUndoOwnershipTests
{
	private static readonly EditorUndoRecorderOptions s_noMerge = new() { TypingMergeWindow = TimeSpan.Zero };

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task ABarrierThatRemovesAStepAboveAnotherEntry_DegradesTheEntryAndRefusesItsUndo()
	{
		await using EditorUndoTestHost rig = new();
		(EditorUndoTestHost.Pane a, EditorUndoTestHost.Pane b) = await OpenTwoAsync(rig, "alpha", "beta old");

		b.Editor.Document.Insert(0, "x");
		RenameAcrossBoth(rig, a, b, bOffset: 6);

		int epoch = b.Recorder.Epoch;

		a.History.RecordBarrier("the file changed while it was closed");

		Assert.AreNotEqual(epoch, b.Recorder.Epoch);

		UndoResult result = await rig.Histories.UndoAsync(b.History, TestContext.CancellationToken);

		// The rename sits in the text above the typed character, so the typing can no longer be taken back on its own.
		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("xbeta new", b.Editor.Text);
		Assert.AreEqual("ALPHA", a.Editor.Text);

		CollectionAssert.AreEqual(new[] { "Typing" }, b.History.UndoDescriptions.ToArray());
	}

	[TestMethod]
	public async Task AnEvictionThatRemovesAStepAboveAnotherEntry_DegradesTheEntryAndRefusesItsUndo()
	{
		await using EditorUndoTestHost rig = new(historyOptions: new UndoHistoryOptions { MaxDepth = 3 });
		(EditorUndoTestHost.Pane a, EditorUndoTestHost.Pane b) = await OpenTwoAsync(rig, "alpha", "beta old");

		b.Editor.Document.Insert(0, "x");
		RenameAcrossBoth(rig, a, b, bOffset: 6);

		a.Editor.Document.Insert(0, "1");
		a.Editor.Document.Insert(0, "2 ");
		a.Editor.Document.Insert(0, "3 ");

		CollectionAssert.AreEqual(new[] { "Typing" }, b.History.UndoDescriptions.ToArray());

		UndoResult result = await rig.Histories.UndoAsync(b.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("xbeta new", b.Editor.Text);
		Assert.AreEqual("3 2 1ALPHA", a.Editor.Text);
	}

	[TestMethod]
	public async Task ARedoStepThatTypingElsewhereRemoved_DegradesTheRedoEntryBelowItAndRefusesItsRedo()
	{
		await using EditorUndoTestHost rig = new();
		(EditorUndoTestHost.Pane a, EditorUndoTestHost.Pane b) = await OpenTwoAsync(rig, "alpha", "beta old");

		RenameAcrossBoth(rig, a, b, bOffset: 5);
		b.Editor.Document.Insert(0, "x");

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(b.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(b.History, TestContext.CancellationToken)).Outcome);

		// Typing in a clears the redo list of a, which removes the rename from the redo list of b below the typed character.
		a.Editor.Document.Insert(0, "typed ");

		CollectionAssert.AreEqual(new[] { "Typing" }, b.History.RedoDescriptions.ToArray());

		UndoResult result = await rig.Histories.RedoAsync(b.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("beta old", b.Editor.Text);
		Assert.AreEqual("typed alpha", a.Editor.Text);
		Assert.IsTrue(b.History.CanRedo);
	}

	[TestMethod]
	public async Task TheEvictionOfTheOldestEntry_KeepsTheOthersPlayedByTheEngine()
	{
		await using EditorUndoTestHost rig = new(text: "", historyOptions: new UndoHistoryOptions { MaxDepth = 2 });
		EditorUndoTestHost.Pane pane = await rig.OpenAsync(s_noMerge);

		int epoch = pane.Recorder.Epoch;

		pane.Editor.Document.Insert(0, "a");
		pane.Editor.Document.Insert(1, "b");
		pane.Editor.Document.Insert(2, "c");

		Assert.AreEqual(2, pane.History.UndoDescriptions.Count);
		Assert.AreEqual(epoch, pane.Recorder.Epoch);

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);

		Assert.AreEqual("ab", pane.Editor.Text);
		Assert.IsTrue(pane.Editor.Document.UndoStack.CanRedo, "The engine played the group, so it holds the group on its redo stack.");
		Assert.AreEqual(epoch, pane.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AContinuationInsideTheGroupOfItsUpdate_UndoesAndRedoesWithTheGroup()
	{
		await using EditorUndoTestHost rig = new("keep ");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync(s_noMerge);

		pane.Editor.Document.Insert(5, "earlier");

		int epoch = pane.Recorder.Epoch;

		using (rig.Histories.Tracker.BeginGroup("Paste"))
		{
			pane.Editor.Document.Insert(0, "ab");
			Continue(pane, () => pane.Editor.Document.Replace(0, 2, "AB"));
		}

		Assert.AreEqual("ABkeep earlier", pane.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("keep earlier", pane.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.RedoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("ABkeep earlier", pane.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("keep ", pane.Editor.Text);
		Assert.AreEqual(epoch, pane.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AContinuationAfterTheGroupClosed_PlaysTheSharedGroupOnceWhicheverEntryRunsFirst()
	{
		await using EditorUndoTestHost rig = new("keep ");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync(s_noMerge);

		pane.Editor.Document.Insert(5, "earlier");

		int epoch = pane.Recorder.Epoch;

		using (rig.Histories.Tracker.BeginGroup("Paste"))
			pane.Editor.Document.Insert(0, "ab");

		Continue(pane, () => pane.Editor.Document.Replace(0, 2, "AB"));

		CollectionAssert.AreEqual(new[] { "Edit", "Paste", "Edit" }, pane.History.UndoDescriptions.ToArray());

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("keep earlier", pane.Editor.Text);

		// The step below shares the engine group that the first undo played, so it finds nothing left to play.
		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("keep earlier", pane.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.RedoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("ABkeep earlier", pane.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.RedoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("ABkeep earlier", pane.Editor.Text);
		Assert.AreEqual(epoch, pane.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AContinuationAfterASave_UndoesWithoutAMismatch()
	{
		await using EditorUndoTestHost rig = new("keep ");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync(s_noMerge);

		pane.Editor.Document.Insert(5, "earlier");
		pane.Editor.Document.Insert(0, "ab");

		pane.History.MarkSaved();

		Continue(pane, () => pane.Editor.Document.Replace(0, 2, "AB"));

		Assert.HasCount(3, pane.History.UndoDescriptions);

		UndoResult result = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("keep earlier", pane.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("keep ", pane.Editor.Text);
	}

	[TestMethod]
	public async Task AContinuationThatChangesNoText_JoinsTheGroupBeforeItWithoutAMismatch()
	{
		await using EditorUndoTestHost rig = new("keep ");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync(s_noMerge);

		pane.Editor.Document.Insert(5, "earlier");
		pane.Editor.Document.Insert(0, "ab");

		int epoch = pane.Recorder.Epoch;

		Continue(
			pane,

			() =>
			{
				pane.Editor.Document.BeginUpdate();
				pane.Editor.Document.EndUpdate();
			}
		);

		UndoResult result = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("keep earlier", pane.Editor.Text);
		Assert.AreEqual(epoch, pane.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AForeignGroupOnTheEngineStack_IsPlayedBackAndTheEntryFallsBackToTheText()
	{
		await using EditorUndoTestHost rig = new("one");
		EditorUndoTestHost.Pane pane = await rig.OpenAsync(s_noMerge);

		pane.Editor.Document.Replace(0, 3, "two");

		var foreign = new ForeignOperation();

		pane.Editor.Document.UndoStack.Push(foreign);

		int epoch = pane.Recorder.Epoch;

		UndoResult result = await rig.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("one", pane.Editor.Text);
		Assert.AreNotEqual(epoch, pane.Recorder.Epoch);
		Assert.AreEqual((1, 1), (foreign.Undone, foreign.Redone), "The foreign group was played and then played back.");
		Assert.AreEqual(UndoOutcome.Applied, (await rig.Histories.RedoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("two", pane.Editor.Text);
	}

	private static async Task<(EditorUndoTestHost.Pane A, EditorUndoTestHost.Pane B)> OpenTwoAsync(EditorUndoTestHost rig, string first, string second) =>
		(await rig.OpenAsync(s_noMerge, rig.NewDocument(first)), await rig.OpenAsync(s_noMerge, rig.NewDocument(second)));

	// Replaces the whole of a with a capitalized word and the three characters of b that start at the offset with "new", as one step.
	private static void RenameAcrossBoth(EditorUndoTestHost rig, EditorUndoTestHost.Pane a, EditorUndoTestHost.Pane b, int bOffset)
	{
		using (rig.Histories.Tracker.BeginGroup("Rename symbol"))
		{
			a.Editor.Document.Replace(0, a.Editor.Document.TextLength, a.Editor.Text.ToUpperInvariant());
			b.Editor.Document.Replace(bOffset, 3, "new");
		}
	}

	private static void Continue(EditorUndoTestHost.Pane pane, Action change)
	{
		pane.Editor.Document.UndoStack.StartContinuedUndoGroup(UndoGroupDescriptor.Continuation);

		change();

		pane.Editor.Document.UndoStack.EndUndoGroup();
	}

	private sealed class ForeignOperation : IUndoableOperation
	{
		internal int Undone { get; private set; }

		internal int Redone { get; private set; }

		public void Undo() => Undone++;

		public void Redo() => Redone++;
	}
}
