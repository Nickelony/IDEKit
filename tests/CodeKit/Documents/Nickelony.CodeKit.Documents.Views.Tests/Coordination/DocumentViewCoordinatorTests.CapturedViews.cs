using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// An operation that captures its views before an awaited store call acts on them afterwards, so the host can detach a view,
// close it or show another document in it in between.
public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task RenameDirectory_AViewDetachedAndClosedAfterTheCapture_DoesNotStopTheRename()
	{
		ProbeTextView? view = null;
		CoordinatorTestHost? host = null;
		bool armed = false;

		Task Dispatch(Action action)
		{
			if (armed)
			{
				armed = false;

				// The user closes the tab before the queued action of the rename runs.
				host!.Coordinator.DetachView(view!);
				view!.CloseAsync().AsTask().GetAwaiter().GetResult();
			}

			action();
			return Task.CompletedTask;
		}

		host = new CoordinatorTestHost(customDispatch: Dispatch);
		await using CoordinatorTestHost fixture = host;
		view = new ProbeTextView("text-view");

		DocumentViewCoordinatorOpenResult opened = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);

		string destination = fixture.DirectoryPath + "-moved";
		armed = true;

		try
		{
			DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult> renamed = await fixture.Coordinator.RenameDirectoryAsync(
				new DocumentDirectoryRenameRequest(fixture.DirectoryPath, destination),
				TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.StoreResult?.Outcome);
			Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, renamed.ViewSynchronization.Outcome);
			Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));
		}
		finally
		{
			if (Directory.Exists(destination))
				Directory.Move(destination, fixture.DirectoryPath);
		}
	}

	[TestMethod]
	public async Task RenameDirectory_AViewShowingAnotherDocumentAfterTheCapture_KeepsShowingIt()
	{
		ProbeTextView? view = null;
		CoordinatorTestHost? host = null;
		int countdown = -1;
		string otherPath = string.Empty;

		Task Dispatch(Action action)
		{
			if (countdown >= 0 && countdown-- == 0)
			{
				// The host shows another document in the same view while the store moves the directory.
				host!.Coordinator.DetachView(view!);
				view!.CloseAsync().AsTask().GetAwaiter().GetResult();

				DocumentViewCoordinatorOpenResult moved = host
					.Coordinator.OpenWithViewAsync(filePath: otherPath, options: s_openOptions, view, cancellationToken: TestContext.CancellationToken)
					.GetAwaiter()
					.GetResult();

				Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, moved.Outcome);
			}

			action();
			return Task.CompletedTask;
		}

		host = new CoordinatorTestHost(customDispatch: Dispatch);
		await using CoordinatorTestHost fixture = host;
		view = new ProbeTextView("text-view");

		using var elsewhere = new TemporaryDirectory();
		otherPath = Path.Combine(elsewhere.Path, "other.txt");
		File.WriteAllText(otherPath, "the other document");

		DocumentOpenResult other = await fixture.Store.OpenAsync(otherPath, s_openOptions, TestContext.CancellationToken);

		await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			options: s_openOptions,
			view,
			cancellationToken: TestContext.CancellationToken
		);

		string destination = fixture.DirectoryPath + "-moved";

		// The first dispatched action of the rename enters the leases, and the second updates the views after the store call.
		countdown = 1;

		try
		{
			DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult> renamed = await fixture.Coordinator.RenameDirectoryAsync(
				new DocumentDirectoryRenameRequest(fixture.DirectoryPath, destination),
				TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.StoreResult?.Outcome);
			Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, renamed.ViewSynchronization.Outcome);
			Assert.AreEqual("the other document", view.Text);
			Assert.AreEqual(other.Snapshot!.DocumentUri, view.DocumentUri);
			Assert.AreSequenceEqual([view], fixture.Coordinator.GetAttachedViews(other.Snapshot.DocumentUri));
			Assert.IsEmpty(fixture.Coordinator.GetAttachedViews(renamed.StoreResult!.Snapshots[0].DocumentUri));
		}
		finally
		{
			if (Directory.Exists(destination))
				Directory.Move(destination, fixture.DirectoryPath);
		}
	}

	[TestMethod]
	public async Task Delete_WithTheIdentityFromBeforeARename_LeavesTheViewOfTheRenamedDocumentOpen()
	{
		CoordinatorTestHost? host = null;
		int countdown = -1;
		DocumentSnapshot? opened = null;
		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>? deleted = null;

		Task Dispatch(Action action)
		{
			if (countdown >= 0 && countdown-- == 0)
			{
				// The delete runs between the rename of the store and the acknowledgment of the views, so it still names the old URI.
				deleted = host!
					.Coordinator.DeleteAsync(new DocumentDeleteRequest(opened!.Identity, opened.OnDiskStamp), TestContext.CancellationToken)
					.GetAwaiter()
					.GetResult();
			}

			action();
			return Task.CompletedTask;
		}

		host = new CoordinatorTestHost(customDispatch: Dispatch);
		await using CoordinatorTestHost fixture = host;
		opened = await fixture.OpenViewAsync();

		string destination = Path.Combine(fixture.DirectoryPath, "renamed.txt");
		countdown = 0;

		DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await fixture.Coordinator.RenameAsync(
			new DocumentRenameRequest(opened.Identity, opened.OnDiskStamp, destination),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.StoreResult.Outcome);
		Assert.AreEqual(DocumentDeleteOutcome.DocumentNotFound, deleted?.StoreResult?.Outcome);
		Assert.IsTrue(File.Exists(destination));
		Assert.HasCount(1, fixture.Store.GetSnapshots());
		Assert.AreEqual(0, fixture.View.CloseCount, "The document still exists under its new URI, so its view stays open.");
		Assert.IsTrue(fixture.Coordinator.IsViewAttached(fixture.View));
		Assert.AreEqual(DocumentUri.FromLocalPath(destination), fixture.View.DocumentUri);
	}

	private sealed class ProbeTextView(string viewId) : DocumentTextViewBase(viewId, new FakeUiDispatcher(), null)
	{
		public string Text { get; private set; } = string.Empty;

		protected override bool IsReadOnly { get; set; }

		protected override string ReadText() => Text;

		protected override void ReplaceText(string text) => Text = text;
	}
}
