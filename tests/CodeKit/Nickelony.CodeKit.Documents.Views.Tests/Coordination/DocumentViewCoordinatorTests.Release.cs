using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentViewCoordinatorTests
{
	// Opens the fixture document through the coordinator without attaching a view, as a workspace edit does for a document no view shows.
	private async Task<DocumentSnapshot> OpenUnattachedAsync(CoordinatorTestHost fixture)
	{
		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenAsync(
			fixture.DocumentPath,
			s_openOptions,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
		return opened.Snapshot!;
	}

	[TestMethod]
	public async Task ReleaseAsync_OfADocumentWithoutAView_StopsTrackingItAndRaisesNoChange()
	{
		await using var fixture = new CoordinatorTestHost();
		List<string> changes = RecordChanges(fixture.Coordinator);

		DocumentSnapshot opened = await OpenUnattachedAsync(fixture);

		DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> released = await fixture.Coordinator.ReleaseAsync(
			new DocumentReleaseRequest(opened.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReleaseOutcome.Released, released.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, released.ViewSynchronization.Outcome);
		Assert.IsFalse(fixture.Store.TryGetSnapshot(opened.DocumentUri, out _));
		Assert.IsEmpty(fixture.Coordinator.Documents.GetSnapshots());
		Assert.IsEmpty(changes);
	}

	[TestMethod]
	public async Task ReleaseAsync_WhileAViewIsAttached_IsBlockedNamingTheViewAndKeepsTheDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		var secondView = new FakeCoordinatorView(fixture, "second-view");

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, secondView);

		DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> blocked = await fixture.Coordinator.ReleaseAsync(
			new DocumentReleaseRequest(opened.Identity),
			TestContext.CancellationToken
		);

		Assert.IsNull(blocked.StoreResult);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, blocked.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual(["second-view", "test-view"], ViewIdsOf(blocked.ViewSynchronization));
		Assert.IsTrue(blocked.ViewSynchronization.Issues.All(issue => issue.Failure is null));
		Assert.IsTrue(blocked.ViewSynchronization.Issues.All(issue => issue.Kind == DocumentViewSynchronizationIssueKind.Attached));
		Assert.AreEqual(opened.DocumentKey, blocked.BlockedSnapshot?.DocumentKey);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(opened.DocumentUri, out _));
		Assert.HasCount(1, fixture.Coordinator.AttachedDocuments);
	}

	[TestMethod]
	public async Task ReleaseAsync_AfterTheLastViewDetached_ReleasesTheDocument()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await fixture.OpenViewAsync();

		fixture.Coordinator.DetachView(fixture.View);

		DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> released = await fixture.Coordinator.ReleaseAsync(
			new DocumentReleaseRequest(opened.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReleaseOutcome.Released, released.StoreResult?.Outcome);
		Assert.IsFalse(fixture.Store.TryGetSnapshot(opened.DocumentUri, out _));
	}

	[TestMethod]
	public async Task ReleaseAsync_OfAnUnattachedDocumentWithUnsavedChanges_ReportsUnsavedChangesUntilTheHostCommits()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await OpenUnattachedAsync(fixture);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat),
			TestContext.CancellationToken
		);

		DocumentSnapshot edited = replaced.StoreResult!.Snapshot!;

		DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> refused = await fixture.Coordinator.ReleaseAsync(
			new DocumentReleaseRequest(edited.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReleaseOutcome.UnsavedChanges, refused.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, refused.ViewSynchronization.Outcome);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(edited.DocumentUri, out _));

		DocumentViewCoordinatorDocumentResult<DocumentCommitResult> committed = await fixture.Coordinator.CommitAsync(
			new DocumentCommitRequest(edited.Identity, edited.OnDiskStamp),
			TestContext.CancellationToken
		);

		DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> released = await fixture.Coordinator.ReleaseAsync(
			new DocumentReleaseRequest(committed.StoreResult!.Snapshot!.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReleaseOutcome.Released, released.StoreResult?.Outcome);
		Assert.AreEqual("edited", await File.ReadAllTextAsync(fixture.DocumentPath, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task ReleaseAsync_WithTheIdentityOfAnEarlierInstance_ReportsTheStoreOutcomeEvenWhileAViewIsAttachedToTheNewOne()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot first = await OpenUnattachedAsync(fixture);

		await fixture.Coordinator.ReleaseAsync(new DocumentReleaseRequest(first.Identity), TestContext.CancellationToken);

		DocumentSnapshot second = await fixture.OpenViewAsync();

		DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> stale = await fixture.Coordinator.ReleaseAsync(
			new DocumentReleaseRequest(first.Identity),
			TestContext.CancellationToken
		);

		// Only a view of the requested instance blocks, so the earlier instance reports its own staleness.
		Assert.AreEqual(DocumentReleaseOutcome.StaleDocumentInstance, stale.StoreResult?.Outcome);
		Assert.AreEqual(second.DocumentKey, stale.StoreResult?.Snapshot?.DocumentKey);
	}

	[TestMethod]
	public async Task ReleaseAsync_WithACanceledToken_ReportsCanceledAndKeepsTheDocument()
	{
		await using var fixture = new CoordinatorTestHost();
		using var cancellation = new CancellationTokenSource();

		DocumentSnapshot opened = await OpenUnattachedAsync(fixture);

		await cancellation.CancelAsync();

		DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> canceled = await fixture.Coordinator.ReleaseAsync(
			new DocumentReleaseRequest(opened.Identity),
			cancellation.Token
		);

		Assert.AreEqual(DocumentReleaseOutcome.Canceled, canceled.StoreResult?.Outcome);
		Assert.AreEqual(opened.Version, canceled.StoreResult?.Snapshot?.Version);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, canceled.ViewSynchronization.Outcome);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(opened.DocumentUri, out _));
	}

	[TestMethod]
	public async Task ReleaseAsync_ReachesTheStoreAsAnActiveOperationFromTheDispatchedAction()
	{
		RecordingDocumentStore? recording = null;

		await using var fixture = new CoordinatorTestHost(pumpDispatch: true, wrapStore: store => recording = new RecordingDocumentStore(store));

		DocumentSnapshot opened = await OpenUnattachedAsync(fixture);

		int? releaseThreadId = null;
		InvalidOperationException? refusal = null;

		recording!.OnMember = member =>
		{
			if (member != nameof(IDocumentStore.Release))
				return;

			releaseThreadId = Environment.CurrentManagedThreadId;

			try
			{
				_ = fixture.Coordinator.StopAsync();
			}
			catch (InvalidOperationException exception)
			{
				refusal = exception;
			}
		};

		await fixture.Coordinator.ReleaseAsync(new DocumentReleaseRequest(opened.Identity), TestContext.CancellationToken);

		Assert.IsNotNull(refusal, "The release reached the store outside an active operation.");
		Assert.AreEqual(fixture.PumpThreadId, releaseThreadId);
	}

	[TestMethod]
	public async Task ReleaseAsync_AfterAStop_ThrowsObjectDisposed()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await OpenUnattachedAsync(fixture);

		await fixture.Coordinator.StopAsync();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			fixture.Coordinator.ReleaseAsync(new DocumentReleaseRequest(opened.Identity), TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task GetAttachedViews_ReturnsTheViewsOfAnySpellingOfThePathInTheOrderTheyAttached()
	{
		await using var fixture = new CoordinatorTestHost();
		var secondView = new FakeCoordinatorView(fixture, "second-view");

		await fixture.OpenViewAsync();
		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, secondView);

		string otherSpelling = Path.Combine(path1: fixture.DirectoryPath, path2: "sub", path3: "..", path4: "document.txt");

		Assert.AreSequenceEqual([fixture.View, secondView], fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(fixture.DocumentPath)));
		Assert.AreSequenceEqual([fixture.View, secondView], fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(otherSpelling)));
	}

	[TestMethod]
	public async Task GetAttachedViews_ForAnUntrackedOrMissingUri_ReturnsNothing()
	{
		await using var fixture = new CoordinatorTestHost();

		await fixture.OpenViewAsync();

		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(Path.Combine(fixture.DirectoryPath, "other.txt"))));
		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(null));
		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(TestDocumentUris.NonFile));
	}

	[TestMethod]
	public async Task GetAttachedViews_ForATrackedDocumentWithoutAView_ReturnsNothing()
	{
		await using var fixture = new CoordinatorTestHost();

		await OpenUnattachedAsync(fixture);

		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(fixture.DocumentPath)));
	}

	[TestMethod]
	public async Task GetAttachedViews_AfterADetachAndAfterAStop_DropsTheView()
	{
		await using var fixture = new CoordinatorTestHost();
		var secondView = new FakeCoordinatorView(fixture, "second-view");

		await fixture.OpenViewAsync();
		await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, secondView);

		fixture.Coordinator.DetachView(fixture.View);

		Assert.AreSequenceEqual([secondView], fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(fixture.DocumentPath)));

		await fixture.Coordinator.StopAsync();

		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(fixture.DocumentPath)));
	}

	[TestMethod]
	public async Task GetAttachedViews_FollowsARenameToTheNewPath()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await fixture.OpenViewAsync();

		string renamedPath = Path.Combine(fixture.DirectoryPath, "renamed.txt");

		await fixture.Coordinator.RenameAsync(new DocumentRenameRequest(opened.Identity, opened.OnDiskStamp, renamedPath));

		Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(fixture.DocumentPath)));
		Assert.AreSequenceEqual([fixture.View], fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(renamedPath)));
	}

	[TestMethod]
	public async Task IsViewAttached_ReportsTheViewsTheCoordinatorTracks()
	{
		await using var fixture = new CoordinatorTestHost();
		var stranger = new FakeCoordinatorView(fixture, "stranger");

		Assert.IsFalse(fixture.Coordinator.IsViewAttached(fixture.View));

		await fixture.OpenViewAsync();

		Assert.IsTrue(fixture.Coordinator.IsViewAttached(fixture.View));
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(stranger));

		fixture.Coordinator.DetachView(fixture.View);

		Assert.IsFalse(fixture.Coordinator.IsViewAttached(fixture.View));
	}

	[TestMethod]
	public async Task IsViewAttached_AfterAStop_ReportsFalse()
	{
		await using var fixture = new CoordinatorTestHost();

		await fixture.OpenViewAsync();
		await fixture.Coordinator.StopAsync();

		Assert.IsFalse(fixture.Coordinator.IsViewAttached(fixture.View));
	}

	[TestMethod]
	public async Task IsViewAttached_NullView_Throws()
	{
		await using var fixture = new CoordinatorTestHost();
		Assert.ThrowsExactly<ArgumentNullException>(() => fixture.Coordinator.IsViewAttached(null!));
	}
}
