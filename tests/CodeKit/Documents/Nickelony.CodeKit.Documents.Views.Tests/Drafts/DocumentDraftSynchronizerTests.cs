using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Autosave;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Drafts;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class DocumentDraftSynchronizerTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task AChange_ArmsOneTimerPerQuietPeriod_AndWritesTheDraftWhenItFires()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		var clock = new FakeUiDispatcher();

		DocumentSnapshot opened = await host.OpenViewAsync();

		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		await TypeAsync(host, opened, "first");
		await TypeAsync(host, Current(host), "second");

		Assert.AreEqual(1, clock.PendingCount);
		Assert.AreEqual(TimeSpan.FromSeconds(1), clock.RequestedDelays[^1]);
		Assert.IsEmpty((await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();

		Assert.AreEqual("second", draft.Content);
		Assert.AreEqual(opened.DocumentUri, draft.DocumentUri);
		Assert.AreEqual(opened.OnDiskStamp, draft.BaseStamp);
		Assert.AreEqual(0, clock.PendingCount);
	}

	[TestMethod]
	public async Task AfterAConflictedSave_TheDraftBaseStaysTheStampTheTextWasReadFrom()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);

		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, new FakeUiDispatcher());

		DocumentSnapshot opened = await host.OpenViewAsync();
		DocumentSnapshot typed = await TypeAsync(host, opened, "typed");

		File.WriteAllText(host.DocumentPath, "changed by another program");

		DocumentAutosaveResult saved = await autosaver.SaveAllAsync(TestContext.CancellationToken);

		await TypeAsync(host, Current(host), "typed more");
		await synchronizer.FlushAsync(TestContext.CancellationToken);

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();

		Assert.HasCount(1, saved.NotSaved);
		Assert.AreEqual("typed more", draft.Content);
		Assert.AreEqual(typed.OnDiskStamp, draft.BaseStamp);
		Assert.AreEqual(opened.OnDiskStamp, draft.BaseStamp);
	}

	[TestMethod]
	public async Task ATimerThatFires_WritesTheDraftWithoutAFlush()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		var clock = new FakeUiDispatcher();

		using var synchronizer = new DocumentDraftSynchronizer(
			coordinator: host.Coordinator,
			drafts,
			dispatcher: clock,
			options: new DocumentDraftSynchronizerOptions { WriteDelay = TimeSpan.FromMilliseconds(50) }
		);

		await TypeAsync(host, await host.OpenViewAsync(), "typed");

		clock.RunPending();

		await TestPolling.UntilAsync(() => Directory.EnumerateFiles(temp.Path, "*.draft.json").Any(), TestPolling.DefaultTimeout);

		Assert.AreEqual("typed", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
		Assert.AreEqual(TimeSpan.FromMilliseconds(50), clock.RequestedDelays[^1]);
	}

	[TestMethod]
	public async Task ASave_DeletesTheDraft()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, new FakeUiDispatcher());

		DocumentSnapshot typed = await TypeAsync(host, await host.OpenViewAsync(), "typed");

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saveResult = await host.Coordinator.SaveAsync(
			new DocumentSaveRequest(typed.Identity, typed.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, saveResult.StoreResult?.Outcome);

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		Assert.IsEmpty((await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
	}

	[TestMethod]
	public async Task ADocumentThatOpensClean_LeavesTheDraftOfAnEarlierRunForTheHost()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);

		// The earlier run typed into the file and ended without a save.
		DocumentSnapshot earlier = (await host.Coordinator.OpenAsync(host.DocumentPath, cancellationToken: TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot typed = await TypeAsync(host, earlier, "typed in the earlier run");

		await drafts.WriteAsync(typed, TestContext.CancellationToken);
		await host.Coordinator.DiscardAsync(new DocumentDiscardRequest(typed.Identity), TestContext.CancellationToken);

		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, new FakeUiDispatcher());

		await host.OpenViewAsync();
		await synchronizer.FlushAsync(TestContext.CancellationToken);

		Assert.AreEqual("typed in the earlier run", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task ClosingACleanView_LeavesTheDraftOfAnEarlierRunThatTheRestoreRefused()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);

		// The earlier run typed into the file, wrote a draft and ended; another program then changed the file.
		DocumentSnapshot earlier = (await host.Coordinator.OpenAsync(host.DocumentPath, cancellationToken: TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot typed = await TypeAsync(host, earlier, "typed in the earlier run");

		await drafts.WriteAsync(typed, TestContext.CancellationToken);

		await host.Coordinator.DiscardAsync(new DocumentDiscardRequest(typed.Identity), TestContext.CancellationToken);
		host.Store.Close(new DocumentCloseRequest(Current(host).Identity));

		File.WriteAllText(host.DocumentPath, "changed by another program");

		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();
		DocumentDraftRestoreResult restored = await new DocumentDraftRestorer(host.Coordinator).RestoreAsync(draft, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.FileChanged, restored.Outcome);

		// The host shows the file next to the draft, and the user closes that tab.
		await host.Coordinator.AttachViewAsync(restored.Snapshot!.DocumentUri, host.View, TestContext.CancellationToken);
		host.Coordinator.DetachView(host.View);

		clock.RunPending();

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.AreEqual("typed in the earlier run", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task RenamingACleanDocument_LeavesTheDraftOfAnEarlierRunThatTheRestoreRefused()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);

		// The earlier run typed into the file, wrote a draft and ended; another program then changed the file.
		DocumentSnapshot earlier = (await host.Coordinator.OpenAsync(host.DocumentPath, cancellationToken: TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot typed = await TypeAsync(host, earlier, "typed in the earlier run");

		await drafts.WriteAsync(typed, TestContext.CancellationToken);

		await host.Coordinator.DiscardAsync(new DocumentDiscardRequest(typed.Identity), TestContext.CancellationToken);
		host.Store.Close(new DocumentCloseRequest(Current(host).Identity));

		File.WriteAllText(host.DocumentPath, "changed by another program");

		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();
		DocumentDraftRestoreResult restored = await new DocumentDraftRestorer(host.Coordinator).RestoreAsync(draft, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.FileChanged, restored.Outcome);

		await host.Coordinator.AttachViewAsync(restored.Snapshot!.DocumentUri, host.View, TestContext.CancellationToken);

		// The user renames the clean document that shows the file next to the draft.
		DocumentSnapshot clean = Current(host);

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await host.Coordinator.RenameAsync(
			new DocumentRenameRequest(clean.Identity, clean.OnDiskStamp, Path.Combine(host.FolderPath, "renamed.txt")),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.StoreResult!.Outcome);

		clock.RunPending();

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.AreEqual("typed in the earlier run", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task RenamingACleanDocument_DeletesTheDraftThisRunWrote()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);

		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		DocumentSnapshot typed = await TypeAsync(host, await host.OpenViewAsync(), "typed");

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		// A save that no event announced leaves the draft, and the rename that follows removes it.
		DocumentSaveResult saved = await host.Store.SaveAsync(
			new DocumentSaveRequest(typed.Identity, typed.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, saved.Outcome);

		DocumentSnapshot clean = Current(host);

		await host.Coordinator.RenameAsync(
			new DocumentRenameRequest(clean.Identity, clean.OnDiskStamp, Path.Combine(host.FolderPath, "renamed.txt")),
			TestContext.CancellationToken
		);

		clock.RunPending();

		await TestPolling.UntilAsync(() => !Directory.EnumerateFiles(temp.Path, "*.draft.json").Any(), TestPolling.DefaultTimeout);
	}

	[TestMethod]
	public async Task ClosingACleanView_DeletesTheDraftThisRunWrote()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);

		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		DocumentSnapshot typed = await TypeAsync(host, await host.OpenViewAsync(), "typed");

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		// A save that no event announced leaves the draft, and the close that follows removes it.
		await host.Store.SaveAsync(new DocumentSaveRequest(typed.Identity, typed.OnDiskStamp), TestContext.CancellationToken);
		host.Coordinator.DetachView(host.View);

		clock.RunPending();

		await TestPolling.UntilAsync(() => !Directory.EnumerateFiles(temp.Path, "*.draft.json").Any(), TestPolling.DefaultTimeout);
	}

	[TestMethod]
	public async Task AnEditThatAViewHoldsBack_ArmsTheDraftWrite_AndTakingTheEditBackDeletesThatDraft()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);

		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(filePath: host.DocumentPath, view, options: null, cancellationToken: TestContext.CancellationToken);

		// The view publishes nothing until it is asked, so no event of the store announces the typing.
		view.Type("typed, not yet published");

		Assert.AreEqual(1, clock.PendingCount);
		Assert.AreEqual(TimeSpan.FromSeconds(1), clock.RequestedDelays[^1]);

		clock.RunPending();

		await TestPolling.UntilAsync(() => Directory.EnumerateFiles(temp.Path, "*.draft.json").Any(), TestPolling.DefaultTimeout);

		Assert.AreEqual("typed, not yet published", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);

		view.Type("initial");

		clock.RunPending();

		await TestPolling.UntilAsync(() => !Directory.EnumerateFiles(temp.Path, "*.draft.json").Any(), TestPolling.DefaultTimeout);
	}

	[TestMethod]
	public async Task AnEditThatAViewHoldsBackAndTakesBack_LeavesTheDraftOfAnEarlierRun()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);

		// The earlier run typed into the file and ended without a save.
		DocumentSnapshot earlier = (await host.Coordinator.OpenAsync(host.DocumentPath, cancellationToken: TestContext.CancellationToken)).Snapshot!;
		DocumentSnapshot typed = await TypeAsync(host, earlier, "typed in the earlier run");

		await drafts.WriteAsync(typed, TestContext.CancellationToken);

		await host.Coordinator.DiscardAsync(new DocumentDiscardRequest(typed.Identity), TestContext.CancellationToken);

		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(filePath: host.DocumentPath, view, options: null, cancellationToken: TestContext.CancellationToken);

		view.Type("typed now");
		view.Type("initial");

		clock.RunPending();

		await synchronizer.FlushAsync(TestContext.CancellationToken);
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.AreEqual("typed in the earlier run", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task Flush_WritesTheTextThatAViewHoldsBack()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, new FakeUiDispatcher());

		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(filePath: host.DocumentPath, view, options: null, cancellationToken: TestContext.CancellationToken);

		// The view has not published, so the store still holds the text of the file and no change was announced.
		view.Type("typed, not yet published");

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		Assert.AreEqual("typed, not yet published", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task AnUntitledDocument_KeepsADraftUnderItsUntitledUri()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, new FakeUiDispatcher());

		DocumentViewCoordinatorOpenResult created = await host.Coordinator.CreateUntitledWithViewAsync(
			initialText: "scratch",
			view: host.View,
			options: null,
			cancellationToken: TestContext.CancellationToken
		);

		await TypeAsync(host, created.Snapshot!, "scratch notes");
		await synchronizer.FlushAsync(TestContext.CancellationToken);

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();

		Assert.IsTrue(draft.IsUntitled);
		Assert.AreEqual("scratch notes", draft.Content);
	}

	[TestMethod]
	public async Task Dispose_StopsRecording_AndDeletesNothing()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		var clock = new FakeUiDispatcher();
		var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		DocumentSnapshot typed = await TypeAsync(host, await host.OpenViewAsync(), "kept");

		await synchronizer.FlushAsync(TestContext.CancellationToken);
		await TypeAsync(host, typed, "not recorded");

		synchronizer.Dispose();

		Assert.AreEqual(0, clock.PendingCount);
		Assert.AreEqual("kept", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task Flush_ACanceledToken_ThrowsAndPutsTheUnwrittenDraftBackToItsTimer()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		await TypeAsync(host, await host.OpenViewAsync(), "typed");

		Assert.AreEqual(1, clock.PendingCount);

		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => synchronizer.FlushAsync(cancellation.Token));

		// Nothing was written, and the timer that the flush took is back, so the typing does not wait for the next edit.
		Assert.IsEmpty((await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
		Assert.AreEqual(1, clock.PendingCount);

		clock.RunPending();

		await TestPolling.UntilAsync(() => Directory.EnumerateFiles(temp.Path, "*.draft.json").Any(), TestPolling.DefaultTimeout);

		Assert.AreEqual("typed", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task Flush_ACanceledTokenWithADeletePending_ThrowsKeepsTheDraftAndPutsTheDeleteBack()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		DocumentSnapshot typed = await TypeAsync(host, await host.OpenViewAsync(), "typed");

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		// A save arms the delete of the draft, which waits for its timer.
		await host.Coordinator.SaveAsync(new DocumentSaveRequest(typed.Identity, typed.OnDiskStamp), TestContext.CancellationToken);

		Assert.AreEqual(1, clock.PendingCount);

		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		// The token is canceled before the flush starts, so the sync stops before it looks at the document: the flush throws and the draft stays.
		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => synchronizer.FlushAsync(cancellation.Token));

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
		Assert.AreEqual(1, clock.PendingCount);

		clock.RunPending();

		await TestPolling.UntilAsync(() => !Directory.EnumerateFiles(temp.Path, "*.draft.json").Any(), TestPolling.DefaultTimeout);
	}

	[TestMethod]
	public async Task Flush_ATokenCanceledWhileTheViewsPublish_ThrowsKeepsTheDraftAndPutsTheDeleteBack()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(filePath: host.DocumentPath, view, options: null, cancellationToken: TestContext.CancellationToken);

		view.Type("typed");

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);

		// The save leaves the document clean and arms the delete of its draft.
		DocumentSnapshot typed = Current(host);

		await host.Coordinator.SaveAsync(new DocumentSaveRequest(typed.Identity, typed.OnDiskStamp), TestContext.CancellationToken);

		Assert.AreEqual(1, clock.PendingCount);

		// The caller cancels while the flush asks the view to publish, so the sync ends with a clean document and a pending delete.
		using var cancellation = new CancellationTokenSource();
		view.OnPublish = () => cancellation.Cancel();

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => synchronizer.FlushAsync(cancellation.Token));

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
		Assert.AreEqual(1, clock.PendingCount);

		view.OnPublish = null;
		clock.RunPending();

		await TestPolling.UntilAsync(() => !Directory.EnumerateFiles(temp.Path, "*.draft.json").Any(), TestPolling.DefaultTimeout);
	}

	[TestMethod]
	public async Task Flush_AChangeWhileTheFlushRuns_KeepsTheNewerEntryWhenTheFlushIsStopped()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(filePath: host.DocumentPath, view, options: null, cancellationToken: TestContext.CancellationToken);

		view.Type("first");

		Assert.AreEqual(1, clock.PendingCount);

		// The view cancels the caller's token and then types again while the flush asks it to publish, so the document arms itself anew
		// after the flush took its entry out and before the stopped flush puts that entry back.
		using var cancellation = new CancellationTokenSource();

		view.OnPublish = () =>
		{
			view.OnPublish = null;
			cancellation.Cancel();
			view.Type("second");
		};

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => synchronizer.FlushAsync(cancellation.Token));

		// The newer entry stays, and the entry of the stopped flush does not take its place or leave a second timer.
		Assert.AreEqual(1, clock.PendingCount);

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		Assert.AreEqual("second", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task Flush_AChangeWhileTheFlushWasStopped_KeepsTheNewerTimer()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);
		var clock = new FakeUiDispatcher();
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, clock);

		DocumentSnapshot typed = await TypeAsync(host, await host.OpenViewAsync(), "first");

		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => synchronizer.FlushAsync(cancellation.Token));
		await TypeAsync(host, typed, "second");

		// One timer per document, whichever of the two armed it last.
		Assert.AreEqual(1, clock.PendingCount);

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		Assert.AreEqual("second", (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single().Content);
	}

	[TestMethod]
	public async Task AFailedWrite_RaisesFailedWithTheWriteFailureCode()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		string blocker = temp.GetFilePath("drafts");
		File.WriteAllText(blocker, "a file, not a folder");

		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, new DocumentDraftStore(host.Coordinator.Documents, blocker), new FakeUiDispatcher());

		var failures = new List<DraftFailedEventArgs>();
		synchronizer.DraftFailed += (_, e) => failures.Add(e);

		await TypeAsync(host, await host.OpenViewAsync(), "typed");
		await synchronizer.FlushAsync(TestContext.CancellationToken);

		DraftFailedEventArgs failure = failures.Single();

		Assert.AreEqual(DocumentOperationFailureCodes.WriteFailed, failure.Failure.Code);
		Assert.AreEqual(TestDocumentUris.Of(host.DocumentPath), failure.DocumentUri);
	}

	private static DocumentSnapshot Current(CoordinatorTestHost host)
	{
		return host.Store.TryGetSnapshot(TestDocumentUris.Of(host.DocumentPath), out DocumentSnapshot? snapshot)
			? snapshot
			: throw new AssertFailedException("The document is not tracked.");
	}

	private async Task<DocumentSnapshot> TypeAsync(CoordinatorTestHost host, DocumentSnapshot snapshot, string text)
	{
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat),
			TestContext.CancellationToken
		);

		return replaced.StoreResult?.Snapshot ?? throw new AssertFailedException("The replacement did not reach the store.");
	}
}
