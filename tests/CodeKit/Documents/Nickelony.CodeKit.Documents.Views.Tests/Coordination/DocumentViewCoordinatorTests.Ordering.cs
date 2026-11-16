using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// Each test parks the dispatched action of one operation after its store call, runs a replacement to completion, and releases the action.
// The order is the same on every run, so the tests do not depend on the load of the machine.
public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task OpenWithView_ReplacementBetweenTheStoreOpenAndTheRegistration_OpensTheViewOnTheNewestText()
	{
		var dispatcher = new ParkingDispatcher();
		await using var fixture = new CoordinatorTestHost(customDispatch: dispatcher.Dispatch);

		DocumentSnapshot first = await fixture.OpenViewAsync();
		var second = new FakeCoordinatorView(fixture, "second-view");

		// The rejection check passes, and the registration waits.
		dispatcher.ParkAfter(1);

		Task<DocumentViewCoordinatorOpenResult> opening = fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, second);

		try
		{
			await TestPolling.UntilAsync(() => dispatcher.IsParked, TimeSpan.FromSeconds(10));

			DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
				new DocumentReplaceRequest(first.Identity, "newer", first.FileFormat)
			);

			Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
			Assert.AreEqual("newer", fixture.View.Text);
		}
		finally
		{
			dispatcher.ReleaseParked();
		}

		DocumentViewCoordinatorOpenResult opened = await opening;

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
		Assert.AreEqual("newer", second.Text);
		Assert.AreEqual("newer", opened.Snapshot?.Content);
	}

	[TestMethod]
	public async Task OpenWithView_ReleaseBetweenTheStoreOpenAndTheRegistration_RefusesTheAttachAndLeavesNothingBehind()
	{
		var dispatcher = new ParkingDispatcher();
		await using var fixture = new CoordinatorTestHost(customDispatch: dispatcher.Dispatch);

		DocumentSnapshot tracked = await OpenUnattachedAsync(fixture);

		// The rejection check passes and the store reports the document open, and the registration waits.
		dispatcher.ParkAfter(1);

		Task<DocumentViewCoordinatorOpenResult> opening = fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, fixture.View);

		try
		{
			await TestPolling.UntilAsync(() => dispatcher.IsParked, TimeSpan.FromSeconds(10));

			DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> released = await fixture.Coordinator.ReleaseAsync(
				new DocumentReleaseRequest(tracked.Identity)
			);

			Assert.AreEqual(DocumentReleaseOutcome.Released, released.StoreResult?.Outcome);
		}
		finally
		{
			dispatcher.ReleaseParked();
		}

		DocumentViewCoordinatorOpenResult refused = await opening;

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.OpenFailed, refused.Outcome);
		Assert.IsNull(refused.Snapshot);
		Assert.AreEqual(DocumentViewOperationFailureCodes.OpenFailed, refused.Failure?.Code);
		Assert.AreEqual(DocumentOpenOutcome.AlreadyOpen, refused.StoreResult?.Outcome);
		Assert.AreEqual(0, fixture.View.OpenCount);
		Assert.AreEqual(0, fixture.View.CloseCount);
		Assert.AreEqual(0, fixture.View.ApplySubscriberCount);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(fixture.View));
		Assert.IsEmpty(fixture.Coordinator.AttachedDocuments);
		Assert.IsFalse(fixture.Store.TryGetSnapshot(TestDocumentUris.Of(fixture.DocumentPath), out _));

		// Nothing the refused attach did holds the view back: it attaches to the document that the next open loads.
		DocumentSnapshot reopened = await fixture.OpenViewAsync();

		Assert.AreNotEqual(tracked.DocumentKey, reopened.DocumentKey);
		Assert.AreEqual(1, fixture.View.OpenCount);
		Assert.AreEqual(1, fixture.View.ApplySubscriberCount);
		Assert.AreSequenceEqual([fixture.View], fixture.Coordinator.GetAttachedViews(TestDocumentUris.Of(fixture.DocumentPath)));
	}

	[TestMethod]
	public async Task ReleaseAsync_RegistrationBeforeTheCheck_IsBlockedByTheNewView()
	{
		var dispatcher = new ParkingDispatcher();
		await using var fixture = new CoordinatorTestHost(customDispatch: dispatcher.Dispatch);

		DocumentSnapshot tracked = await OpenUnattachedAsync(fixture);

		// The release is requested and its dispatched check waits, so the attach registers first.
		dispatcher.ParkAfter(0);

		Task<DocumentViewCoordinatorDocumentResult<DocumentReleaseResult>> releasing = fixture.Coordinator.ReleaseAsync(
			new DocumentReleaseRequest(tracked.Identity)
		);

		DocumentViewCoordinatorOpenResult opened;

		try
		{
			await TestPolling.UntilAsync(() => dispatcher.IsParked, TimeSpan.FromSeconds(10));
			opened = await fixture.Coordinator.OpenWithViewAsync(fixture.DocumentPath, s_openOptions, fixture.View);
		}
		finally
		{
			dispatcher.ReleaseParked();
		}

		DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> blocked = await releasing;

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
		Assert.IsNull(blocked.StoreResult);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, blocked.ViewSynchronization.Outcome);
		Assert.AreSequenceEqual([fixture.View.ViewId], ViewIdsOf(blocked.ViewSynchronization));
		Assert.IsTrue(fixture.Store.TryGetSnapshot(TestDocumentUris.Of(fixture.DocumentPath), out _));
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(fixture.View));
	}

	[TestMethod]
	public async Task Discard_ReplacementBetweenTheStoreDiscardAndTheAcknowledgment_LeavesTheViewsOnTheNewerText()
	{
		var dispatcher = new ParkingDispatcher();
		await using var fixture = new CoordinatorTestHost(customDispatch: dispatcher.Dispatch);

		DocumentSnapshot opened = await fixture.OpenViewAsync();

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> edited = await fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "edited", opened.FileFormat)
		);

		Assert.AreEqual(DocumentMutationOutcome.Changed, edited.StoreResult?.Outcome);

		// The store restores the saved text, and the acknowledgment of that restore waits.
		dispatcher.ParkAfter(0);

		Task<DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>> discarding = fixture.Coordinator.DiscardAsync(
			new DocumentDiscardRequest(edited.StoreResult!.Snapshot!.Identity)
		);

		try
		{
			await TestPolling.UntilAsync(() => dispatcher.IsParked, TimeSpan.FromSeconds(10));

			DocumentSnapshot restored = SnapshotOf(fixture, fixture.DocumentPath);

			Assert.AreEqual("initial", restored.Content);

			DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
				new DocumentReplaceRequest(restored.Identity, "newer", restored.FileFormat)
			);

			Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
			Assert.AreEqual("newer", fixture.View.Text);
		}
		finally
		{
			dispatcher.ReleaseParked();
		}

		DocumentViewCoordinatorUnblockedResult<DocumentMutationResult> discarded = await discarding;

		Assert.AreEqual(DocumentMutationOutcome.Changed, discarded.StoreResult.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, discarded.ViewSynchronization.Outcome);
		Assert.AreEqual("newer", fixture.View.Text);
	}

	[TestMethod]
	public async Task Rename_ReplacementBetweenTheStoreRenameAndTheIdentityAcknowledgment_LeavesTheViewOnTheNewerText()
	{
		var dispatcher = new ParkingDispatcher();
		await using var fixture = new CoordinatorTestHost(customDispatch: dispatcher.Dispatch);

		DocumentSnapshot opened = await fixture.OpenViewAsync();
		string destinationPath = Path.Combine(fixture.DirectoryPath, "renamed.txt");

		// The store moves the document, and the acknowledgment of the new identity waits.
		dispatcher.ParkAfter(0);

		Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> renaming = fixture.Coordinator.RenameAsync(
			new DocumentRenameRequest(opened.Identity, opened.OnDiskStamp, destinationPath)
		);

		DocumentSnapshot moved;

		try
		{
			await TestPolling.UntilAsync(() => dispatcher.IsParked, TimeSpan.FromSeconds(10));

			// The view is still registered under the vacated id, so the replacement of the moved document finds no view to refresh.
			moved = SnapshotOf(fixture, destinationPath);

			DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await fixture.Coordinator.ReplaceAsync(
				new DocumentReplaceRequest(moved.Identity, "newer", moved.FileFormat)
			);

			Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
			Assert.AreEqual("initial", fixture.View.Text);
		}
		finally
		{
			dispatcher.ReleaseParked();
		}

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await renaming;

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.StoreResult.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, renamed.ViewSynchronization.Outcome);
		Assert.AreEqual(moved.DocumentUri, fixture.View.DocumentUri);
		Assert.AreEqual("newer", fixture.View.Text);
	}

	private static DocumentSnapshot SnapshotOf(CoordinatorTestHost fixture, string path)
	{
		return fixture.Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot)
			? snapshot
			: throw new InvalidOperationException($"{path} is not tracked.");
	}

	// Runs every dispatched action inline except one: after a number of actions it parks the next, which a test releases when it chooses.
	private sealed class ParkingDispatcher
	{
		private volatile Action? _parked;
		private TaskCompletionSource? _completion;
		private int _passThrough = -1;

		public bool IsParked => _parked is not null;

		/// <summary>Runs the next <paramref name="count"/> actions inline and parks the one after them.</summary>
		public void ParkAfter(int count) => _passThrough = count;

		public Task Dispatch(Action action)
		{
			if (_passThrough == 0)
			{
				_passThrough = -1;
				_completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				_parked = action;

				return _completion.Task;
			}

			if (_passThrough > 0)
				_passThrough--;

			action();
			return Task.CompletedTask;
		}

		/// <summary>
		/// Runs the parked action and completes the dispatch that waits on it; it does nothing when no action
		/// is parked.
		/// </summary>
		public void ReleaseParked()
		{
			if (_parked is not { } action)
				return;

			TaskCompletionSource completion = _completion!;

			_parked = null;
			action();
			completion.SetResult();
		}
	}
}
