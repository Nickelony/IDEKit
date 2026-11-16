using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentTextViewBaseTests
{
	[TestMethod]
	public async Task AnUntitledDocument_ShowsItsTextAndTracksTheDirtyStateWithoutAFile()
	{
		await using var host = new CoordinatorTestHost();
		var view = new TestTextView();

		int dirtyChanges = 0;

		view.DirtyChanged += (_, _) => dirtyChanges++;

		DocumentViewCoordinatorOpenResult created = await host.Coordinator.CreateUntitledWithViewAsync(
			initialText: "typed",
			options: s_openOptions,
			view,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, created.Outcome);
		Assert.AreEqual("typed", view.Text);
		Assert.AreEqual("untitled:Untitled-1", view.DocumentUri?.ToString());
		Assert.IsNull(view.DocumentUri?.LocalPath);
		Assert.AreEqual(created.Snapshot?.DocumentKey, view.DocumentKey);
		Assert.IsFalse(view.IsDirty);

		view.Type("typed more");

		Assert.IsTrue(view.IsDirty);
		Assert.AreEqual(1, dirtyChanges);

		DocumentViewCoordinatorPublicationResult published = await host.Coordinator.PublishPendingEditsAsync(
			view.DocumentUri!,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.AreEqual("typed more", published.Snapshot?.Content);
		Assert.IsFalse(view.HasPendingEdits);
		Assert.IsTrue(view.IsDirty);
	}

	[TestMethod]
	public async Task AnUntitledDocumentSavedAs_MovesTheViewToTheFileAndRaisesDocumentRenamedOnce()
	{
		await using var host = new CoordinatorTestHost();

		var view = new TestTextView();

		string path = Path.Combine(host.DirectoryPath, "saved.txt");
		int renamed = 0;

		view.DocumentRenamed += (_, _) => renamed++;

		DocumentSnapshot untitled = (
			await host.Coordinator.CreateUntitledWithViewAsync(
				initialText: "typed",
				options: s_openOptions,
				view,
				cancellationToken: TestContext.CancellationToken
			)
		).Snapshot!;

		// The host publishes what the user typed before it saves, so the file holds the text the user sees.
		view.Type("typed more");
		await host.Coordinator.PublishPendingEditsAsync(untitled.DocumentUri, TestContext.CancellationToken);

		DocumentSnapshot current = host.Store.TryGetSnapshot(untitled.DocumentUri, out DocumentSnapshot? tracked)
			? tracked
			: throw new AssertFailedException("The untitled document is not tracked.");

		DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> saved = await host.Coordinator.SaveAsAsync(
			new DocumentSaveAsRequest(current.Identity, current.OnDiskStamp, path),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.StoreResult.Outcome);
		Assert.AreEqual(1, renamed);
		Assert.AreEqual(path, view.DocumentUri?.LocalPath);
		Assert.AreEqual(untitled.DocumentKey, view.DocumentKey);
		Assert.AreEqual("typed more", view.Text);
		Assert.AreEqual("typed more", File.ReadAllText(path));
		Assert.IsFalse(view.HasPendingEdits);
		Assert.IsFalse(view.IsDirty);
	}

	[TestMethod]
	public void AcknowledgeIdentity_FromAnUntitledUriToAFileUri_AdoptsTheFileSnapshotAndRaisesDocumentRenamed()
	{
		var view = new TestTextView();

		string path = Path.Combine(Path.GetTempPath(), "view-tests", "saved.lua");
		DocumentSnapshot untitled = TestSnapshots.Create(DocumentUri.Untitled("Untitled-1"), "typed");
		int renamed = 0;

		view.DocumentRenamed += (_, _) => renamed++;
		view.Open(untitled);

		DocumentSnapshot file = TestSnapshots.Create(
			documentUri: DocumentUri.FromLocalPath(path),
			content: "typed",
			version: 1,
			documentKey: untitled.DocumentKey
		);

		DocumentViewIdentityResult acknowledged = view.AcknowledgeIdentity(
			new DocumentViewIdentityChange(untitled.DocumentKey, untitled.DocumentUri, file)
		);

		Assert.AreEqual(DocumentViewIdentityOutcome.Updated, acknowledged.Outcome);
		Assert.AreEqual(1, renamed);
		Assert.AreEqual(path, view.DocumentUri?.LocalPath);
		Assert.AreEqual(untitled.DocumentKey, view.DocumentKey);
	}
}
