using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class DocumentHistoryTrackerTests
{
	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	public required TestContext TestContext { get; set; }

	private static IUndoEntry Entry(string description, List<string>? log = null) =>
		UndoEntryFactory.Create(description, () => log?.Add($"undo {description}"), () => log?.Add($"redo {description}"));

	private static IUndoEntry CheckingEntry(string description) =>
		UndoEntryFactory.Create(description, () => { }, () => { }, checkUndo: () => UndoReadiness.Ready, checkRedo: () => UndoReadiness.Ready);

	[TestMethod]
	public async Task GetOrCreateHistory_FindsTheHistoryUnderTheIdentityOfTheStore()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		UndoHistory history = histories.GetOrCreateHistory(DocumentUri.FromLocalPath(host.DocumentPath));

		Assert.AreSame(history, histories.GetOrCreateHistory(DocumentUri.FromLocalPath(host.DocumentPath)));
		Assert.IsTrue(histories.TryGetHistory(DocumentUri.FromLocalPath(host.DocumentPath), out UndoHistory? found));
		Assert.AreSame(history, found);
	}

	[TestMethod]
	public async Task TheHistoryOfAnUntitledDocument_StartsWithNoSavedPointAndAFileKeepsItsOwn()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentUri untitled = host.Store.CreateUntitled("text", s_openOptions).Snapshot!.DocumentUri;

		UndoHistory untitledHistory = histories.GetOrCreateHistory(untitled);
		UndoHistory fileHistory = histories.GetOrCreateHistory(DocumentUri.FromLocalPath(host.DocumentPath));

		Assert.IsTrue(untitledHistory.IsDirty);
		Assert.IsFalse(fileHistory.IsDirty);

		Assert.AreSame(untitledHistory, histories.GetOrCreateHistory(untitled));
		Assert.IsTrue(untitledHistory.IsDirty);

		untitledHistory.MarkSaved();

		Assert.IsFalse(histories.GetOrCreateHistory(untitled).IsDirty, "A later lookup does not forget the point that a save marked.");
	}

	[TestMethod]
	public async Task OpeningADocument_CreatesItsHistoryInTheTracker()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();

		Assert.IsTrue(histories.UndoTracker.TryGetHistory(opened.DocumentUri, out UndoHistory? history));
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task ClosingTheLastView_DropsTheOwnEntriesAndRemovesTheEmptyHistory()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		history.Record(Entry("Typing"));
		host.Coordinator.DetachView(host.View);

		Assert.IsFalse(history.CanUndo);
		Assert.IsFalse(histories.UndoTracker.TryGetHistory(opened.DocumentUri, out _));
	}

	[TestMethod]
	public async Task ClosingTheLastView_KeepsAHistoryThatHoldsASpanningEntry()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		UndoHistory other = histories.UndoTracker.CreateHistory("other");

		history.Record(Entry("Typing"));

		using (histories.UndoTracker.BeginGroup("Rename"))
		{
			history.Record(CheckingEntry("Rename here"));
			other.Record(Entry("Rename there"));
		}

		history.Record(Entry("More typing"));
		host.Coordinator.DetachView(host.View);

		Assert.AreSequenceEqual(["Rename"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.IsTrue(histories.UndoTracker.TryGetHistory(opened.DocumentUri, out _));
	}

	[TestMethod]
	public async Task ClosingTheLastView_WhileTheHostBlocksTheUndo_KeepsTheSharedStepOfTheOtherHistory()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		UndoHistory other = histories.UndoTracker.CreateHistory("other");

		using (histories.UndoTracker.BeginGroup("Rename"))
		{
			history.Record(Entry("Rename here"));
			other.Record(Entry("Rename there"));
		}

		using (history.BlockUndo("Edit in a window"))
			host.Coordinator.DetachView(host.View);

		Assert.AreEqual("Rename", other.NextUndo?.Description);
	}

	[TestMethod]
	public async Task OpeningAgainAfterTheFileChanged_EndsTheHistoryWithABarrier()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		UndoHistory other = histories.UndoTracker.CreateHistory("other");

		using (histories.UndoTracker.BeginGroup("Rename"))
		{
			history.Record(Entry("Rename here"));
			other.Record(Entry("Rename there"));
		}

		host.Coordinator.DetachView(host.View);

		await File.WriteAllTextAsync(host.DocumentPath, "changed outside", TestContext.CancellationToken);
		_ = await host.Coordinator.ReloadAsync(new DocumentReloadRequest(host.Store.GetSnapshots()[0].Identity), TestContext.CancellationToken);

		_ = await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: new FakeCoordinatorView(host, "second-view"),
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsFalse(history.CanUndo);

		Assert.AreEqual(
			"Nothing to undo after the file changed while it was closed.",
			(await history.UndoAsync(TestContext.CancellationToken)).Message
		);
	}

	[TestMethod]
	public async Task ASave_MarksTheSavedPointOfTheHistory()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		history.Record(Entry("Typing"));

		Assert.IsTrue(history.IsDirty);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat),
			TestContext.CancellationToken
		);

		DocumentSnapshot edited = replaced.StoreResult!.Snapshot!;

		_ = await host.Coordinator.SaveAsync(new DocumentSaveRequest(edited.Identity, edited.OnDiskStamp), TestContext.CancellationToken);

		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task ASaveAsOfAnUntitledDocument_MarksTheSavedPointOfItsHistory()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentViewCoordinatorOpenResult created = await host.Coordinator.CreateUntitledWithViewAsync(
			initialText: string.Empty,
			view: host.View,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		UndoHistory history = histories.GetOrCreateHistory(created.Snapshot!.DocumentUri);
		history.Record(Entry("Typing"));

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> typed = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(created.Snapshot.Identity, "notes", created.Snapshot.FileFormat),
			TestContext.CancellationToken
		);

		DocumentSnapshot dirty = typed.StoreResult!.Snapshot!;
		string target = Path.Combine(host.FolderPath, "saved.txt");

		DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> saved = await host.Coordinator.SaveAsAsync(
			new DocumentSaveAsRequest(dirty.Identity, dirty.OnDiskStamp, target),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.StoreResult.Outcome);
		Assert.IsFalse(saved.StoreResult.Snapshot!.IsDirty);
		Assert.IsTrue(histories.TryGetHistory(DocumentUri.FromLocalPath(target), out UndoHistory? moved));
		Assert.AreSame(history, moved);
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task ASaveAsOfADirtyFileDocument_MarksTheSavedPointOfItsHistory()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		history.Record(Entry("Typing"));

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> typed = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat),
			TestContext.CancellationToken
		);

		DocumentSnapshot dirty = typed.StoreResult!.Snapshot!;

		DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> saved = await host.Coordinator.SaveAsAsync(
			new DocumentSaveAsRequest(dirty.Identity, dirty.OnDiskStamp, Path.Combine(host.FolderPath, "copy.txt")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.StoreResult.Outcome);
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task AReloadFromDisk_MarksTheSavedPointOfTheHistory()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		history.Record(Entry("Typing"));
		File.WriteAllText(host.DocumentPath, "changed by another program");

		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> reloaded = await host.Coordinator.ReloadAsync(
			new DocumentReloadRequest(opened.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.Reloaded, reloaded.StoreResult?.Outcome);
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task ADiscard_MarksTheSavedPointOfTheHistory()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		history.Record(Entry("Typing"));

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> typed = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat),
			TestContext.CancellationToken
		);

		DocumentSnapshot dirty = typed.StoreResult!.Snapshot!;

		Assert.IsTrue(history.IsDirty);

		_ = await host.Coordinator.DiscardAsync(new DocumentDiscardRequest(dirty.Identity), TestContext.CancellationToken);

		Assert.IsTrue(host.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? discarded));
		Assert.IsFalse(discarded.IsDirty);
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task ARename_MovesTheHistoryToTheNewKey()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		history.Record(Entry("Typing"));

		string renamedPath = Path.Combine(host.FolderPath, "renamed.txt");

		_ = await host.Coordinator.RenameAsync(
			new DocumentRenameRequest(opened.Identity, opened.OnDiskStamp, renamedPath),
			TestContext.CancellationToken
		);

		Assert.IsTrue(histories.TryGetHistory(DocumentUri.FromLocalPath(renamedPath), out UndoHistory? found));
		Assert.AreSame(history, found);
		Assert.AreEqual("renamed.txt", history.DisplayName);
		Assert.IsFalse(histories.TryGetHistory(opened.DocumentUri, out _));
	}

	// The message of a refusal names the document, and not the key of its history.
	[TestMethod]
	public async Task ARefusalOverSeveralDocuments_NamesTheDocumentThatHoldsTheStepInTheWay()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		UndoHistory first = histories.GetOrCreateHistory(DocumentUri.FromLocalPath(Path.Combine(host.FolderPath, "first.txt")));
		UndoHistory second = histories.GetOrCreateHistory(DocumentUri.Untitled("New script"));

		using (histories.UndoTracker.BeginGroup("Rename"))
		{
			first.Record(Entry("Rename here"));
			second.Record(Entry("Rename there"));
		}

		second.Record(Entry("Typing"));

		UndoResult refused = await histories.UndoAsync(first, TestContext.CancellationToken);

		Assert.AreEqual("Undo 'Typing' in 'New script' first; it came after 'Rename'.", refused.Message);
	}

	[TestMethod]
	public async Task ATextEntry_BelongsToTheAuthorThatTheHostNames()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();

		Assert.AreEqual("ada", Create("ada").Author);
		Assert.IsNull(Create(author: null).Author);
		_ = Assert.ThrowsExactly<ArgumentException>(() => Create(" "));

		IUndoEntry Create(string? author) => histories.CreateTextEntry(histories.GetOrCreateHistory(opened.DocumentUri), "Edit", beforeText: "a", afterText: "b", author);
	}

	[TestMethod]
	public async Task ATextEntry_UndoesAndRedoesThroughTheStoreAndRefusesOnceTheTextMovedOn()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		_ = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat),
			TestContext.CancellationToken
		);

		history.Record(histories.CreateTextEntry(history, description: "Edit", beforeText: "initial", afterText: "edited"));

		Assert.AreEqual(UndoOutcome.Applied, (await histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("initial", await histories.PublishAndReadTextAsync(opened.DocumentUri, TestContext.CancellationToken));

		Assert.AreEqual(UndoOutcome.Applied, (await histories.RedoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("edited", await histories.PublishAndReadTextAsync(opened.DocumentUri, TestContext.CancellationToken));

		DocumentSnapshot current = host.Store.GetSnapshots()[0];

		_ = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(current.Identity, "typed after", current.FileFormat),
			TestContext.CancellationToken
		);

		UndoResult refused = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("'document.txt' changed after \"Edit\".", refused.Message);
		Assert.IsTrue(history.CanUndo);
	}

	[TestMethod]
	public async Task ATextEntry_WhoseTokenIsCanceledWhileTheStoreReplacesTheText_IsAppliedBecauseTheDocumentChanged()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		_ = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat),
			TestContext.CancellationToken
		);

		history.Record(histories.CreateTextEntry(history, description: "Edit", beforeText: "initial", afterText: "edited"));

		using var canceling = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

		host.View.OnRefresh = canceling.Cancel;

		UndoResult result = await histories.UndoAsync(history, canceling.Token);

		Assert.IsTrue(canceling.IsCancellationRequested, "The token was canceled while the views followed the replacement.");
		Assert.AreEqual(UndoOutcome.Applied, result.Outcome, result.Message);
		Assert.AreEqual("initial", await histories.PublishAndReadTextAsync(opened.DocumentUri, TestContext.CancellationToken));
		Assert.IsTrue(history.CanRedo);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task ATextEntry_WhoseTokenWasCanceledBeforeTheReplacement_IsCanceledAndLeavesTheText()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		_ = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat),
			TestContext.CancellationToken
		);

		history.Record(histories.CreateTextEntry(history, description: "Edit", beforeText: "initial", afterText: "edited"));

		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		UndoResult result = await histories.UndoAsync(history, canceled.Token);

		Assert.AreEqual(UndoOutcome.Canceled, result.Outcome);
		Assert.AreEqual("edited", await histories.PublishAndReadTextAsync(opened.DocumentUri, TestContext.CancellationToken));
		Assert.IsTrue(history.CanUndo);
	}

	[TestMethod]
	public async Task PublishAsync_LetsTheViewsOfTheDocumentPublish_AndThrowsForItsToken()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

		var view = new FakePublishingView("editor");

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;

		UndoHistory ofDocument = histories.GetOrCreateHistory(opened.DocumentUri);
		UndoHistory ofExplorer = histories.UndoTracker.CreateHistory("explorer");

		int publications = 0;

		view.OnPublish = () => publications++;

		await histories.PublishAsync(ofExplorer, TestContext.CancellationToken);

		Assert.AreEqual(0, publications);

		await histories.PublishAsync(ofDocument, TestContext.CancellationToken);

		Assert.AreEqual(1, publications);

		view.OnPublish = cancellation.Cancel;

		_ = await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => await histories.PublishAsync(ofDocument, cancellation.Token));
	}

	// The publication asks the view on its own thread, and the entry has no dispatcher, so it touches what the caller's thread owns.
	[TestMethod]
	public async Task AnUndoAndARedo_RunTheEntryOnTheThreadOfTheCaller_AlsoWhenAViewBelongsToAnotherWindow()
	{
		using var main = new DedicatedThreadDispatcher("main");
		using var window = new DedicatedThreadDispatcher("window");

		await using var host = new CoordinatorTestHost(customDispatch: action => main.InvokeAsync(action));
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(
				host.DocumentPath,
				new GatedWindowView("window", window),
				cancellationToken: TestContext.CancellationToken
			)
		).Snapshot!;

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		List<bool> isOnMain = [];

		history.Record(UndoEntryFactory.Create("Bookmark", () => isOnMain.Add(main.CheckAccess()), () => isOnMain.Add(main.CheckAccess())));

		async Task RunAsync()
		{
			Assert.AreEqual(UndoOutcome.Applied, (await histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
			Assert.AreEqual(UndoOutcome.Applied, (await histories.RedoAsync(history, TestContext.CancellationToken)).Outcome);
		}

		Task run = Task.CompletedTask;

		await main.InvokeAsync(() => run = RunAsync());
		await run.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken);

		Assert.AreSequenceEqual([true, true], isOnMain);
	}

	[TestMethod]
	public async Task HasPendingChanges_IsTrueWhileAViewOfTheDocumentHoldsEditsBack()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var view = new FakePublishingView("editor");

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;

		UndoHistory ofDocument = histories.GetOrCreateHistory(opened.DocumentUri);
		UndoHistory ofExplorer = histories.UndoTracker.CreateHistory("explorer");

		Assert.IsFalse(histories.HasPendingChanges(ofDocument));

		view.Type("typed");

		Assert.IsTrue(histories.HasPendingChanges(ofDocument));
		Assert.IsFalse(histories.HasPendingChanges(ofExplorer), "The view shows no document of that history.");

		await histories.PublishAsync(ofDocument, TestContext.CancellationToken);

		Assert.IsFalse(histories.HasPendingChanges(ofDocument));
	}

	[TestMethod]
	public async Task PublishAsync_ReportsAFaultOfThePublication_AndTheUndoGoesOn()
	{
		List<Exception> faults = [];

		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator, reportFault: faults.Add);

		UndoHistory history = histories.GetOrCreateHistory(DocumentUri.FromLocalPath(host.DocumentPath));

		history.Record(UndoEntryFactory.Create("Edit", () => { }, () => { }));

		await host.Coordinator.DisposeAsync();
		await histories.PublishAsync(history, TestContext.CancellationToken);

		Assert.HasCount(1, faults);
		Assert.AreEqual(UndoOutcome.Applied, (await histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.HasCount(2, faults);
	}

	[TestMethod]
	public async Task PublishAndReadTextAsync_ATokenCanceledWhileTheViewsPublish_ThrowsWithTheToken()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

		var view = new FakePublishingView("editor");

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;

		view.OnPublish = cancellation.Cancel;

		OperationCanceledException canceled = await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
			_ = await histories.PublishAndReadTextAsync(opened.DocumentUri, cancellation.Token)
		);

		Assert.AreEqual(cancellation.Token, canceled.CancellationToken);
	}

	[TestMethod]
	public async Task ATextEntry_WhoseCheckIsCanceledWhileTheViewsPublish_ThrowsInsteadOfReportingABlockedView()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

		var view = new FakePublishingView("editor");

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;

		IUndoEntry entry = histories.CreateTextEntry(
			histories.GetOrCreateHistory(opened.DocumentUri),
			description: "Edit",
			beforeText: "initial",
			afterText: "edited"
		);

		view.OnPublish = cancellation.Cancel;

		_ = await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => _ = await entry.CheckUndoAsync(cancellation.Token));
		_ = await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => _ = await entry.CheckRedoAsync(cancellation.Token));
	}

	[TestMethod]
	public async Task ATextEntry_WhoseTokenIsCanceledWhileItsCheckPublishes_IsCanceledAndLeavesTheText()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

		var view = new FakePublishingView("editor");

		DocumentSnapshot opened = (
			await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		_ = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat),
			TestContext.CancellationToken
		);

		history.Record(histories.CreateTextEntry(history, description: "Edit", beforeText: "initial", afterText: "edited"));

		// The tracker publishes first, and the check of the entry publishes again; the token is canceled in the second publication.
		int publications = 0;

		view.OnPublish = () =>
		{
			if (++publications == 2)
				cancellation.Cancel();
		};

		UndoResult result = await histories.UndoAsync(history, cancellation.Token);

		Assert.AreEqual(2, publications);
		Assert.AreEqual(UndoOutcome.Canceled, result.Outcome, result.Message);
		Assert.AreEqual("edited", await histories.PublishAndReadTextAsync(opened.DocumentUri, TestContext.CancellationToken));
		Assert.IsTrue(history.CanUndo);
	}

	[TestMethod]
	public async Task ATextEntry_OfAFileThatIsGone_WaitsForItAndLeavesWithADiscard()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var missing = DocumentUri.FromLocalPath(Path.Combine(host.FolderPath, "missing.txt"));
		UndoHistory history = histories.GetOrCreateHistory(missing);

		history.Record(histories.CreateTextEntry(history, description: "Edit", beforeText: "a", afterText: "b"));

		UndoResult result = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("'missing.txt' was renamed or deleted after the edit.", result.Message);
		Assert.IsTrue(history.CanUndo);

		await File.WriteAllTextAsync(missing.LocalPath!, "b", TestContext.CancellationToken);
		Assert.AreEqual(UndoOutcome.Applied, (await histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);

		File.Delete(missing.LocalPath!);
		Assert.AreEqual(UndoOutcome.Refused, (await histories.RedoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.IsTrue(history.CanRedo);

		await File.WriteAllTextAsync(missing.LocalPath!, "a", TestContext.CancellationToken);
		Assert.AreEqual(UndoOutcome.Applied, (await histories.RedoAsync(history, TestContext.CancellationToken)).Outcome);

		File.Delete(missing.LocalPath!);
		history.Discard(history.NextUndo!, "a file that is gone");
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task AStepOverTwoFiles_OfWhichOneIsGone_WaitsWholeAndGoesBackInTheOtherAlone()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		UndoHistory kept = histories.GetOrCreateHistory(DocumentUri.FromLocalPath(host.DocumentPath));
		UndoHistory gone = histories.GetOrCreateHistory(DocumentUri.FromLocalPath(Path.Combine(host.FolderPath, "gone.txt")));

		await File.WriteAllTextAsync(host.DocumentPath, "b", TestContext.CancellationToken);

		using (histories.UndoTracker.BeginGroup("Rename symbol"))
		{
			foreach (UndoHistory history in (UndoHistory[])[kept, gone])
				history.Record(histories.CreateTextEntry(history, description: "Edit", beforeText: "a", afterText: "b"));
		}

		Assert.AreEqual(UndoOutcome.Refused, (await kept.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("b", await File.ReadAllTextAsync(host.DocumentPath, TestContext.CancellationToken));
		Assert.IsTrue(gone.CanUndo);

		Assert.AreEqual(UndoOutcome.Applied, (await kept.UndoHereOnlyAsync(kept.NextUndo!, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("a", await File.ReadAllTextAsync(host.DocumentPath, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task ATextEntry_OfAFileThatTheStoreDoesNotTrack_UndoesAndRedoesThroughTheFile()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var uri = DocumentUri.FromLocalPath(host.DocumentPath);
		UndoHistory history = histories.GetOrCreateHistory(uri);

		await File.WriteAllTextAsync(host.DocumentPath, "edited", TestContext.CancellationToken);

		history.Record(histories.CreateTextEntry(history, description: "Edit", beforeText: "initial", afterText: "edited"));

		Assert.IsFalse(host.Store.TryGetSnapshot(uri, out _));
		Assert.AreEqual(UndoOutcome.Applied, (await histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("initial", await File.ReadAllTextAsync(host.DocumentPath, TestContext.CancellationToken));
		Assert.IsFalse(host.Store.TryGetSnapshot(uri, out _), "The entry releases the document that it opened.");

		Assert.AreEqual(UndoOutcome.Applied, (await histories.RedoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("edited", await File.ReadAllTextAsync(host.DocumentPath, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task ATextEntry_OfAFileThatChangedOnDisk_RefusesAndKeepsTheFile()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var uri = DocumentUri.FromLocalPath(host.DocumentPath);
		UndoHistory history = histories.GetOrCreateHistory(uri);

		await File.WriteAllTextAsync(host.DocumentPath, "changed by another program", TestContext.CancellationToken);

		history.Record(histories.CreateTextEntry(history, description: "Edit", beforeText: "initial", afterText: "edited"));

		UndoResult result = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.IsTrue(history.CanUndo);
		Assert.AreEqual("changed by another program", await File.ReadAllTextAsync(host.DocumentPath, TestContext.CancellationToken));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task ATextEntry_FollowsItsDocumentToTheNewNameAndLeavesTheOldFile(bool isSaveAs)
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		string newPath = Path.Combine(host.FolderPath, "new-name.lua");

		await EditAndSaveAsync(host, opened.DocumentUri, "edited");
		history.Record(histories.CreateTextEntry(history, "Edit", beforeText: "initial", afterText: "edited"));

		// A run before the move must not tie the entry to the old name.
		Assert.AreEqual(UndoOutcome.Applied, (await histories.UndoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await histories.RedoAsync(history, TestContext.CancellationToken)).Outcome);

		await SaveAsync(host, opened.DocumentUri);
		await MoveAsync(host, opened.DocumentUri, newPath, isSaveAs);

		// Another file with the same text has the old name now, as a save-as leaves it.
		await File.WriteAllTextAsync(host.DocumentPath, "edited", TestContext.CancellationToken);

		UndoResult undone = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("initial", await histories.PublishAndReadTextAsync(DocumentUri.FromLocalPath(newPath), TestContext.CancellationToken));
		Assert.AreEqual("edited", await File.ReadAllTextAsync(host.DocumentPath, TestContext.CancellationToken));

		Assert.AreEqual(UndoOutcome.Applied, (await histories.RedoAsync(history, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("edited", await histories.PublishAndReadTextAsync(DocumentUri.FromLocalPath(newPath), TestContext.CancellationToken));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task ATextEntry_FollowsADocumentThatNoViewShows(bool isSaveAs)
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentUri uri = (await host.Coordinator.OpenAsync(host.DocumentPath, s_openOptions, TestContext.CancellationToken)).Snapshot!.DocumentUri;
		UndoHistory history = histories.GetOrCreateHistory(uri);
		string newPath = Path.Combine(host.FolderPath, "new-name.lua");

		await EditAndSaveAsync(host, uri, "edited");
		history.Record(histories.CreateTextEntry(history, "Edit", beforeText: "initial", afterText: "edited"));

		await MoveAsync(host, uri, newPath, isSaveAs);
		await File.WriteAllTextAsync(host.DocumentPath, "edited", TestContext.CancellationToken);

		UndoResult undone = await histories.UndoAsync(history, TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("initial", await histories.PublishAndReadTextAsync(DocumentUri.FromLocalPath(newPath), TestContext.CancellationToken));
		Assert.AreEqual("edited", await File.ReadAllTextAsync(host.DocumentPath, TestContext.CancellationToken));
		Assert.AreSame(history, histories.GetOrCreateHistory(DocumentUri.FromLocalPath(newPath)));
	}

	[TestMethod]
	public async Task ADocumentThatMovedWithoutAView_BringsItsHistoryToTheViewThatOpensIt()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentUri uri = (await host.Coordinator.OpenAsync(host.DocumentPath, s_openOptions, TestContext.CancellationToken)).Snapshot!.DocumentUri;
		UndoHistory history = histories.GetOrCreateHistory(uri);
		string newPath = Path.Combine(host.FolderPath, "new-name.lua");

		await EditAndSaveAsync(host, uri, "edited");
		history.Record(histories.CreateTextEntry(history, "Edit", beforeText: "initial", afterText: "edited"));

		await MoveAsync(host, uri, newPath, isSaveAs: false);
		_ = await host.Coordinator.OpenWithViewAsync(newPath, host.View, s_openOptions, TestContext.CancellationToken);

		Assert.IsTrue(histories.TryGetHistory(DocumentUri.FromLocalPath(newPath), out UndoHistory? found));
		Assert.AreSame(history, found);
		Assert.IsTrue(history.CanUndo);
	}

	// The file of the history is gone, and what lies at its name now is another one until that leaves again.
	[TestMethod]
	public async Task ARenameToTheNameOfAFileThatIsGone_TakesTheNameFromItsHistoryUntilTheRenameIsTakenBack()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		string otherPath = Path.Combine(host.FolderPath, "other.lua");
		var otherUri = DocumentUri.FromLocalPath(otherPath);
		UndoHistory gone = histories.GetOrCreateHistory(otherUri);

		gone.Record(histories.CreateTextEntry(gone, "Edit", beforeText: "before", afterText: "initial"));

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		await MoveAsync(host, opened.DocumentUri, otherPath, isSaveAs: false);

		Assert.AreSame(history, histories.GetOrCreateHistory(otherUri));

		// The moved file happens to hold the text that the change of the other one left.
		UndoResult refused = await gone.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("initial", File.ReadAllText(otherPath));

		await MoveAsync(host, otherUri, opened.DocumentUri.LocalPath!, isSaveAs: false);

		Assert.AreSame(gone, histories.GetOrCreateHistory(otherUri));
		Assert.AreSame(history, histories.GetOrCreateHistory(opened.DocumentUri));
		Assert.AreEqual(1, gone.UndoSteps.Count);
	}

	// A notice, an edit and an undo look a history up on threads of their own, and each follows a move that it finds first.
	[TestMethod]
	public async Task AMoveThatSeveralThreadsFollow_IsFollowedOnce()
	{
		const int ThreadCount = 4;

		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot current = (
			await host.Coordinator.OpenAsync(host.DocumentPath, s_openOptions, TestContext.CancellationToken)
		).Snapshot!;

		UndoHistory history = histories.GetOrCreateHistory(current.DocumentUri);
		history.Record(histories.CreateTextEntry(history, "Edit", beforeText: "before", afterText: "initial"));

		for (int round = 0; round < 300; round++)
		{
			string newPath = Path.Combine(host.FolderPath, $"name-{round}.lua");

			// The store tells no tracker of the move, so each lookup finds it.
			DocumentRenameResult moved = await host.Store.RenameAsync(
				new DocumentRenameRequest(current.Identity, current.OnDiskStamp, newPath),
				TestContext.CancellationToken
			);

			DocumentUri oldUri = current.DocumentUri;
			current = moved.Snapshot!;
			using var start = new Barrier(ThreadCount);

			UndoHistory[] found = await Task.WhenAll(
				Enumerable
					.Range(0, ThreadCount)
					.Select(index => Task.Factory.StartNew(
						() =>
						{
							start.SignalAndWait();

							if (index % 2 == 1)
								_ = histories.TryGetHistory(oldUri, out _);

							return histories.GetOrCreateHistory(current.DocumentUri);
						},

						TestContext.CancellationToken,
						TaskCreationOptions.LongRunning,
						TaskScheduler.Default
					))
			);

			Assert.IsTrue(found.All(each => ReferenceEquals(each, history)), $"Round {round} lost the history of the document.");
		}

		Assert.AreEqual(1, history.UndoSteps.Count);
	}

	// The view of a host with no editor engine records an entry for each change, and the host can add one of its own.
	[TestMethod]
	public async Task AStepWithAChangeOfTheHostOverATextEntry_IsCheckedByWhatTheChangeWillLeave()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		await EditAndSaveAsync(host, opened.DocumentUri, "newest");

		IUndoEntry text = histories.CreateTextEntry(history, "Edit", beforeText: "initial", afterText: "edited");
		IUndoEntry over = histories.CreateTextEntry(history, "Format", beforeText: "edited", afterText: "newest");

		using (histories.UndoTracker.BeginGroup("Clean up"))
		{
			history.Record(text);
			history.Record(new HostTextChange(over, files => histories.ForeseeText(files, history, "edited")));
		}

		UndoResult undone = await history.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.IsTrue(host.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual("initial", current.Content);
	}

	[TestMethod]
	public async Task AClosedView_KeepsTheHistoryThatAnOpenGroupChanged()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();
		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);

		using (histories.UndoTracker.BeginGroup("Clean up"))
		{
			history.Record(histories.CreateTextEntry(history, "Edit", beforeText: "initial", afterText: "edited"));
			host.Coordinator.DetachView(host.View);
		}

		Assert.IsTrue(histories.TryGetHistory(opened.DocumentUri, out UndoHistory? kept));
		Assert.AreSame(history, kept);
		Assert.AreEqual("Clean up", history.NextUndo?.Description);
	}

	private async Task EditAndSaveAsync(CoordinatorTestHost host, DocumentUri uri, string text)
	{
		Assert.IsTrue(host.Store.TryGetSnapshot(uri, out DocumentSnapshot? snapshot));

		_ = await host.Coordinator.ReplaceAsync(new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat), TestContext.CancellationToken);

		await SaveAsync(host, uri);
	}

	private async Task SaveAsync(CoordinatorTestHost host, DocumentUri uri)
	{
		Assert.IsTrue(host.Store.TryGetSnapshot(uri, out DocumentSnapshot? snapshot));

		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saved = await host.Coordinator.SaveAsync(
			new DocumentSaveRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.IsTrue(saved.StoreResult?.Succeeded, saved.StoreResult?.Failure?.Message);
	}

	private async Task MoveAsync(CoordinatorTestHost host, DocumentUri uri, string newPath, bool isSaveAs)
	{
		Assert.IsTrue(host.Store.TryGetSnapshot(uri, out DocumentSnapshot? snapshot));

		if (isSaveAs)
		{
			DocumentSaveAsResult saved = (
				await host.Coordinator.SaveAsAsync(
					new DocumentSaveAsRequest(snapshot.Identity, snapshot.OnDiskStamp, newPath),
					TestContext.CancellationToken
				)
			).StoreResult;

			Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.Outcome, saved.Failure?.Message);
			return;
		}

		DocumentRenameResult renamed = (
			await host.Coordinator.RenameAsync(
				new DocumentRenameRequest(snapshot.Identity, snapshot.OnDiskStamp, newPath),
				TestContext.CancellationToken
			)
		).StoreResult;

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.Outcome, renamed.Failure?.Message);
	}

	[TestMethod]
	public async Task ARedoOfASpanningTextEntry_SurvivesTheDocumentOpeningAgain()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		DocumentSnapshot opened = await host.OpenViewAsync();

		UndoHistory history = histories.GetOrCreateHistory(opened.DocumentUri);
		UndoHistory other = histories.UndoTracker.CreateHistory("other");

		_ = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat),
			TestContext.CancellationToken
		);

		using (histories.UndoTracker.BeginGroup("Rename"))
		{
			history.Record(
				histories.CreateTextEntry(history, description: "Rename here", beforeText: "initial", afterText: "edited")
			);

			other.Record(Entry("Rename there"));
		}

		host.Coordinator.DetachView(host.View);

		Assert.AreEqual(UndoOutcome.Applied, (await histories.UndoAsync(other, TestContext.CancellationToken)).Outcome);

		_ = await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: new FakeCoordinatorView(host, "second-view"),
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.IsTrue(history.CanRedo, "The text that the undo put back is the text the history expects, so no barrier ends it.");
		Assert.AreEqual(UndoOutcome.Applied, (await histories.RedoAsync(other, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("edited", await histories.PublishAndReadTextAsync(opened.DocumentUri, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task OneRecorderAtATime_HoldsTheRecordingOfADocumentAndTheNextInLineTakesItOver()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var uri = DocumentUri.FromLocalPath(host.DocumentPath);
		List<string> grants = [];

		DocumentRecordingLease first = histories.JoinRecording(uri, new FakePublishingView("recorder"), text => grants.Add($"first {text}"));
		DocumentRecordingLease second = histories.JoinRecording(uri, new FakePublishingView("recorder"), text => grants.Add($"second {text}"));
		DocumentRecordingLease third = histories.JoinRecording(uri, new FakePublishingView("recorder"), text => grants.Add($"third {text}"));

		Assert.AreSame(first.History, histories.GetOrCreateHistory(uri));
		Assert.AreSame(first.History, third.History);

		Assert.IsTrue(first.IsRecording);
		Assert.IsFalse(second.IsRecording);
		Assert.IsFalse(third.IsRecording);

		second.Release("left the line");

		Assert.IsEmpty(grants, "A recorder that waits gives nothing to anyone when it leaves.");
		Assert.IsTrue(first.IsRecording);

		first.Release("the text of the first");

		Assert.AreSequenceEqual(["third the text of the first"], grants);

		Assert.IsTrue(third.IsRecording);
		Assert.IsFalse(first.IsRecording);

		first.Release("again");

		Assert.HasCount(1, grants);

		third.Dispose();

		Assert.IsFalse(third.IsRecording);
	}

	[TestMethod]
	public async Task TheGrantOfTheRecording_RunsOnTheThreadThatReleasesTheLine()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var uri = DocumentUri.FromLocalPath(host.DocumentPath);
		int grantThread = -1;

		DocumentRecordingLease first = histories.JoinRecording(uri, new FakePublishingView("recorder"), _ => { });
		DocumentRecordingLease second = histories.JoinRecording(uri, new FakePublishingView("recorder"), _ => grantThread = Environment.CurrentManagedThreadId);

		int releaseThread = -1;

		var releasing = new Thread(() =>
		{
			releaseThread = Environment.CurrentManagedThreadId;
			first.Release("text");
		});

		releasing.Start();
		releasing.Join();

		Assert.AreEqual(releaseThread, grantThread);
		Assert.AreNotEqual(Environment.CurrentManagedThreadId, grantThread);
		Assert.IsTrue(second.IsRecording);
	}

	[TestMethod]
	public async Task TheGrantOfTheRecording_ThatThrows_IsReportedAndDoesNotEscapeTheRelease()
	{
		await using var host = new CoordinatorTestHost();

		List<Exception> faults = [];

		using var histories = new DocumentHistoryTracker(host.Coordinator, reportFault: faults.Add);

		var uri = DocumentUri.FromLocalPath(host.DocumentPath);
		InvalidOperationException failure = new("the recorder failed to start");

		DocumentRecordingLease first = histories.JoinRecording(uri, new FakePublishingView("recorder"), _ => { });
		DocumentRecordingLease second = histories.JoinRecording(uri, new FakePublishingView("recorder"), _ => throw failure);

		first.Release("text");

		Assert.AreSame(failure, Assert.ContainsSingle(faults));
		Assert.IsTrue(second.IsRecording, "The line moved on although the grant failed.");

		second.Dispose();
	}

	private sealed class HostTextChange(IUndoEntry inner, Func<FileForecast, FileForecast> foreseeUndo) : IUndoEntry, IForeseeableFileChange
	{
		public string Description => inner.Description;

		public ValueTask UndoAsync(CancellationToken cancellationToken) => inner.UndoAsync(cancellationToken);

		public ValueTask RedoAsync(CancellationToken cancellationToken) => inner.RedoAsync(cancellationToken);

		public FileForecast Foresee(FileForecast files, bool isRedo) => foreseeUndo(files);
	}
}
