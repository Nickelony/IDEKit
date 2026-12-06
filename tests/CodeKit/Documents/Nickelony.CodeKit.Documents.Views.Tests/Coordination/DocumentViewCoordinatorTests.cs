using System.Collections.Concurrent;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed partial class DocumentViewCoordinatorTests
{
	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	private static string[] ViewIdsOf(DocumentViewSynchronizationResult synchronization) => [.. synchronization.Issues.Select(issue => issue.ViewId)];

	[TestMethod]
	public async Task AsyncOperations_NullRequest_ThrowSynchronously()
	{
		await using var fixture = new CoordinatorTestHost();

		var operations = new (string Name, Action Invoke)[]
		{
			("RenameAsync", () => _ = fixture.Coordinator.RenameAsync(null!, TestContext.CancellationToken)),
			("SaveAsAsync", () => _ = fixture.Coordinator.SaveAsAsync(null!, TestContext.CancellationToken)),
			("DeleteAsync", () => _ = fixture.Coordinator.DeleteAsync(null!, TestContext.CancellationToken)),
			("RenameFolderAsync", () => _ = fixture.Coordinator.RenameFolderAsync(null!, TestContext.CancellationToken)),
			("DeleteFolderAsync", () => _ = fixture.Coordinator.DeleteFolderAsync(null!, TestContext.CancellationToken)),
			("CloseAsync", () => _ = fixture.Coordinator.CloseAsync(null!, TestContext.CancellationToken)),
			("SaveAsync", () => _ = fixture.Coordinator.SaveAsync(null!, TestContext.CancellationToken)),
			("ReloadAsync", () => _ = fixture.Coordinator.ReloadAsync(null!, TestContext.CancellationToken)),
			("ResolveExternalConflictAsync", () => _ = fixture.Coordinator.ResolveExternalConflictAsync(null!, TestContext.CancellationToken)),
		};

		// A null request is an argument error and must surface as an immediate exception instead of a
		// faulted task, matching the coordinator's synchronous members.
		foreach ((string name, Action invoke) in operations)
			Assert.ThrowsExactly<ArgumentNullException>(invoke, $"{name} must throw ArgumentNullException synchronously.");
	}

	[TestMethod]
	public async Task PathOperations_NullPath_ThrowAtTheCallBeforeAnyView()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot opened = await fixture.OpenViewAsync();

		var operations = new (string Name, Action Invoke)[]
		{
			("RenameAsync", () => _ = fixture.Coordinator.RenameAsync(new DocumentRenameRequest(opened.Identity, opened.OnDiskStamp, null!))),
			("SaveAsAsync", () => _ = fixture.Coordinator.SaveAsAsync(new DocumentSaveAsRequest(opened.Identity, opened.OnDiskStamp, null!))),
			("RenameFolderAsync (source)", () => _ = fixture.Coordinator.RenameFolderAsync(new DocumentFolderRenameRequest(null!, "destination"))),
			("RenameFolderAsync (destination)", () => _ = fixture.Coordinator.RenameFolderAsync(new DocumentFolderRenameRequest("source", null!))),
			("DeleteFolderAsync", () => _ = fixture.Coordinator.DeleteFolderAsync(new DocumentFolderDeleteRequest(null!))),
		};

		foreach ((string name, Action invoke) in operations)
			Assert.ThrowsExactly<ArgumentNullException>(invoke, name);
	}

	[TestMethod]
	public async Task StopAsync_ClosesRemainingViewsWhenAnEarlierViewThrowsOnClose()
	{
		await using var fixture = new CoordinatorTestHost();
		await fixture.OpenViewAsync();
		var secondView = new FakeCoordinatorView(fixture, "second-view");

		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			view: secondView,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
		fixture.View.ThrowOnClose = true;

		await fixture.Coordinator.StopAsync();

		// A throwing close must not prevent the remaining views from being released or fault the
		// memoized stop task for later callers.
		Assert.AreEqual(1, secondView.CloseCount);

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			fixture.Coordinator.OpenAsync(fixture.DocumentPath, s_openOptions, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task StopAsync_WithoutRegisteredViewsDoesNotInvokeTheDispatchDelegate()
	{
		// Releasing the views runs through the dispatch delegate, and with no registration there is
		// nothing to run: a dispatcher that cannot run anything must not fault the stop task.
		await using var fixture = new CoordinatorTestHost(throwingDispatch: true);

		await fixture.Coordinator.StopAsync();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			fixture.Coordinator.OpenAsync(fixture.DocumentPath, s_openOptions, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task StopAsync_ViewThatThrowsWhileUnsubscribingStillClosesEveryView()
	{
		await using var fixture = new CoordinatorTestHost();
		await fixture.OpenViewAsync();
		var secondView = new FakeCoordinatorView(fixture, "second-view");

		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			view: secondView,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
		fixture.View.ThrowOnUnsubscribe = true;

		await fixture.Coordinator.StopAsync();

		// The unsubscribe of one view failing must not fault the teardown or leave the remaining views
		// attached.
		Assert.AreEqual(1, fixture.View.CloseCount);
		Assert.AreEqual(1, secondView.CloseCount);
	}

	[TestMethod]
	public async Task StopAsync_IsIdempotentClosesViewsAndRejectsNewOperations()
	{
		await using var fixture = new CoordinatorTestHost();
		await fixture.OpenViewAsync();

		Task first = fixture.Coordinator.StopAsync();
		Task second = fixture.Coordinator.StopAsync();

		Assert.AreSame(first, second);
		await first;

		Assert.AreEqual(1, fixture.View.CloseCount);

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			fixture.Coordinator.OpenAsync(fixture.DocumentPath, s_openOptions, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task Documents_ExposesTrackedSnapshotsFromStore()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot snapshot = await fixture.OpenViewAsync();

		IReadOnlyList<DocumentSnapshot> snapshots = fixture.Coordinator.Documents.GetSnapshotsUnderFolder(fixture.FolderPath);

		Assert.HasCount(1, snapshots);
		Assert.AreEqual(snapshot.DocumentUri, snapshots[0].DocumentUri);
		Assert.AreEqual(snapshot.Version, snapshots[0].Version);
	}

	[TestMethod]
	public async Task Constructor_InheritsStorePathComparisonWhenNoOverrideIsSupplied()
	{
		await using var fixture = new CoordinatorTestHost(
			options: new DocumentStoreOptions
			{
				IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive },
			}
		);

		DocumentSnapshot first = await fixture.OpenViewAsync();
		string caseVariantPath = Path.Combine(fixture.FolderPath, "DOCUMENT.txt");

		var secondView = new FakeCoordinatorView(fixture, "second-view");

		DocumentViewCoordinatorOpenResult second = await fixture.Coordinator.OpenWithViewAsync(
			filePath: caseVariantPath,
			view: secondView,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, second.Outcome);
		Assert.AreNotEqual(first.DocumentUri.LocalPath, second.Snapshot!.DocumentUri.LocalPath);

		// A mutation of the first document must not refresh the case-variant view: the coordinator uses the
		// case-sensitive policy of the store instead of the operating-system default.
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(new(first.DocumentKey, first.DocumentUri, first.Version), "edited", first.FileFormat)
		);

		Assert.IsNotNull(replaced.StoreResult);
		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult.Outcome);
		Assert.AreEqual(1, fixture.View.RefreshCount);
		Assert.AreEqual(0, secondView.RefreshCount);
		Assert.AreEqual(second.Snapshot.DocumentUri, secondView.DocumentUri);
	}

	[TestMethod]
	public async Task ReplaceAndDiscard_WithACanceledToken_ReportCanceledBeforeTheStoreIsReached()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot snapshot = await fixture.OpenViewAsync();

		var identity = new DocumentRequestIdentity(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version);
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(identity, "edited", snapshot.FileFormat),
			cancellation.Token
		);

		DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discarded = await fixture.Coordinator.DiscardAsync(
			new DocumentDiscardRequest(identity),
			cancellation.Token
		);

		Assert.AreEqual(DocumentMutationOutcome.Canceled, replaced.StoreResult?.Outcome);
		Assert.AreEqual(snapshot.Version, replaced.StoreResult?.Snapshot?.Version);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, replaced.ViewSynchronization.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.Canceled, discarded.StoreResult.Outcome);
		Assert.AreEqual(snapshot.Version, discarded.StoreResult.Snapshot?.Version);
		Assert.IsFalse(discarded.StoreResult.Applied);
		Assert.IsTrue(fixture.Store.TryGetSnapshot(snapshot.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual(snapshot.Version, current?.Version);
		Assert.AreEqual(snapshot.Content, current?.Content);
	}

	[TestMethod]
	public async Task Rename_IdentitySynchronizationRekeysViewForLaterOperations()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot snapshot = await fixture.OpenViewAsync();
		string destinationPath = Path.Combine(fixture.FolderPath, "renamed.txt");

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await fixture.Coordinator.RenameAsync(
			new DocumentRenameRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.StoreResult.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, renamed.ViewSynchronization.Outcome);
		Assert.AreEqual(renamed.StoreResult.Snapshot!.DocumentUri, fixture.View.DocumentUri);

		// The view is now tracked under the destination id and its new version, so a later mutation
		// must still find it as a peer instead of leaving it attached to the old identity.
		int refreshBefore = fixture.View.RefreshCount;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(
				new(renamed.StoreResult.Snapshot.DocumentKey, renamed.StoreResult.Snapshot.DocumentUri, renamed.StoreResult.Snapshot.Version),
				"after rename",
				renamed.StoreResult.Snapshot.FileFormat
			)
		);

		Assert.IsNotNull(replaced.StoreResult);
		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult.Outcome);
		Assert.AreEqual(refreshBefore + 1, fixture.View.RefreshCount);
		Assert.AreEqual("after rename", fixture.View.Text);
	}

	[TestMethod]
	public async Task FolderRename_SucceedsAndRekeysSynchronizedView()
	{
		await using var fixture = new CoordinatorTestHost();
		DocumentSnapshot snapshot = await fixture.OpenViewAsync();
		using var destination = new TemporaryFolder();
		string destinationPath = Path.Combine(destination.Path, "moved");

		DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult> result = await fixture.Coordinator.RenameFolderAsync(
			new DocumentFolderRenameRequest(fixture.FolderPath, destinationPath),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, result.StoreResult?.Outcome);
		Assert.IsNotNull(result.StoreResult);
		Assert.HasCount(1, result.StoreResult.Snapshots);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, result.ViewSynchronization.Outcome);
		Assert.IsEmpty(result.ViewSynchronization.Issues);

		string movedDocumentPath = Path.Combine(destinationPath, "document.txt");

		Assert.AreEqual(Path.GetFullPath(movedDocumentPath), result.StoreResult!.Snapshots[0].DocumentUri.LocalPath);
		Assert.AreEqual(result.StoreResult!.Snapshots[0].DocumentUri, fixture.View.DocumentUri);
		Assert.IsTrue(File.Exists(movedDocumentPath));
		Assert.IsFalse(File.Exists(fixture.DocumentPath));

		// The view is tracked under the moved document's new identity, so a later mutation still
		// reaches it.
		int refreshBefore = fixture.View.RefreshCount;

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(
				new(
					result.StoreResult!.Snapshots[0].DocumentKey,
					result.StoreResult!.Snapshots[0].DocumentUri,
					result.StoreResult!.Snapshots[0].Version
				),

				"after move",
				result.StoreResult!.Snapshots[0].FileFormat
			)
		);

		Assert.IsNotNull(replaced.StoreResult);
		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult.Outcome);
		Assert.AreEqual(refreshBefore + 1, fixture.View.RefreshCount);
		Assert.AreEqual("after move", fixture.View.Text);
	}

	[TestMethod]
	public async Task StopAsync_WaitsForActiveOperationToFinish()
	{
		var fileSystem = new GatedDocumentFileSystem(new LocalDocumentFileSystem());
		await using var fixture = new CoordinatorTestHost(fileSystem);

		DocumentSnapshot snapshot = await fixture.OpenViewAsync();

		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> delete = fixture.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(new(snapshot.DocumentKey, snapshot.DocumentUri, snapshot.Version), snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.DeleteEntered.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

		// The delete holds the active-operation registration, so the stop must wait for it instead of
		// detaching views while the operation is still running.
		Task stop = fixture.Coordinator.StopAsync();
		Assert.IsFalse(stop.IsCompleted);

		fileSystem.ReleaseDelete();
		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> result = await delete;
		await stop;

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, result.StoreResult?.Outcome);
		Assert.AreEqual(1, fixture.View.CloseCount);
	}
}
