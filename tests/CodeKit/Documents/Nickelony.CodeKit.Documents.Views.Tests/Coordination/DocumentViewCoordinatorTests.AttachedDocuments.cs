using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task AttachedDocumentChanged_TwoViews_OpenTheDocumentOnceAndCloseItAfterTheLastDetach()
	{
		await using var fixture = new CoordinatorTestHost();
		List<string> changes = RecordChanges(fixture.Coordinator);
		var secondView = new FakeCoordinatorView(fixture, "second-view");

		await fixture.OpenViewAsync();
		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, secondView);

		Assert.AreSequenceEqual(["Opened document.txt"], changes);
		Assert.HasCount(1, fixture.Coordinator.AttachedDocuments);
		Assert.AreEqual(fixture.DocumentPath, fixture.Coordinator.AttachedDocuments[0].DocumentUri.LocalPath, ignoreCase: true);

		fixture.Coordinator.DetachView(fixture.View);
		Assert.AreSequenceEqual(["Opened document.txt"], changes);

		fixture.Coordinator.DetachView(secondView);

		Assert.AreSequenceEqual(["Opened document.txt", "Closed document.txt"], changes);
		Assert.IsEmpty(fixture.Coordinator.AttachedDocuments);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_RaisesTheChangesInOperationOrder()
	{
		await using var fixture = new CoordinatorTestHost();

		List<string> changes = RecordChanges(fixture.Coordinator);
		string renamedPath = Path.Combine(fixture.DirectoryPath, "renamed.txt");

		DocumentSnapshot opened = await fixture.OpenViewAsync();

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat)
		);

		Assert.IsNotNull(replaced.StoreResult);
		DocumentSnapshot edited = replaced.StoreResult.Snapshot!;

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await fixture.Coordinator.RenameAsync(
			new DocumentRenameRequest(edited.Identity, edited.OnDiskStamp, renamedPath)
		);

		DocumentSnapshot moved = renamed.StoreResult.Snapshot!;

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(moved.Identity, moved.OnDiskStamp)
		);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.StoreResult?.Outcome);

		Assert.AreSequenceEqual(
			["Opened document.txt", "ContentChanged document.txt: edited", "Renamed renamed.txt from document.txt: edited", "Closed renamed.txt"],
			changes
		);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AReplacementWithTheSameTextOrACommit_RaisesNothing()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "initial", opened.FileFormat)
		);

		Assert.IsNotNull(replaced.StoreResult);
		DocumentSnapshot current = replaced.StoreResult.Snapshot!;

		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> committed = await fixture.Coordinator.CommitAsync(
			new DocumentCommitRequest(current.Identity, current.OnDiskStamp)
		);

		Assert.IsNotNull(committed.StoreResult);
		Assert.IsEmpty(changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_ACommitOfEditedText_RaisesTheSaveAfterTheContentChange()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();

		List<AttachedDocumentChangedEventArgs> raised = [];
		fixture.Coordinator.AttachedDocumentChanged += (_, change) => raised.Add(change);

		DocumentSnapshot edited = await ReplaceAsync(fixture, opened, "edited");
		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> committed = await CommitAsync(fixture, edited);

		Assert.AreEqual(DocumentCommitOutcome.Committed, committed.StoreResult?.Outcome);
		Assert.AreSequenceEqual([AttachedDocumentChangeKind.ContentChanged, AttachedDocumentChangeKind.Saved], raised.Select(change => change.Kind));

		DocumentSnapshot saved = raised[1].Snapshot;

		Assert.IsFalse(saved.IsDirty);
		Assert.AreEqual("edited", saved.Content);
		Assert.AreEqual(saved.Version, saved.PersistedVersion);
		Assert.AreEqual("edited", File.ReadAllText(fixture.DocumentPath));
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_ACommitOfACleanDocument_RaisesNoSave()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		List<string> changes = RecordChanges(fixture.Coordinator);

		await CommitAsync(fixture, opened);

		Assert.IsEmpty(changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_ASecondCommitOfTheSameText_RaisesNoSecondSave()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentSnapshot edited = await ReplaceAsync(fixture, opened, "edited");
		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> first = await CommitAsync(fixture, edited);

		await CommitAsync(fixture, first.StoreResult?.Snapshot ?? throw new AssertFailedException("The commit returned no snapshot."));

		Assert.AreSequenceEqual(["ContentChanged document.txt: edited", "Saved document.txt"], changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_ACommitRefusedForAnExternalChange_RaisesNoSave()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		DocumentSnapshot edited = await ReplaceAsync(fixture, opened, "edited");

		File.WriteAllText(fixture.DocumentPath, "external");
		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> committed = await CommitAsync(fixture, edited);

		Assert.AreEqual(DocumentCommitOutcome.ExternalFileConflict, committed.StoreResult?.Outcome);
		Assert.IsEmpty(changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AConflictResolvedWithTheEditorText_RaisesTheSave()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		DocumentSnapshot edited = await ReplaceAsync(fixture, opened, "edited");

		File.WriteAllText(fixture.DocumentPath, "external");

		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> conflict = await fixture.Coordinator.ReloadAsync(
			new DocumentReloadRequest(edited.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, conflict.StoreResult?.Outcome);

		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult> resolved = await fixture.Coordinator.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(edited.Identity, ObservedStampOf(conflict), DocumentConflictResolutionMode.ResolveWithLogical),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithLogical, resolved.StoreResult?.Outcome);
		Assert.AreSequenceEqual(["Saved document.txt"], changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AConflictResolvedWithTheDiskText_RaisesNoSave()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		DocumentSnapshot edited = await ReplaceAsync(fixture, opened, "edited");

		File.WriteAllText(fixture.DocumentPath, "external");

		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> conflict = await fixture.Coordinator.ReloadAsync(
			new DocumentReloadRequest(edited.Identity),
			TestContext.CancellationToken
		);

		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult> resolved = await fixture.Coordinator.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(edited.Identity, ObservedStampOf(conflict), DocumentConflictResolutionMode.ResolveWithDisk),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, resolved.StoreResult?.Outcome);
		Assert.AreSequenceEqual(["ContentChanged document.txt: external"], changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_ACommitOfTwoViewsDocument_RaisesOneSave()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();
		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, new FakeCoordinatorView(fixture, "second-view"));

		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentSnapshot edited = await ReplaceAsync(fixture, opened, "edited");
		await CommitAsync(fixture, edited);

		Assert.AreSequenceEqual(["ContentChanged document.txt: edited", "Saved document.txt"], changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_ADirectoryRename_MovesTheAttachedDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		using var destination = new TemporaryDirectory();

		string destinationPath = Path.Combine(destination.Path, "moved");

		await fixture.OpenViewAsync();
		List<AttachedDocumentChangedEventArgs> changes = [];
		fixture.Coordinator.AttachedDocumentChanged += (_, change) => changes.Add(change);

		DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult> renamed = await fixture.Coordinator.RenameDirectoryAsync(
			new DocumentDirectoryRenameRequest(fixture.DirectoryPath, destinationPath)
		);

		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.StoreResult?.Outcome);
		Assert.HasCount(1, changes);
		Assert.AreEqual(AttachedDocumentChangeKind.Renamed, changes[0].Kind);
		Assert.AreEqual(fixture.DocumentPath, changes[0].OldDocumentUri?.LocalPath, ignoreCase: true);
		Assert.AreEqual(Path.Combine(destinationPath, "document.txt"), changes[0].Snapshot.DocumentUri.LocalPath, ignoreCase: true);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AStop_ClosesEveryAttachedDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		List<string> changes = RecordChanges(fixture.Coordinator);

		await fixture.OpenViewAsync();
		await fixture.Coordinator.StopAsync();

		Assert.AreSequenceEqual(["Opened document.txt", "Closed document.txt"], changes);
		Assert.IsEmpty(fixture.Coordinator.AttachedDocuments);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AnEditOfAPublishingView_RaisesEditedWithTheSnapshotOfTheStore()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new FakePublishingView("editor");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view);
		List<string> changes = RecordChanges(fixture.Coordinator);

		view.Type("typed, not yet published");
		view.Type("typed, not yet published, more");

		Assert.AreSequenceEqual(["Edited document.txt", "Edited document.txt"], changes);
		Assert.AreEqual("initial", fixture.Coordinator.AttachedDocuments.Single().Content);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AnEditOfADetachedOrStoppedView_RaisesNothing()
	{
		await using var fixture = new CoordinatorTestHost();
		var view = new FakePublishingView("editor");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, view);
		List<string> changes = RecordChanges(fixture.Coordinator);

		fixture.Coordinator.DetachView(view);
		changes.Clear();

		view.Type("typed after the detach");

		Assert.IsEmpty(changes);

		var second = new FakePublishingView("second");

		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, second);

		await fixture.Coordinator.StopAsync();
		changes.Clear();

		second.Type("typed after the stop");

		Assert.IsEmpty(changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AChangeAHandlerCauses_IsRaisedAfterTheHandlerReturns()
	{
		await using var fixture = new CoordinatorTestHost();
		List<string> changes = [];

		fixture.Coordinator.AttachedDocumentChanged += (_, change) =>
		{
			changes.Add($"enter {change.Kind}");

			// The detach closes the document, and the coordinator raises that close only after this handler returns.
			if (change.Kind == AttachedDocumentChangeKind.Opened)
				fixture.Coordinator.DetachView(fixture.View);

			changes.Add($"exit {change.Kind}");
		};

		await fixture.OpenViewAsync();

		Assert.AreSequenceEqual(["enter Opened", "exit Opened", "enter Closed", "exit Closed"], changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_IsRaisedOnTheDispatcherBeforeTheOperationCompletes()
	{
		await using var fixture = new CoordinatorTestHost(pumpDispatch: true);
		int? raisedThreadId = null;

		fixture.Coordinator.AttachedDocumentChanged += (_, _) => raisedThreadId = Environment.CurrentManagedThreadId;

		await fixture.OpenViewAsync();

		Assert.IsNotNull(raisedThreadId, "The open is raised before the attach completes.");
		Assert.AreEqual(fixture.PumpThreadId, raisedThreadId);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AnOpenWhoseHandlerThrows_StillReportsOpenedAndPostsTheFault()
	{
		await using var fixture = new CoordinatorTestHost();
		var fault = new InvalidOperationException("The handler failed.");

		fixture.Coordinator.AttachedDocumentChanged += (_, _) => throw fault;
		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, fixture.View);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
		Assert.AreSequenceEqual(["Opened document.txt"], changes);

		// The fault reaches the dispatcher out of band, where the posted action rethrows it for the toolkit.
		Assert.HasCount(1, fixture.Posted);
		Assert.AreSame(fault, Assert.ThrowsExactly<InvalidOperationException>(fixture.Posted[0]));
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AHandlerThatThrowsOnAPublication_LeavesTheViewSynchronized()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();

		fixture.Coordinator.AttachedDocumentChanged += (_, _) => throw new InvalidOperationException("The handler failed.");
		fixture.View.RaiseApply(new DocumentReplaceRequest(opened.Identity, "typed", opened.FileFormat));

		await TestPolling.UntilAsync(
			() =>
				fixture.Store.TryGetSnapshot(TestDocumentUris.Of(fixture.DocumentPath), out DocumentSnapshot? current) && current.Content == "typed",

			TimeSpan.FromSeconds(10)
		);

		DocumentViewCoordinatorPublicationResult published = await fixture.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(fixture.DocumentPath)
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AHandlerThatThrowsOnADetach_CostsTheNextHandlerNoChange()
	{
		await using var fixture = new CoordinatorTestHost();
		await fixture.OpenViewAsync();

		fixture.Coordinator.AttachedDocumentChanged += (_, _) => throw new InvalidOperationException("The handler failed.");
		List<string> changes = RecordChanges(fixture.Coordinator);

		fixture.Coordinator.DetachView(fixture.View);

		Assert.AreSequenceEqual(["Closed document.txt"], changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_AThrowDuringTheStop_CompletesTheStopAndRaisesEveryClose()
	{
		await using var fixture = new CoordinatorTestHost();
		string secondPath = Path.Combine(fixture.DirectoryPath, "second.txt");
		File.WriteAllText(secondPath, "second");

		await fixture.OpenViewAsync();
		await fixture.Coordinator.OpenWithViewAsync(secondPath, s_openOptions, new FakeCoordinatorView(fixture, "second-view"));

		int closes = 0;

		fixture.Coordinator.AttachedDocumentChanged += (_, change) =>
		{
			if (change.Kind == AttachedDocumentChangeKind.Closed && closes++ == 0)
				throw new InvalidOperationException("The close failed.");
		};

		List<string> changes = RecordChanges(fixture.Coordinator);

		await fixture.Coordinator.StopAsync();
		await fixture.Coordinator.DisposeAsync();

		Assert.AreSequenceEqual(["Closed document.txt", "Closed second.txt"], changes.Order(StringComparer.Ordinal));
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_ASaveAs_MovesTheDocument()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> saved = await fixture.Coordinator.SaveAsAsync(
			new DocumentSaveAsRequest(opened.Identity, opened.OnDiskStamp, Path.Combine(fixture.DirectoryPath, "copy.txt"))
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.StoreResult.Outcome);
		Assert.AreSequenceEqual(["Renamed copy.txt from document.txt: initial"], changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_ADiscard_ReportsTheRestoredText()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot opened = await fixture.OpenViewAsync();

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat)
		);

		Assert.IsNotNull(replaced.StoreResult);

		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discarded = await fixture.Coordinator.DiscardAsync(
			new DocumentDiscardRequest(replaced.StoreResult.Snapshot!.Identity)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, discarded.StoreResult.Outcome);
		Assert.AreSequenceEqual(["ContentChanged document.txt: initial"], changes);
	}

	[TestMethod]
	public async Task AttachedDocumentChanged_ADirectoryDelete_ClosesTheDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		await fixture.OpenViewAsync();
		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentViewCoordinatorDirectoryResult<DocumentDirectoryDeleteResult> deleted = await fixture.Coordinator.DeleteDirectoryAsync(
			new DocumentDirectoryDeleteRequest(fixture.DirectoryPath)
		);

		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, deleted.StoreResult?.Outcome);
		Assert.AreSequenceEqual(["Closed document.txt"], changes);
	}

	[TestMethod]
	public void AttachedDocumentChangedEventArgs_NamesTheOldIdForARenameOnly()
	{
		DocumentSnapshot snapshot = TestSnapshots.Create("doc", "text");

		Assert.ThrowsExactly<ArgumentException>(() =>
			new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.Renamed, snapshot, oldDocumentUri: null)
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.Opened, snapshot, TestDocumentUris.Of("old"))
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.Closed, null!, oldDocumentUri: null)
		);
	}

	private static FileStamp ObservedStampOf(DocumentViewCoordinatorDocumentResult<DocumentReloadResult> conflict) =>
		conflict.StoreResult?.ObservedOnDiskStamp ?? throw new AssertFailedException("The reload observed no on-disk stamp.");

	private static async Task<DocumentSnapshot> ReplaceAsync(CoordinatorTestHost fixture, DocumentSnapshot current, string text)
	{
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(current.Identity, text, current.FileFormat)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);

		DocumentSnapshot? snapshot = replaced.StoreResult?.Snapshot;
		Assert.IsNotNull(snapshot);

		return snapshot;
	}

	private static Task<DocumentViewCoordinatorDocumentResult<DocumentCommitResult>> CommitAsync(
		CoordinatorTestHost fixture,
		DocumentSnapshot current
	)
	{
		return fixture.Coordinator.CommitAsync(new DocumentCommitRequest(current.Identity, current.OnDiskStamp));
	}

	// Records each change as its kind and file name, with the old file name of a rename and the text of a change that carries new text.
	private static List<string> RecordChanges(IDocumentViewCoordinator coordinator)
	{
		List<string> changes = [];

		coordinator.AttachedDocumentChanged += (_, change) =>
		{
			string name = Path.GetFileName(change.Snapshot.DocumentUri.LocalPath)!;

			changes.Add(
				change.Kind switch
				{
					AttachedDocumentChangeKind.ContentChanged => $"{change.Kind} {name}: {change.Snapshot.Content}",

					AttachedDocumentChangeKind.Renamed =>
						$"{change.Kind} {name} from {Path.GetFileName(change.OldDocumentUri?.LocalPath)}: {change.Snapshot.Content}",

					_ => $"{change.Kind} {name}",
				}
			);
		};

		return changes;
	}
}
