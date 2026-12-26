using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class DocumentRecordingLeaseTests
{
	private string? _author;

	public required TestContext TestContext { get; set; }

	// A dispatcher of another window runs the refresh later, when the author and the group of the publisher are the current ones.
	[TestMethod]
	public async Task Record_InAnotherWindowThanTheTyping_IsTheStepOfWhoeverTyped()
	{
		using var window = new DedicatedThreadDispatcher("window");

		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", window);
		var typist = new RecordingWindowView("typist", host.Dispatcher);

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		await window.InvokeAsync(() => recorder.Join(histories, () => _author), TestContext.CancellationToken);
		typist.Join(histories, () => _author);

		_author = "ada";
		typist.Type("typed");
		_author = "agent";

		using (histories.UndoTracker.BeginGroup("Format", "agent"))
			await histories.PublishAsync(history, TestContext.CancellationToken);

		Assert.AreEqual("typed", recorder.Text);
		Assert.AreSequenceEqual(["Edit by ada"], Steps(history));
	}

	// The view implements the contract itself, so nothing but its edit event tells who typed.
	[TestMethod]
	public async Task Record_OfTypingInAViewWithoutTheBaseClass_IsTheStepOfWhoeverTypedLast()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", host.Dispatcher);
		var typist = new FakePublishingView("typist");

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		recorder.Join(histories, () => _author);
		using DocumentRecordingLease lease = histories.JoinRecording(DocumentUri.FromLocalPath(host.DocumentPath), typist, _ => { }, () => _author);

		_author = "ada";
		typist.Type("typed");
		_author = "agent";

		using (histories.UndoTracker.BeginGroup("Format", "agent"))
			await histories.PublishAsync(history, TestContext.CancellationToken);

		Assert.AreSequenceEqual(["Edit by ada"], Steps(history));
	}

	[TestMethod]
	public async Task Record_OfAReplacementThatNobodyTyped_IsTheStepOfWhoeverMadeIt()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", host.Dispatcher);
		var typist = new RecordingWindowView("typist", host.Dispatcher);

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		recorder.Join(histories, () => _author);
		typist.Join(histories, () => _author);

		_author = "ada";
		typist.Type("typed");
		await histories.PublishAsync(history, TestContext.CancellationToken);

		_author = "agent";

		Assert.IsTrue(host.Coordinator.Documents.TryGetSnapshot(DocumentUri.FromLocalPath(host.DocumentPath), out DocumentSnapshot? snapshot));

		_ = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, "formatted", snapshot.FileFormat),
			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["Edit by agent", "Edit by ada"], Steps(history));
	}

	// A handler starts work while the view takes the typing over, and that work carries the flow of the refresh.
	[TestMethod]
	public async Task Record_InWorkThatARefreshStarted_IsTheStepOfWhoeverIsTheCurrentAuthor()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", host.Dispatcher);
		var typist = new RecordingWindowView("typist", host.Dispatcher);

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		recorder.Join(histories, () => _author);
		typist.Join(histories, () => _author);

		var isPublished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		Task formatted = Task.CompletedTask;

		async Task FormatAsync()
		{
			await isPublished.Task;
			recorder.Type("formatted");
		}

		recorder.OnReplaced = () => formatted = FormatAsync();

		_author = "ada";
		typist.Type("typed");
		_author = "agent";
		await histories.PublishAsync(history, TestContext.CancellationToken);

		isPublished.SetResult();
		await formatted;

		Assert.AreSequenceEqual(["Edit by agent", "Edit by ada"], Steps(history));
	}

	[TestMethod]
	public async Task Record_AtAHandOverToAViewThatHeldNothingBack_IsTheStepOfWhoeverClosed()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", host.Dispatcher);
		var typist = new RecordingWindowView("typist", host.Dispatcher);

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		recorder.Join(histories, () => _author);
		typist.Join(histories, () => _author);

		_author = "grace";
		typist.Type("typed");
		await histories.PublishAsync(history, TestContext.CancellationToken);

		_author = "ada";
		recorder.Type("typed and lost");

		// The closing view takes the typing with it that it had not published, so the document goes back to the text of the other view.
		_author = "agent";
		recorder.Leave();

		Assert.AreSequenceEqual(["Edit by agent", "Edit by ada", "Edit by grace"], Steps(history));
	}

	[TestMethod]
	public async Task ABlankAuthor_IsRefusedWhereTheResolverIsAsked()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var typist = new RecordingWindowView("typist", host.Dispatcher);

		_ = await OpenAsync(host, histories, new RecordingWindowView("recorder", host.Dispatcher), typist);
		typist.Join(histories, () => " ");

		_ = Assert.ThrowsExactly<ArgumentException>(() => typist.Type("typed"));
	}

	[TestMethod]
	public async Task PendingChangesChanged_IsRaisedWhenTypingBeginsAndEndsToBeHeldBack_AndNotForEveryKey()
	{
		List<Exception> faults = [];

		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator, reportFault: faults.Add);

		var recorder = new RecordingWindowView("recorder", host.Dispatcher);
		var typist = new RecordingWindowView("typist", host.Dispatcher);

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		recorder.Join(histories);
		typist.Join(histories);

		List<bool> answers = [];

		histories.PendingChangesChanged += (_, _) => throw new InvalidOperationException("The toolbar is gone.");
		histories.PendingChangesChanged += (_, _) => answers.Add(histories.HasPendingChanges(history));

		recorder.Type("a");
		Assert.IsEmpty(answers, "The typing of the recording view is a step already.");

		await histories.PublishAsync(history, TestContext.CancellationToken);

		typist.Type("ab");
		typist.Type("abc");
		Assert.AreSequenceEqual([true], answers);

		await histories.PublishAsync(history, TestContext.CancellationToken);
		Assert.AreSequenceEqual([true, false], answers);

		// The typist takes the recording over, which records what it held back.
		typist.Type("abcd");
		recorder.Leave();
		Assert.AreSequenceEqual([true, false, true, false], answers);
		Assert.HasCount(4, faults);
	}

	[TestMethod]
	public async Task HasPendingChanges_KnowsWhatAViewOfAnotherWindowHoldsBack()
	{
		using var window = new DedicatedThreadDispatcher("window");

		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", host.Dispatcher);
		var typist = new RecordingWindowView("typist", window);

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		recorder.Join(histories);
		Assert.IsFalse(histories.HasPendingChanges(history));

		await window.InvokeAsync(() => typist.Type("typed"), TestContext.CancellationToken);
		Assert.IsTrue(histories.HasPendingChanges(history));

		await histories.PublishAsync(history, TestContext.CancellationToken);
		Assert.IsFalse(histories.HasPendingChanges(history));
	}

	// The view learns of the rename on its own thread, which creates the recorder first.
	[TestMethod]
	public async Task JoinRecording_OfAViewThatDoesNotKnowOfARenameYet_RecordsTheHistoryOfItsDocument()
	{
		using var window = new DedicatedThreadDispatcher("window");

		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", window);
		UndoHistory history = await OpenAsync(host, histories, recorder);
		Task<DocumentUri> renaming = window.Invoke(() => JoinDuringARename(host, histories, recorder));

		await AssertRecordsAsync(histories, recorder, await renaming);
		Assert.AreEqual(1, history.RedoSteps.Count);
	}

	[TestMethod]
	public async Task JoinRecording_DuringARenameBeforeTheTrackerHearsOfTheOpen_RecordsTheHistoryOfItsDocument()
	{
		using var window = new DedicatedThreadDispatcher("window");
		await using var host = new CoordinatorTestHost();

		DocumentHistoryTracker? histories = null;
		Task<DocumentUri>? renaming = null;
		var recorder = new RecordingWindowView("recorder", window);

		host.Coordinator.AttachedDocumentChanged += (_, e) =>
		{
			if (e.Kind == AttachedDocumentChangeKind.Opened)
				renaming = window.Invoke(() => JoinDuringARename(host, histories!, recorder));
		};

		using (histories = new DocumentHistoryTracker(host.Coordinator))
		{
			_ = await host.Coordinator.OpenWithViewAsync(host.DocumentPath, recorder, cancellationToken: TestContext.CancellationToken);
			await AssertRecordsAsync(histories, recorder, await renaming!);
		}
	}

	[TestMethod]
	public async Task HasPendingChanges_LeavesOutTypingInAConflict_BecauseNoPublicationTakesIt()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", host.Dispatcher);
		var typist = new RecordingWindowView("typist", host.Dispatcher);

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		recorder.Join(histories);
		typist.Join(histories);

		typist.Type("mine");
		recorder.Type("yours");

		int raised = 0;
		histories.PendingChangesChanged += (_, _) => raised++;

		await histories.PublishAsync(history, TestContext.CancellationToken);

		Assert.IsTrue(typist.HasConflict);
		Assert.IsFalse(histories.HasPendingChanges(history));
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task PendingChangesChanged_AtTheEndOfAConflict_TellsWhatTheViewHoldsBackThen(bool keepsViewText)
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", host.Dispatcher);
		var typist = new RecordingWindowView("typist", host.Dispatcher);

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		recorder.Join(histories);
		typist.Join(histories);

		bool isPending = false;
		histories.PendingChangesChanged += (_, _) => isPending = histories.HasPendingChanges(history);

		typist.Type("mine");
		recorder.Type("yours");
		await histories.PublishAsync(history, TestContext.CancellationToken);
		Assert.IsTrue(typist.HasConflict);

		if (keepsViewText)
			typist.KeepViewText();
		else
			typist.TakeStoreText();

		Assert.IsFalse(histories.HasPendingChanges(history));
		Assert.IsFalse(isPending, "The toolbar offers the undo of typing that no view holds back.");
	}

	private async Task<UndoHistory> OpenAsync(CoordinatorTestHost host, DocumentHistoryTracker histories, params IDocumentView[] views)
	{
		foreach (IDocumentView view in views)
			_ = await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken);

		return histories.GetOrCreateHistory(DocumentUri.FromLocalPath(host.DocumentPath));
	}

	// Holds the thread of the view until the store renamed the document, so the view still has the old name when its recorder joins.
	private Task<DocumentUri> JoinDuringARename(CoordinatorTestHost host, DocumentHistoryTracker histories, RecordingWindowView recorder)
	{
		var newUri = DocumentUri.FromLocalPath(Path.Combine(host.FolderPath, "renamed.txt"));

		Assert.IsTrue(host.Store.TryGetSnapshot(recorder.DocumentUri!, out DocumentSnapshot? snapshot));

		Task renaming = Task.Run(
			() => host.Coordinator.RenameAsync(
				new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, newUri.LocalPath!),
				TestContext.CancellationToken
			),
			TestContext.CancellationToken
		);

		Assert.IsTrue(SpinWait.SpinUntil(() => host.Store.TryGetSnapshot(newUri, out _), TimeSpan.FromSeconds(30)));
		_ = histories.TryGetHistory(newUri, out _);

		Assert.AreNotEqual(newUri, recorder.DocumentUri);
		recorder.Join(histories);

		return FinishAsync();

		async Task<DocumentUri> FinishAsync()
		{
			await renaming.ConfigureAwait(false);
			return newUri;
		}
	}

	private async Task AssertRecordsAsync(DocumentHistoryTracker histories, RecordingWindowView recorder, DocumentUri documentUri)
	{
		await recorder.Dispatcher.InvokeAsync(() => recorder.Type("typed"), TestContext.CancellationToken);

		UndoHistory history = histories.GetOrCreateHistory(documentUri);
		Assert.AreEqual(1, history.UndoSteps.Count);

		UndoResult undone = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("initial", recorder.Text);
	}

	private static string[] Steps(UndoHistory history) =>
		[.. history.UndoSteps.Select(step => $"{step.Description} by {string.Join("+", step.Authors)}")];
}
