using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	// Records each change as its kind and the text of its URI, with the text of the old URI of a rename.
	private static List<string> RecordChangeUris(IDocumentViewCoordinator coordinator)
	{
		List<string> changes = [];

		coordinator.AttachedDocumentChanged += (_, change) =>
			changes.Add(
				change.Kind == AttachedDocumentChangeKind.Renamed
					? $"{change.Kind} {change.OldDocumentUri} to {change.Snapshot.DocumentUri}"
					: $"{change.Kind} {change.Snapshot.DocumentUri}"
			);

		return changes;
	}

	[TestMethod]
	public async Task CreateUntitledWithView_CreatesTheDocumentAndAttachesTheViewToIt()
	{
		await using var fixture = new CoordinatorTestHost();
		List<string> changes = RecordChangeUris(fixture.Coordinator);

		DocumentViewCoordinatorOpenResult created = await fixture.Coordinator.CreateUntitledWithViewAsync(
			initialText: "typed",
			options: s_openOptions,
			view: fixture.View,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, created.Outcome);
		Assert.IsNull(created.Failure);
		Assert.AreEqual(DocumentOpenOutcome.Opened, created.StoreResult?.Outcome);

		DocumentSnapshot snapshot = created.Snapshot!;

		Assert.AreEqual("untitled:Untitled-1", snapshot.DocumentUri.ToString());
		Assert.AreEqual("typed", snapshot.Content);
		Assert.IsFalse(snapshot.IsDirty);
		Assert.AreEqual(1, fixture.View.OpenCount);
		Assert.IsTrue(fixture.View.ReceivedSnapshotInDispatch);
		Assert.AreEqual("typed", fixture.View.Text);
		Assert.AreEqual(snapshot.DocumentKey, fixture.View.DocumentKey);
		Assert.AreEqual("untitled:Untitled-1", fixture.View.DocumentUri?.ToString());
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(fixture.View));
		Assert.AreSame(fixture.View, Assert.ContainsSingle(fixture.Coordinator.GetAttachedViews(snapshot.DocumentUri)));
		Assert.AreEqual(snapshot.DocumentKey, Assert.ContainsSingle(fixture.Coordinator.AttachedDocuments).DocumentKey);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(snapshot.DocumentUri, out _));
		Assert.AreSequenceEqual(["Opened untitled:Untitled-1"], changes);
	}

	[TestMethod]
	public async Task CreateUntitledWithView_AViewThatIsRegisteredOrInUse_CreatesNoDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		var sameId = new FakeCoordinatorView(fixture, "test-view");

		DocumentViewCoordinatorOpenResult first = await fixture.Coordinator.CreateUntitledWithViewAsync(
			initialText: "one",
			options: s_openOptions,
			view: fixture.View,
			cancellationToken: TestContext.CancellationToken
		);

		DocumentViewCoordinatorOpenResult again = await fixture.Coordinator.CreateUntitledWithViewAsync(
			initialText: "two",
			options: s_openOptions,
			view: fixture.View,
			cancellationToken: TestContext.CancellationToken
		);

		DocumentViewCoordinatorOpenResult inUse = await fixture.Coordinator.CreateUntitledWithViewAsync(
			initialText: "three",
			options: s_openOptions,
			view: sameId,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, first.Outcome);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, again.Outcome);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewInUse, inUse.Outcome);
		Assert.AreEqual(first.Snapshot?.DocumentKey, Assert.ContainsSingle(fixture.Store.GetSnapshots()).DocumentKey);
		Assert.AreEqual("one", fixture.View.Text);
	}

	[TestMethod]
	public async Task CreateUntitledWithView_ACanceledToken_ReportsCanceledAndCreatesNoDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		DocumentViewCoordinatorOpenResult created = await fixture.Coordinator.CreateUntitledWithViewAsync(
			initialText: "typed",
			options: s_openOptions,
			view: fixture.View,
			cancellationToken: cancellation.Token
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Canceled, created.Outcome);
		Assert.IsNull(created.Snapshot);
		Assert.IsEmpty(fixture.Store.GetSnapshots());
		Assert.AreEqual(0, fixture.View.OpenCount);
	}

	[TestMethod]
	public async Task CreateUntitledWithView_NullArguments_ThrowSynchronously()
	{
		await using var fixture = new CoordinatorTestHost();

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			fixture.Coordinator.CreateUntitledWithViewAsync(
				initialText: null!,
				options: s_openOptions,
				view: fixture.View,
				cancellationToken: TestContext.CancellationToken
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			fixture.Coordinator.CreateUntitledWithViewAsync(
				initialText: "typed",
				options: s_openOptions,
				view: null!,
				cancellationToken: TestContext.CancellationToken
			)
		);
	}

	[TestMethod]
	public async Task CreateUntitledWithView_AViewThatRefusesTheDocument_ReleasesTheNewDocumentAndFreesItsName()
	{
		await using var fixture = new CoordinatorTestHost();
		fixture.View.OpenOutcome = DocumentViewOpenOutcome.Unavailable;

		DocumentViewCoordinatorOpenResult created = await fixture.Coordinator.CreateUntitledWithViewAsync(
			initialText: "typed",
			options: s_openOptions,
			view: fixture.View,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewRejected, created.Outcome);
		Assert.AreEqual("untitled:Untitled-1", created.Snapshot?.DocumentUri.ToString());
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(fixture.View));
		Assert.IsEmpty(fixture.Store.GetSnapshots());

		fixture.View.OpenOutcome = DocumentViewOpenOutcome.Opened;

		DocumentViewCoordinatorOpenResult again = await fixture.Coordinator.CreateUntitledWithViewAsync(
			initialText: "typed",
			options: s_openOptions,
			view: fixture.View,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, again.Outcome);
		Assert.AreEqual("untitled:Untitled-1", again.Snapshot?.DocumentUri.ToString());
	}

	[TestMethod]
	public async Task Untitled_CommitReloadAndDelete_ReportNotOnDiskWithoutBlockingOrTouchingTheView()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentViewCoordinatorOpenResult created = await fixture.Coordinator.CreateUntitledWithViewAsync(
			initialText: "typed",
			options: s_openOptions,
			view: fixture.View,
			cancellationToken: TestContext.CancellationToken
		);

		DocumentSnapshot snapshot = created.Snapshot!;

		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> commit = await fixture.Coordinator.CommitAsync(
			new DocumentCommitRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> reload = await fixture.Coordinator.ReloadAsync(
			new DocumentReloadRequest(snapshot.Identity),
			TestContext.CancellationToken
		);

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> delete = await fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.NotOnDisk, commit.StoreResult?.Outcome);
		Assert.AreEqual(DocumentReloadOutcome.NotOnDisk, reload.StoreResult?.Outcome);
		Assert.AreEqual(DocumentDeleteOutcome.NotOnDisk, delete.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, commit.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, reload.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, delete.ViewSynchronization.Outcome);

		// The document stays attached and unchanged, and a refused delete closes no view.
		Assert.AreEqual(0, fixture.View.CloseCount);
		Assert.AreEqual(0, fixture.View.RefreshCount);
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(fixture.View));
		Assert.IsTrue(fixture.Store.TryGetSnapshot(snapshot.DocumentUri, out DocumentSnapshot? tracked));
		Assert.AreEqual(snapshot.Version, tracked.Version);
		Assert.AreEqual(snapshot.DocumentKey, Assert.ContainsSingle(fixture.Coordinator.AttachedDocuments).DocumentKey);
	}

	[TestMethod]
	[DataRow(true, false, DisplayName = "PendingEdits")]
	[DataRow(false, true, DisplayName = "Conflict")]
	public async Task Untitled_CommitReloadResolveAndDelete_ReportNotOnDiskWhileAViewHoldsPendingEditsOrAConflict(
		bool hasPendingEdits,
		bool hasConflict
	)
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot snapshot = (
			await fixture.Coordinator.CreateUntitledWithViewAsync(
				initialText: "typed",
				options: s_openOptions,
				view: fixture.View,
				cancellationToken: TestContext.CancellationToken
			)
		).Snapshot!;

		fixture.View.HasPendingEdits = hasPendingEdits;
		fixture.View.HasConflict = hasConflict;

		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> commit = await fixture.Coordinator.CommitAsync(
			new DocumentCommitRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> reload = await fixture.Coordinator.ReloadAsync(
			new DocumentReloadRequest(snapshot.Identity),
			TestContext.CancellationToken
		);

		DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult> resolution = await fixture.Coordinator.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(snapshot.Identity, snapshot.OnDiskStamp, DocumentConflictResolutionMode.ResolveWithDisk),
			TestContext.CancellationToken
		);

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> delete = await fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCommitOutcome.NotOnDisk, commit.StoreResult?.Outcome);
		Assert.AreEqual(DocumentReloadOutcome.NotOnDisk, reload.StoreResult?.Outcome);
		Assert.AreEqual(DocumentConflictResolutionOutcome.NotOnDisk, resolution.StoreResult?.Outcome);
		Assert.AreEqual(DocumentDeleteOutcome.NotOnDisk, delete.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, commit.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, reload.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, resolution.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, delete.ViewSynchronization.Outcome);

		// The views are left alone: no lease is entered and no refresh or close reaches the view.
		Assert.AreEqual(0, fixture.View.DeleteLeaseReleaseCount);
		Assert.AreEqual(0, fixture.View.RefreshCount);
		Assert.AreEqual(0, fixture.View.CloseCount);
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(fixture.View));
	}

	[TestMethod]
	public async Task Untitled_ReplaceAndDiscard_TrackTheDirtyStateAndRefreshTheView()
	{
		await using var fixture = new CoordinatorTestHost();
		List<string> changes = RecordChangeUris(fixture.Coordinator);

		DocumentSnapshot snapshot = (
			await fixture.Coordinator.CreateUntitledWithViewAsync(
				initialText: "typed",
				options: s_openOptions,
				view: fixture.View,
				cancellationToken: TestContext.CancellationToken
			)
		).Snapshot!;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, "edited", snapshot.FileFormat),
			TestContext.CancellationToken
		);

		DocumentSnapshot edited = replaced.StoreResult!.Snapshot!;

		Assert.IsTrue(edited.IsDirty);
		Assert.AreEqual("edited", fixture.View.Text);

		DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discarded = await fixture.Coordinator.DiscardAsync(
			new DocumentDiscardRequest(edited.Identity),
			TestContext.CancellationToken
		);

		Assert.IsFalse(discarded.StoreResult.Snapshot!.IsDirty);
		Assert.AreEqual("typed", fixture.View.Text);
		Assert.AreSequenceEqual(["Opened untitled:Untitled-1", "ContentChanged untitled:Untitled-1", "ContentChanged untitled:Untitled-1"], changes);
	}

	[TestMethod]
	public async Task Untitled_SaveAs_GivesTheDocumentAFileAndRenamesItForTheViewsAndTheAttachedChanges()
	{
		await using var fixture = new CoordinatorTestHost();

		List<string> changes = RecordChangeUris(fixture.Coordinator);
		string path = Path.Combine(fixture.DirectoryPath, "saved.txt");

		DocumentSnapshot snapshot = (
			await fixture.Coordinator.CreateUntitledWithViewAsync(
				initialText: "typed",
				options: s_openOptions,
				view: fixture.View,
				cancellationToken: TestContext.CancellationToken
			)
		).Snapshot!;

		DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> saved = await fixture.Coordinator.SaveAsAsync(
			new DocumentSaveAsRequest(snapshot.Identity, snapshot.OnDiskStamp, path),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.StoreResult.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, saved.ViewSynchronization.Outcome);

		DocumentSnapshot file = saved.StoreResult.Snapshot!;

		Assert.AreEqual(snapshot.DocumentKey, file.DocumentKey);
		Assert.AreEqual(path, file.DocumentUri.LocalPath);
		Assert.AreEqual(file.DocumentUri.ToString(), fixture.View.DocumentUri?.ToString());
		Assert.AreEqual(snapshot.DocumentKey, fixture.View.DocumentKey);
		Assert.AreEqual("typed", File.ReadAllText(path));
		Assert.IsFalse(fixture.Store.TryGetSnapshot(snapshot.DocumentUri, out _));
		Assert.AreSame(fixture.View, Assert.ContainsSingle(fixture.Coordinator.GetAttachedViews(file.DocumentUri)));
		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(snapshot.DocumentUri));
		Assert.AreSequenceEqual(["Opened untitled:Untitled-1", $"Renamed untitled:Untitled-1 to {file.DocumentUri}"], changes);

		// The document is a file document now: its commit writes the file and its delete removes it.
		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(file.Identity, file.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.StoreResult?.Outcome);
		Assert.IsFalse(File.Exists(path));
	}

	[TestMethod]
	public async Task Untitled_ClosingTheLastViewClosesTheAttachedDocument_AndTheHostReleasesACleanOne()
	{
		await using var fixture = new CoordinatorTestHost();
		List<string> changes = RecordChangeUris(fixture.Coordinator);

		DocumentSnapshot snapshot = (
			await fixture.Coordinator.CreateUntitledWithViewAsync(
				initialText: "typed",
				options: s_openOptions,
				view: fixture.View,
				cancellationToken: TestContext.CancellationToken
			)
		).Snapshot!;

		fixture.Coordinator.DetachView(fixture.View);

		DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> released = await fixture.Coordinator.ReleaseAsync(
			new DocumentReleaseRequest(snapshot.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReleaseOutcome.Released, released.StoreResult?.Outcome);
		Assert.IsEmpty(fixture.Store.GetSnapshots());
		Assert.AreSequenceEqual(["Opened untitled:Untitled-1", "Closed untitled:Untitled-1"], changes);
	}

	[TestMethod]
	public async Task AttachView_ASecondViewOfAnUntitledDocument_ShowsItAndFollowsItsSaveAs()
	{
		await using var fixture = new CoordinatorTestHost();
		var second = new FakeCoordinatorView(fixture, "second-view");

		string path = Path.Combine(fixture.DirectoryPath, "saved.txt");

		DocumentSnapshot snapshot = (
			await fixture.Coordinator.CreateUntitledWithViewAsync(
				initialText: "typed",
				options: s_openOptions,
				view: fixture.View,
				cancellationToken: TestContext.CancellationToken
			)
		).Snapshot!;

		DocumentViewCoordinatorOpenResult attached = await fixture.Coordinator.AttachViewAsync(
			snapshot.DocumentUri,
			second,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, attached.Outcome);
		Assert.AreEqual(snapshot.DocumentKey, attached.Snapshot?.DocumentKey);
		Assert.AreEqual("typed", second.Text);
		Assert.AreEqual(snapshot.DocumentKey, second.DocumentKey);
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(second));
		Assert.HasCount(2, fixture.Coordinator.GetAttachedViews(snapshot.DocumentUri));
		Assert.ContainsSingle(fixture.Coordinator.AttachedDocuments);

		DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> saved = await fixture.Coordinator.SaveAsAsync(
			new DocumentSaveAsRequest(snapshot.Identity, snapshot.OnDiskStamp, path),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, saved.ViewSynchronization.Outcome);
		Assert.AreEqual(path, second.DocumentUri?.LocalPath);
		Assert.AreEqual(path, fixture.View.DocumentUri?.LocalPath);
		Assert.HasCount(2, fixture.Coordinator.GetAttachedViews(saved.StoreResult.Snapshot!.DocumentUri));
	}

	[TestMethod]
	public async Task AttachView_AFileDocument_AttachesTheViewToTheTrackedDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		var second = new FakeCoordinatorView(fixture, "second-view");

		string path = Path.Combine(fixture.DirectoryPath, "existing.txt");

		await File.WriteAllTextAsync(path, "on disk", TestContext.CancellationToken);

		DocumentSnapshot snapshot = (
			await fixture.Coordinator.OpenWithViewAsync(
				filePath: path,
				options: s_openOptions,
				view: fixture.View,
				cancellationToken: TestContext.CancellationToken
			)
		).Snapshot!;

		DocumentViewCoordinatorOpenResult attached = await fixture.Coordinator.AttachViewAsync(
			snapshot.DocumentUri,
			second,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, attached.Outcome);
		Assert.AreEqual("on disk", second.Text);
		Assert.HasCount(2, fixture.Coordinator.GetAttachedViews(snapshot.DocumentUri));
	}

	[TestMethod]
	public async Task AttachView_AnUntrackedUri_ReportsNotFoundAndAttachesNothing()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentViewCoordinatorOpenResult attached = await fixture.Coordinator.AttachViewAsync(
			DocumentUri.Untitled("Untitled-7"),
			fixture.View,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.NotFound, attached.Outcome);
		Assert.IsNull(attached.Snapshot);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(fixture.View));
		Assert.AreEqual(0, fixture.View.OpenCount);
	}

	[TestMethod]
	public async Task AttachView_AViewThatIsRegisteredOrInUse_IsNotAttachedAgain()
	{
		await using var fixture = new CoordinatorTestHost();
		var sameId = new FakeCoordinatorView(fixture, "test-view");

		DocumentSnapshot snapshot = (
			await fixture.Coordinator.CreateUntitledWithViewAsync(
				initialText: "typed",
				options: s_openOptions,
				view: fixture.View,
				cancellationToken: TestContext.CancellationToken
			)
		).Snapshot!;

		DocumentViewCoordinatorOpenResult again = await fixture.Coordinator.AttachViewAsync(
			snapshot.DocumentUri,
			fixture.View,
			TestContext.CancellationToken
		);

		DocumentViewCoordinatorOpenResult inUse = await fixture.Coordinator.AttachViewAsync(
			snapshot.DocumentUri,
			sameId,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, again.Outcome);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.ViewInUse, inUse.Outcome);
		Assert.AreSame(fixture.View, Assert.ContainsSingle(fixture.Coordinator.GetAttachedViews(snapshot.DocumentUri)));
	}

	[TestMethod]
	public async Task AttachView_ACanceledToken_ReportsCanceled()
	{
		await using var fixture = new CoordinatorTestHost();
		using var cancellation = new CancellationTokenSource();

		DocumentSnapshot snapshot = (
			await fixture.Coordinator.CreateUntitledWithViewAsync(
				initialText: "typed",
				options: s_openOptions,
				view: fixture.View,
				cancellationToken: TestContext.CancellationToken
			)
		).Snapshot!;

		var second = new FakeCoordinatorView(fixture, "second-view");

		await cancellation.CancelAsync();

		DocumentViewCoordinatorOpenResult attached = await fixture.Coordinator.AttachViewAsync(snapshot.DocumentUri, second, cancellation.Token);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Canceled, attached.Outcome);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(second));
	}

	[TestMethod]
	public async Task AttachView_NullArguments_ThrowSynchronously()
	{
		await using var fixture = new CoordinatorTestHost();

		Assert.ThrowsExactly<ArgumentNullException>(() => fixture.Coordinator.AttachViewAsync(null!, fixture.View, TestContext.CancellationToken));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			fixture.Coordinator.AttachViewAsync(DocumentUri.Untitled("Untitled-1"), null!, TestContext.CancellationToken)
		);
	}
}
