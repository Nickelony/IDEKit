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
	public async Task ABarrierThatRemovesASpanningStep_TakesTheOlderEntriesAlongAndKeepsTheLaterOnesPlayedByTheEngine()
	{
		await using EditorUndoTestHost host = new();
		(EditorUndoTestHost.Pane a, EditorUndoTestHost.Pane b) = await OpenTwoAsync(host, "alpha", "beta old");

		b.Editor.Document.Insert(0, "x");
		RenameAcrossBoth(host, a, b, bOffset: 6);
		b.Editor.Document.Insert(0, "later ");

		int epoch = b.Recorder.Epoch;

		a.History.RecordBarrier("the file changed while it was closed");

		// The rename stays in the text above the typed character, so nobody can take the typing back on its own.
		Assert.AreSequenceEqual(["Edit"], [.. b.History.UndoSteps.Select(step => step.Description)]);

		await UndoAsync(host, b);

		Assert.AreEqual("xbeta new", b.Editor.Text);
		Assert.AreEqual("ALPHA", a.Editor.Text);
		Assert.IsFalse(b.History.CanUndo);
		Assert.AreEqual(epoch, b.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AnEvictionOfASpanningStep_TakesTheOlderEntriesOfTheOtherHistoryAlong()
	{
		await using EditorUndoTestHost host = new(historyOptions: new UndoHistoryOptions { MaxDepth = 3 });
		(EditorUndoTestHost.Pane a, EditorUndoTestHost.Pane b) = await OpenTwoAsync(host, "alpha", "beta old");

		b.Editor.Document.Insert(0, "x");
		RenameAcrossBoth(host, a, b, bOffset: 6);

		int epoch = b.Recorder.Epoch;

		a.Editor.Document.Insert(0, "1");
		a.Editor.Document.Insert(0, "2 ");
		a.Editor.Document.Insert(0, "3 ");

		Assert.IsFalse(b.History.CanUndo);
		Assert.AreEqual(epoch, b.Recorder.Epoch);
		Assert.HasCount(3, a.History.UndoSteps);
	}

	[TestMethod]
	public async Task TypingElsewhereThatEndsTheRedoOfASpanningStep_EndsTheRedoOfTheEntriesOverItAndKeepsTheUndoPlayedByTheEngine()
	{
		await using EditorUndoTestHost host = new();
		(EditorUndoTestHost.Pane a, EditorUndoTestHost.Pane b) = await OpenTwoAsync(host, "alpha", "beta old");

		b.Editor.Document.Insert(0, "x");
		RenameAcrossBoth(host, a, b, bOffset: 6);
		b.Editor.Document.Insert(0, "y");

		await UndoAsync(host, b);
		await UndoAsync(host, b);

		int epoch = b.Recorder.Epoch;

		// Typing in a ends the redo of the rename, and the typing in b after the rename was made for the renamed text.
		a.Editor.Document.Insert(0, "typed ");

		Assert.IsFalse(b.History.CanRedo);
		Assert.AreEqual("xbeta old", b.Editor.Text);

		await UndoAsync(host, b);

		Assert.AreEqual("beta old", b.Editor.Text);
		Assert.AreEqual("typed alpha", a.Editor.Text);
		Assert.AreEqual(epoch, b.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AStepThatLeavesAloneAboveAnotherEntry_DegradesTheEntryAndRefusesItsUndo()
	{
		await using EditorUndoTestHost host = new();
		(EditorUndoTestHost.Pane a, EditorUndoTestHost.Pane b) = await OpenTwoAsync(host, "alpha", "beta old");

		RenameAcrossBoth(host, a, b, bOffset: 5);
		b.Editor.Document.Insert(0, "x");

		int epoch = b.Recorder.Epoch;

		b.History.ClearOwnEntries();

		Assert.AreNotEqual(epoch, b.Recorder.Epoch);
		Assert.AreSequenceEqual(["Rename symbol"], [.. b.History.UndoSteps.Select(step => step.Description)]);

		UndoResult result = await host.Histories.UndoAsync(b.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("xbeta new", b.Editor.Text);
		Assert.AreEqual("ALPHA", a.Editor.Text);
	}

	[TestMethod]
	public async Task TheEvictionOfTheOldestEntry_KeepsTheOthersPlayedByTheEngine()
	{
		await using EditorUndoTestHost host = new(text: "", historyOptions: new UndoHistoryOptions { MaxDepth = 2 });
		EditorUndoTestHost.Pane pane = await host.OpenAsync(s_noMerge);

		int epoch = pane.Recorder.Epoch;

		pane.Editor.Document.Insert(0, "a");
		pane.Editor.Document.Insert(1, "b");
		pane.Editor.Document.Insert(2, "c");

		Assert.AreEqual(2, pane.History.UndoSteps.Count);
		Assert.AreEqual(epoch, pane.Recorder.Epoch);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);

		Assert.AreEqual("ab", pane.Editor.Text);
		Assert.IsTrue(pane.Editor.Document.UndoStack.CanRedo, "The engine played the group, so it holds the group on its redo stack.");
		Assert.AreEqual(epoch, pane.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AContinuationInsideTheGroupOfItsUpdate_UndoesAndRedoesWithTheGroup()
	{
		await using EditorUndoTestHost host = new("keep ");
		EditorUndoTestHost.Pane pane = await host.OpenAsync(s_noMerge);

		pane.Editor.Document.Insert(5, "earlier");

		int epoch = pane.Recorder.Epoch;

		using (host.Histories.UndoTracker.BeginGroup("Paste"))
		{
			pane.Editor.Document.Insert(0, "ab");
			Continue(pane, () => pane.Editor.Document.Replace(0, 2, "AB"));
		}

		Assert.AreEqual("ABkeep earlier", pane.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("keep earlier", pane.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("ABkeep earlier", pane.Editor.Text);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("keep ", pane.Editor.Text);
		Assert.AreEqual(epoch, pane.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AContinuationAfterTheGroupClosed_ExtendsTheGroupAndUndoesAndRedoesWithIt()
	{
		await using EditorUndoTestHost host = new("keep ");
		EditorUndoTestHost.Pane pane = await host.OpenAsync(s_noMerge);

		pane.History.MarkSaved();

		int epoch = pane.Recorder.Epoch;

		using (host.Histories.UndoTracker.BeginGroup("Paste"))
			pane.Editor.Document.Insert(0, "ab");

		Continue(pane, () => pane.Editor.Document.Replace(0, 2, "AB"));

		Assert.AreSequenceEqual(["Paste"], [.. pane.History.UndoSteps.Select(step => step.Description)]);

		Assert.AreEqual("ABkeep ", pane.Editor.Text);
		Assert.IsTrue(pane.History.IsDirty);
		Assert.AreEqual(epoch, pane.Recorder.Epoch);

		await UndoAsync(host, pane);

		Assert.AreEqual("keep ", pane.Editor.Text);
		Assert.IsFalse(pane.History.IsDirty, "The undo returned to the saved text.");
		Assert.IsTrue(pane.History.CanRedo);

		await RedoAsync(host, pane);

		Assert.AreEqual("ABkeep ", pane.Editor.Text);
		Assert.IsTrue(pane.History.IsDirty);
		Assert.IsFalse(pane.History.CanRedo);

		await UndoAsync(host, pane);

		pane.Editor.Document.Insert(5, "z");

		Assert.AreEqual("keep z", pane.Editor.Text);
		Assert.IsFalse(pane.History.CanRedo, "The typing ended the redo of the paste.");

		Assert.AreSequenceEqual(["Typing"], [.. pane.History.UndoSteps.Select(step => step.Description)]);

		await UndoAsync(host, pane);

		Assert.AreEqual("keep ", pane.Editor.Text);
		Assert.IsFalse(pane.History.IsDirty);
		Assert.IsTrue(pane.History.CanRedo);

		await RedoAsync(host, pane);

		Assert.AreEqual("keep z", pane.Editor.Text);
		Assert.IsTrue(pane.History.IsDirty);
		Assert.IsFalse(pane.History.CanRedo);
		Assert.AreEqual(epoch, pane.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AContinuationAfterASave_IsAStepOfItsOwnAndTheSavedTextStaysOneUndoAway()
	{
		await using EditorUndoTestHost host = new("keep ");
		EditorUndoTestHost.Pane pane = await host.OpenAsync(s_noMerge);

		pane.Editor.Document.Insert(5, "earlier");
		pane.Editor.Document.Insert(0, "ab");

		pane.History.MarkSaved();

		int epoch = pane.Recorder.Epoch;

		Continue(pane, () => pane.Editor.Document.Replace(0, 2, "AB"));

		Assert.AreNotEqual(epoch, pane.Recorder.Epoch, "The group of the continuation cannot be played apart from the group before it.");
		Assert.HasCount(3, pane.History.UndoSteps.Select(step => step.Description));
		Assert.IsTrue(pane.History.IsDirty);

		await UndoAsync(host, pane);

		Assert.AreEqual("abkeep earlier", pane.Editor.Text);
		Assert.IsFalse(pane.History.IsDirty, "The saved text is one undo away.");

		await UndoAsync(host, pane);

		Assert.AreEqual("keep earlier", pane.Editor.Text);

		await UndoAsync(host, pane);

		Assert.AreEqual("keep ", pane.Editor.Text);

		await RedoAsync(host, pane);
		await RedoAsync(host, pane);
		await RedoAsync(host, pane);

		Assert.AreEqual("ABkeep earlier", pane.Editor.Text);
	}

	[TestMethod]
	public async Task AContinuationOfAnEntryThatIsNoLongerTheNewest_IsAStepOfItsOwnThatUndoesOnlyItsChange()
	{
		await using EditorUndoTestHost host = new("keep ");
		EditorUndoTestHost.Pane pane = await host.OpenAsync(s_noMerge);

		pane.Editor.Document.Insert(0, "ab");
		pane.History.Record(host.Histories.CreateTextEntry(documentUri: pane.Uri, description: "Other", beforeText: "abkeep ", afterText: "abkeep "));

		Continue(pane, () => pane.Editor.Document.Replace(0, 2, "AB"));

		Assert.AreSequenceEqual(["Edit", "Other", "Edit"], [.. pane.History.UndoSteps.Select(step => step.Description)]);

		await UndoAsync(host, pane);

		Assert.AreEqual("abkeep ", pane.Editor.Text);

		await UndoAsync(host, pane);
		await UndoAsync(host, pane);

		Assert.AreEqual("keep ", pane.Editor.Text);
	}

	[TestMethod]
	public async Task AContinuationWhoseOwnerWasEvicted_UndoesOnlyItsOwnChange()
	{
		await using EditorUndoTestHost host = new("keep ", historyOptions: new UndoHistoryOptions { MaxDepth = 2 });
		EditorUndoTestHost.Pane pane = await host.OpenAsync(s_noMerge);

		pane.Editor.Document.Insert(0, "ab");

		// The owner leaves the history through the depth before the continuation arrives, so no step holds its group.
		pane.History.Record(host.Histories.CreateTextEntry(documentUri: pane.Uri, description: "Other", beforeText: "abkeep ", afterText: "abkeep "));
		pane.History.Record(host.Histories.CreateTextEntry(documentUri: pane.Uri, description: "Other", beforeText: "abkeep ", afterText: "abkeep "));

		Assert.AreSequenceEqual(["Other", "Other"], [.. pane.History.UndoSteps.Select(step => step.Description)]);

		Continue(pane, () => pane.Editor.Document.Replace(0, 2, "AB"));

		Assert.AreSequenceEqual(["Edit", "Other"], [.. pane.History.UndoSteps.Select(step => step.Description)]);
		Assert.AreEqual("ABkeep ", pane.Editor.Text);

		await UndoAsync(host, pane);

		Assert.AreEqual("abkeep ", pane.Editor.Text, "The continuation took back its own change and did not play the group of its owner.");

		await RedoAsync(host, pane);

		Assert.AreEqual("ABkeep ", pane.Editor.Text);
	}

	[TestMethod]
	public async Task AContinuationWhoseSpanningOwnerLeftWithABarrierOfAnotherHistory_UndoesOnlyItsOwnChange()
	{
		await using EditorUndoTestHost host = new();
		(EditorUndoTestHost.Pane a, EditorUndoTestHost.Pane b) = await OpenTwoAsync(host, "alpha", "beta old");

		RenameAcrossBoth(host, a, b, bOffset: 5);

		// The barrier removes the spanning step that holds the group before the continuation arrives.
		a.History.RecordBarrier("the file changed while it was closed");

		Assert.IsFalse(b.History.CanUndo);

		Continue(b, () => b.Editor.Document.Replace(0, 4, "BETA"));

		Assert.AreEqual("BETA new", b.Editor.Text);
		Assert.AreSequenceEqual(["Edit"], [.. b.History.UndoSteps.Select(step => step.Description)]);

		await UndoAsync(host, b);

		Assert.AreEqual("beta new", b.Editor.Text, "The rename left the history with the barrier, so the undo takes back the continuation alone.");
		Assert.IsFalse(b.History.CanUndo);
	}

	[TestMethod]
	public async Task AContinuationThatChangesNoText_JoinsTheGroupBeforeItWithoutAMismatch()
	{
		await using EditorUndoTestHost host = new("keep ");
		EditorUndoTestHost.Pane pane = await host.OpenAsync(s_noMerge);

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

		UndoResult result = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("keep earlier", pane.Editor.Text);
		Assert.AreEqual(epoch, pane.Recorder.Epoch);
	}

	[TestMethod]
	public async Task AForeignGroupOnTheEngineStack_IsPlayedBackAndTheEntryFallsBackToTheText()
	{
		await using EditorUndoTestHost host = new("one");
		EditorUndoTestHost.Pane pane = await host.OpenAsync(s_noMerge);

		pane.Editor.Document.Replace(0, 3, "two");

		var foreign = new ForeignOperation();

		pane.Editor.Document.UndoStack.Push(foreign);

		int epoch = pane.Recorder.Epoch;

		UndoResult result = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("one", pane.Editor.Text);
		Assert.AreNotEqual(epoch, pane.Recorder.Epoch);
		Assert.AreEqual((1, 1), (foreign.Undone, foreign.Redone), "The foreign group was played and then played back.");
		Assert.AreEqual(UndoOutcome.Applied, (await host.Histories.RedoAsync(pane.History, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("two", pane.Editor.Text);
	}

	private static async Task<(EditorUndoTestHost.Pane A, EditorUndoTestHost.Pane B)> OpenTwoAsync(
		EditorUndoTestHost host,
		string first,
		string second
	)
	{
		return (await host.OpenAsync(s_noMerge, host.NewDocument(first)), await host.OpenAsync(s_noMerge, host.NewDocument(second)));
	}

	// Replaces the whole of a with a capitalized word and the three characters of b that start at the offset with "new", as one step.
	private static void RenameAcrossBoth(EditorUndoTestHost host, EditorUndoTestHost.Pane a, EditorUndoTestHost.Pane b, int bOffset)
	{
		using (host.Histories.UndoTracker.BeginGroup("Rename symbol"))
		{
			a.Editor.Document.Replace(0, a.Editor.Document.TextLength, a.Editor.Text.ToUpperInvariant());
			b.Editor.Document.Replace(bOffset, 3, "new");
		}
	}

	private async Task UndoAsync(EditorUndoTestHost host, EditorUndoTestHost.Pane pane)
	{
		UndoResult result = await host.Histories.UndoAsync(pane.History, TestContext.CancellationToken);
		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
	}

	private async Task RedoAsync(EditorUndoTestHost host, EditorUndoTestHost.Pane pane)
	{
		UndoResult result = await host.Histories.RedoAsync(pane.History, TestContext.CancellationToken);
		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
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
