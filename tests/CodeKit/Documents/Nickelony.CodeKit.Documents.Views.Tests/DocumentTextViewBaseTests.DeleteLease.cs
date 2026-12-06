using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentTextViewBaseTests
{
	[TestMethod]
	public void DeleteLease_Nested_SetsReadOnlyOnTheFirstAcquisition_AndRestoresItOnceOnTheLastRelease()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));

		Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Acquired, view.AcquireDeleteLease().Outcome);
		Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Acquired, view.AcquireDeleteLease().Outcome);
		Assert.IsTrue(view.ReadOnly);

		Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Released, view.ReleaseDeleteLease().Outcome);
		Assert.IsTrue(view.ReadOnly);

		Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Released, view.ReleaseDeleteLease().Outcome);
		Assert.IsFalse(view.ReadOnly);
		Assert.AreSequenceEqual([true, false], view.ReadOnlyWrites);
	}

	[TestMethod]
	public void DeleteLease_ReleasedWithNoneHeld_ReportsReleasedAndLeavesTheEditorAlone()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));

		Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Released, view.ReleaseDeleteLease().Outcome);
		Assert.IsEmpty(view.ReadOnlyWrites);

		view.AcquireDeleteLease();
		view.ReleaseDeleteLease();

		Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Released, view.ReleaseDeleteLease().Outcome);
		Assert.AreSequenceEqual([true, false], view.ReadOnlyWrites);
	}

	[TestMethod]
	public void DeleteLease_OfAClosedView_FailsAndLeavesTheEditorAlone()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));
		view.Close();

		DocumentViewDeleteLeaseResult acquired = view.AcquireDeleteLease();

		Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Failed, acquired.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.DeleteLeaseFailed, acquired.Failure?.Code);
		Assert.IsEmpty(view.ReadOnlyWrites);
	}

	[TestMethod]
	public void DeleteLease_AcquiredBeforeAClose_IsReleasedAfterIt()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));
		view.AcquireDeleteLease();
		view.Close();

		Assert.AreEqual(DocumentViewDeleteLeaseOutcome.Released, view.ReleaseDeleteLease().Outcome);
		Assert.IsFalse(view.ReadOnly);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task Delete_LeavesNoActionBetweenTheCheckAndTheLease_SoTypingBetweenActionsIsNeverLost(bool deletesTheDirectory)
	{
		using var directory = new TemporaryFolder();
		string folder = Path.Combine(directory.Path, "folder");
		Directory.CreateDirectory(folder);
		string path = Path.Combine(folder, "document.txt");
		File.WriteAllText(path, "initial");

		TestTextView? typist = null;
		int keystrokes = 0;

		// The dispatcher runs a keystroke between every two of its actions while the view is open, as a message loop does, and a read-only editor refuses it.
		var dispatcher = new ScriptedUiDispatcher(action =>
		{
			action();

			if (typist is { DocumentUri: not null } && typist.TypeUnlessReadOnly($"unsaved {keystrokes}"))
				keystrokes++;

			return Task.CompletedTask;
		});

		await using var store = new DocumentStore(new LocalDocumentFileSystem());
		await using var coordinator = new DocumentViewCoordinator(store, dispatcher);

		var view = new TestTextView();

		DocumentViewCoordinatorOpenResult opened = await coordinator.OpenWithViewAsync(
			filePath: path,
			view,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		DocumentSnapshot snapshot = opened.Snapshot!;

		typist = view;

		bool deleted = deletesTheDirectory
			? (await coordinator.DeleteFolderAsync(new DocumentFolderDeleteRequest(folder), TestContext.CancellationToken)).StoreResult?.Outcome
				== DocumentFolderDeleteOutcome.Deleted
			: (await coordinator.DeleteAsync(new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp), TestContext.CancellationToken))
				.StoreResult
				?.Outcome == DocumentDeleteOutcome.Deleted;

		typist = null;

		// The first action of the delete acquires the lease and checks the view together, so every keystroke after it is refused.
		Assert.IsTrue(deleted);
		Assert.AreEqual(0, keystrokes, "A keystroke landed after the check and before the lease, and the delete lost it.");
	}

	[TestMethod]
	public async Task Delete_OfADocumentWhoseViewTheHostDetachedAndClosedMeanwhile_LeasesAndChecksOnlyTheViewsStillAttached()
	{
		using var directory = new TemporaryFolder();
		string path = Path.Combine(directory.Path, "document.txt");
		File.WriteAllText(path, "initial");
		Action? beforeNextAction = null;

		var dispatcher = new ScriptedUiDispatcher(action =>
		{
			Action? hostWork = beforeNextAction;
			beforeNextAction = null;
			hostWork?.Invoke();
			action();

			return Task.CompletedTask;
		});

		await using var store = new DocumentStore(new LocalDocumentFileSystem());
		await using var coordinator = new DocumentViewCoordinator(store, dispatcher);

		var kept = new TestTextView("kept");
		var closed = new TestTextView("closed");

		DocumentSnapshot snapshot = (
			await coordinator.OpenWithViewAsync(filePath: path, view: kept, options: s_openOptions, cancellationToken: TestContext.CancellationToken)
		).Snapshot!;

		await coordinator.OpenWithViewAsync(filePath: path, view: closed, options: s_openOptions, cancellationToken: TestContext.CancellationToken);

		// The host closes a tab after the delete captured the views and before the action that leases them.
		beforeNextAction = () =>
		{
			coordinator.DetachView(closed);
			closed.Close();
		};

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.StoreResult?.Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, deleted.ViewSynchronization.Outcome);
		Assert.IsFalse(File.Exists(path));
		Assert.IsEmpty(closed.ReadOnlyWrites);
		Assert.AreSequenceEqual([true, false], kept.ReadOnlyWrites);
	}

	[TestMethod]
	public async Task Delete_BlockedByAViewWithPendingEdits_ReleasesTheLeasesItAcquired()
	{
		await using var host = new CoordinatorTestHost();

		var editing = new TestTextView("editing");
		var clean = new TestTextView("clean");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: editing,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: clean,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		editing.Type("unsaved");
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.DocumentPath), out DocumentSnapshot? snapshot));

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await host.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(snapshot.Identity, snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, deleted.ViewSynchronization.Outcome);
		Assert.AreEqual("editing", deleted.ViewSynchronization.Issues.Single().ViewId);
		Assert.IsTrue(File.Exists(host.DocumentPath));

		// The check runs once the leases are acquired, so the blocked delete rolls them back.
		Assert.AreSequenceEqual([true, false], clean.ReadOnlyWrites);
		Assert.IsFalse(clean.ReadOnly);
		Assert.IsFalse(editing.ReadOnly);
	}

	[TestMethod]
	public void DeleteLease_OfAnEditorThatWasAlreadyReadOnly_LeavesItReadOnlyAfterTheRelease()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));
		view.MakeReadOnly();

		view.AcquireDeleteLease();
		view.ReleaseDeleteLease();

		Assert.IsTrue(view.ReadOnly);
	}
}
