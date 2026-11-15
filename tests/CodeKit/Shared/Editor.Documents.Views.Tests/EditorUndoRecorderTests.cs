using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Undo;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Undo;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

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
		await using Rig rig = new("one two");
		Rig.Pane pane = await rig.OpenAsync();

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
		await using Rig rig = new("abc");
		Rig.Pane pane = await rig.OpenAsync();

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
		await using Rig rig = new("");
		Rig.Pane pane = await rig.OpenAsync();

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
		await using Rig rig = new("");
		Rig.Pane pane = await rig.OpenAsync();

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
		await using Rig rig = new("xxxx");
		Rig.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Insert(0, "a");
		pane.Editor.Document.Insert(3, "b");

		Assert.HasCount(2, pane.History.UndoDescriptions);
	}

	[TestMethod]
	public async Task ABackspaceRun_JoinsIntoOneStep()
	{
		await using Rig rig = new("hello");
		Rig.Pane pane = await rig.OpenAsync();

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
		await using Rig rig = new("");
		Rig.Pane pane = await rig.OpenAsync(new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.Zero });

		TypeCharacters(pane, "abc", rig);

		Assert.HasCount(3, pane.History.UndoDescriptions);
	}

	[TestMethod]
	public async Task ASave_SealsTheRunOfTyping()
	{
		await using Rig rig = new("");
		Rig.Pane pane = await rig.OpenAsync();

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
		await using Rig rig = new("text");
		Rig.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.BeginUpdate();
		pane.Editor.Document.EndUpdate();

		Assert.IsFalse(pane.History.CanUndo);
	}

	[TestMethod]
	public async Task AContinuedGroup_JoinsTheStepBeforeIt()
	{
		await using Rig rig = new("");
		Rig.Pane pane = await rig.OpenAsync(new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.Zero });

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
		await using Rig rig = new("one");

		Rig.Pane first = await rig.OpenAsync();
		Rig.Pane second = await rig.OpenAsync(uri: first.Uri);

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
		await using Rig rig = new("one");

		Rig.Pane first = await rig.OpenAsync();
		Rig.Pane second = await rig.OpenAsync(uri: first.Uri);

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
		await using Rig rig = new("one");

		Rig.Pane first = await rig.OpenAsync();
		Rig.Pane second = await rig.OpenAsync(uri: first.Uri);

		first.Recorder.Dispose();

		Assert.IsTrue(second.Recorder.IsRecording);

		second.Editor.Document.Replace(0, 3, "two");

		Assert.AreEqual("Edit", second.History.NextUndoDescription);
	}

	[TestMethod]
	public async Task AnEntry_OfADisposedRecorder_UndoesThroughTheStore()
	{
		await using Rig rig = new("one");
		Rig.Pane pane = await rig.OpenAsync();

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
		await using Rig rig = new("abc");
		Rig.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 1, "x");
		pane.Editor.Document.UndoStack.Undo();

		Assert.IsFalse(pane.History.CanUndo);
		StringAssert.Contains((await pane.History.UndoAsync(TestContext.CancellationToken)).Message, "undo outside the history");
	}

	[TestMethod]
	public async Task AClearOfTheEngineStack_RecordsABarrier()
	{
		await using Rig rig = new("abc");
		Rig.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 1, "x");
		pane.Editor.Document.UndoStack.ClearAll();

		Assert.IsFalse(pane.History.CanUndo);
		StringAssert.Contains((await pane.History.UndoAsync(TestContext.CancellationToken)).Message, "cleared its undo stack");
	}

	[TestMethod]
	public async Task TheEngineGesture_UndoesThroughTheHistory()
	{
		await using Rig rig = new("one");
		Rig.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		Assert.IsTrue(pane.Editor.CanUndo);
		Assert.IsTrue(pane.Editor.Undo());

		Assert.AreEqual("one", pane.Editor.Text);
		Assert.AreEqual("Edit", pane.History.NextRedoDescription);
	}

	[TestMethod]
	public async Task TheLastViewThatCloses_DropsTheTypingOfTheDocument()
	{
		await using Rig rig = new("one");
		Rig.Pane pane = await rig.OpenAsync();

		pane.Editor.Document.Replace(0, 3, "two");

		pane.Recorder.Dispose();
		rig.Coordinator.DetachView(pane.View);

		Assert.IsFalse(rig.Histories.TryGetHistory(pane.Uri, out _));
	}

	[TestMethod]
	public async Task TheEngineSizeLimit_FollowsTheEntriesOfTheHistory()
	{
		await using Rig rig = new("");
		Rig.Pane pane = await rig.OpenAsync(new EditorUndoRecorderOptions { TypingMergeWindow = TimeSpan.Zero });

		pane.Editor.Document.Insert(0, "a");
		pane.Editor.Document.Insert(1, "b");

		Assert.AreEqual(3, pane.Editor.Document.UndoStack.SizeLimit);
	}

	private static void TypeCharacters(Rig.Pane pane, string characters, Rig rig, int offset = 0)
	{
		foreach (char character in characters)
		{
			pane.Editor.Document.Insert(offset++, character.ToString());
			rig.Clock.Advance(TimeSpan.FromMilliseconds(100));
		}
	}

	private sealed class Rig : IAsyncDisposable
	{
		private static readonly DocumentOpenOptions s_openOptions = new()
		{
			NoBomEncodings = [TextEncoding.Utf8],
			NewFileFormat = new TextFileFormat(TextEncoding.Utf8, HasBom: false, LineTerminatorStyle.Lf),
		};

		private readonly DocumentStore _store = new(new LocalDocumentFileSystem());
		private readonly DocumentUri _uri;
		private readonly List<Pane> _panes = [];

		internal Rig(string text)
		{
			Coordinator = new DocumentViewCoordinator(_store, UiDispatcher.FromCurrent());
			Histories = new DocumentHistoryTracker(Coordinator);
			Clock = new FakeTimeProvider();

			_uri = _store.CreateUntitled(text, s_openOptions).Snapshot!.DocumentUri;
		}

		internal DocumentViewCoordinator Coordinator { get; }

		internal DocumentHistoryTracker Histories { get; }

		internal FakeTimeProvider Clock { get; }

		internal async Task<Pane> OpenAsync(EditorUndoRecorderOptions? options = null, DocumentUri? uri = null)
		{
			var editor = new TextEditor();
			var view = new EditorDocumentView($"view-{_panes.Count}", editor);

			DocumentViewCoordinatorOpenResult attached = await Coordinator.AttachViewAsync(uri ?? _uri, view);

			Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, attached.Outcome == DocumentViewCoordinatorOpenOutcome.AlreadyOpen ? DocumentViewCoordinatorOpenOutcome.Opened : attached.Outcome);

			var recorder = new EditorUndoRecorder(editor, view, Histories, options: (options ?? EditorUndoRecorderOptions.Default) with { Clock = Clock });
			var pane = new Pane(editor, view, recorder, Uri: _uri);

			_panes.Add(pane);
			return pane;
		}

		public async ValueTask DisposeAsync()
		{
			foreach (Pane pane in _panes)
				pane.Recorder.Dispose();

			Histories.Dispose();
			await Coordinator.DisposeAsync();
		}

		internal sealed record Pane(TextEditor Editor, EditorDocumentView View, EditorUndoRecorder Recorder, DocumentUri Uri)
		{
			internal UndoHistory History => Recorder.History;
		}
	}
}
