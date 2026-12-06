using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentTextViewBaseTests
{
	private const string ThreeLines = "one\ntwo\nthree\n";

	[TestMethod]
	public async Task ReloadingACleanDocumentWhoseFileIsGone_KeepsTheEditorTextAndASaveWritesTheFileAgain()
	{
		await using var host = new CoordinatorTestHost();
		var view = new TestTextView(publishDebounceDelay: TimeSpan.Zero);

		DocumentViewCoordinatorOpenResult opened = await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, s_openOptions);

		File.Delete(host.DocumentPath);

		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> reloaded = await host.Coordinator.ReloadAsync(
			new DocumentReloadRequest(opened.Snapshot!.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.FileMissing, reloaded.StoreResult?.Outcome);
		Assert.AreEqual("initial", reloaded.StoreResult!.Snapshot!.Content);
		Assert.IsFalse(reloaded.StoreResult.Snapshot.ExistsOnDisk);
		Assert.IsFalse(reloaded.StoreResult.Snapshot.IsDirty);
		Assert.AreEqual("initial", view.Text);
		Assert.IsFalse(view.IsDirty);

		// The text the editor kept is the user's, so typing and saving brings the file back.
		view.Type("initial, kept");

		Assert.IsTrue(host.Store.TryGetSnapshot(opened.Snapshot.DocumentUri, out DocumentSnapshot? typed));

		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saveResult = await host.Coordinator.SaveAsync(
			new DocumentSaveRequest(typed.Identity, typed.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveOutcome.Saved, saveResult.StoreResult?.Outcome);
		Assert.AreEqual("initial, kept", File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	[DataRow("one\ntwo\nTHREE!\n", "first\ntwo\nthree\n", "first\ntwo\nTHREE!\n")]
	[DataRow("ONE\ntwo\nthree\n", "one\ntwo\nthe third\n", "ONE\ntwo\nthe third\n")]
	public void AcknowledgeApply_OfAPublicationThatAChangeOfAnotherLineOvertook_ShowsBothChangesAndPublishesThem(
		string typed,
		string other,
		string merged
	)
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot(ThreeLines);
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);
		view.Type(typed);
		view.PublishPendingEdits();

		DocumentSnapshot current = Snapshot(other, version: 1, key: opened.DocumentKey);

		DocumentViewApplyResult acknowledged = view.AcknowledgeApply(Acknowledgment(published[0], DocumentMutationOutcome.StaleVersion, current));

		Assert.AreEqual(DocumentViewApplyOutcome.Applied, acknowledged.Outcome);
		Assert.IsFalse(view.HasConflict);
		Assert.AreEqual(merged, view.Text);
		Assert.AreEqual(other, view.SynchronizedText);
		Assert.HasCount(2, published);
		Assert.AreEqual(1, published[1].Identity.Version);
		Assert.AreEqual(merged, published[1].Content);
	}

	[TestMethod]
	public async Task TwoViews_TypingInDifferentLines_MergeBothEditsInTheStoreAndInBothViews()
	{
		await using var host = new CoordinatorTestHost();
		File.WriteAllText(host.DocumentPath, ThreeLines);

		var first = new TestTextView("first");
		var second = new TestTextView("second");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: first,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: second,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		first.Type("ONE\ntwo\nthree\n");
		second.Type("one\ntwo\nTHREE\n");

		DocumentViewCoordinatorPublicationResult published = await host.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(host.DocumentPath),
			TestContext.CancellationToken
		);

		const string merged = "ONE\ntwo\nTHREE\n";

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.AreEqual(merged, published.Snapshot?.Content);
		Assert.AreEqual(merged, first.Text);
		Assert.AreEqual(merged, second.Text);
		Assert.IsFalse(first.HasPendingEdits);
		Assert.IsFalse(second.HasPendingEdits);
		Assert.IsFalse(second.HasConflict);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task TwoViews_TypingAtTheSamePlace_ReportAConflict_AndEachResolutionLeavesOneTextEverywhere(bool keepsViewText)
	{
		const string firstText = "base\nline typed in first\n";
		const string secondText = "base\nline typed in second\n";

		await using var host = new CoordinatorTestHost();
		File.WriteAllText(host.DocumentPath, "base\n");

		var first = new TestTextView("first");
		var second = new TestTextView("second");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: first,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: second,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		int conflictChanges = 0;
		second.ConflictChanged += (_, _) => conflictChanges++;

		first.Type(firstText);
		second.Type(secondText);

		DocumentViewCoordinatorPublicationResult published = await host.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(host.DocumentPath),
			TestContext.CancellationToken
		);

		// The first publication reached the store, and the second view keeps its text instead of replacing it.
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, published.ViewSynchronization.Outcome);
		Assert.AreEqual("second", published.ViewSynchronization.Issues.Single().ViewId);
		Assert.IsTrue(second.HasConflict);
		Assert.AreEqual(1, conflictChanges);
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.DocumentPath), out DocumentSnapshot? current));
		Assert.AreEqual(firstText, current.Content);
		Assert.AreEqual(firstText, first.Text);
		Assert.AreEqual(secondText, second.Text);

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await host.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(current.Identity, current.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, deleted.ViewSynchronization.Outcome);

		if (keepsViewText)
			second.KeepViewText();
		else
			second.TakeStoreText();

		string expected = keepsViewText ? secondText : firstText;

		Assert.IsFalse(second.HasConflict);
		Assert.AreEqual(2, conflictChanges);
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.DocumentPath), out current));
		Assert.AreEqual(expected, current.Content);
		Assert.AreEqual(expected, first.Text);
		Assert.AreEqual(expected, second.Text);

		published = await host.Coordinator.PublishPendingEditsAsync(TestDocumentUris.Of(host.DocumentPath), TestContext.CancellationToken);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
	}

	[TestMethod]
	public async Task TakeStoreText_AfterTheStoreChangedAgain_ShowsTheNewestText()
	{
		const string newest = "base\nline typed in first\nmore\n";

		await using var host = new CoordinatorTestHost();
		File.WriteAllText(host.DocumentPath, "base\n");

		var first = new TestTextView("first");
		var second = new TestTextView("second");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: first,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: second,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		first.Type("base\nline typed in first\n");
		second.Type("base\nline typed in second\n");

		await host.Coordinator.PublishPendingEditsAsync(TestDocumentUris.Of(host.DocumentPath), TestContext.CancellationToken);

		Assert.IsTrue(second.HasConflict);

		// The conflicted view skips the refresh of this publication, so it still holds the text of the conflict.
		first.Type(newest);
		await host.Coordinator.PublishPendingEditsAsync(TestDocumentUris.Of(host.DocumentPath), TestContext.CancellationToken);
		second.TakeStoreText();

		Assert.IsFalse(second.HasConflict);
		Assert.IsFalse(second.HasPendingEdits);
		Assert.AreEqual(newest, second.Text);
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.DocumentPath), out DocumentSnapshot? current));
		Assert.AreEqual(newest, current.Content);
	}

	[TestMethod]
	public void AcknowledgeApply_OfAPublicationWhoseTextTheStoreAlreadyHolds_AdoptsItWithoutAConflict()
	{
		// The store took the publication, but its acknowledgment never reached the view, so the next publication is stale against the same text.
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("one\n");
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);
		view.Type("two\n");
		view.PublishPendingEdits();

		DocumentViewApplyResult acknowledged = view.AcknowledgeApply(
			Acknowledgment(published[0], DocumentMutationOutcome.StaleVersion, Snapshot("two\n", version: 1, key: opened.DocumentKey))
		);

		Assert.AreEqual(DocumentViewApplyOutcome.Applied, acknowledged.Outcome);
		Assert.IsFalse(view.HasConflict);
		Assert.IsFalse(view.HasPendingEdits);
		Assert.AreEqual("two\n", view.SynchronizedText);
		Assert.HasCount(1, published);
	}

	[TestMethod]
	public void AcknowledgeApply_WhenTheMergedTextCannotBeShown_FailsAndKeepsTheBase_SoTheNextPublicationMergesAgain()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot(ThreeLines);
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);
		view.Type("one\ntwo\nTHREE\n");
		view.PublishPendingEdits();
		view.ThrowOnReplace = true;

		DocumentViewApplyResult acknowledged = view.AcknowledgeApply(
			Acknowledgment(published[0], DocumentMutationOutcome.StaleVersion, Snapshot("ONE\ntwo\nthree\n", version: 1, key: opened.DocumentKey))
		);

		Assert.AreEqual(DocumentViewApplyOutcome.Failed, acknowledged.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewAcknowledgeFailed, acknowledged.Failure?.Code);
		Assert.IsFalse(view.HasConflict);
		Assert.AreEqual(ThreeLines, view.SynchronizedText);
		Assert.AreEqual("one\ntwo\nTHREE\n", view.Text);

		view.ThrowOnReplace = false;
		view.PublishPendingEdits();

		Assert.HasCount(2, published);
		Assert.AreEqual(opened.Version, published[1].Identity.Version);
	}

	[TestMethod]
	[DataRow(true, "V1\n2\nV3\n4\nS5\n")]
	[DataRow(false, "V1\n2\nS3\n4\nS5\n")]
	public void Resolution_TakesOneSideOfTheConflictingLines_AndKeepsEveryOtherChangeOfBothSides(bool keepsViewText, string expected)
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("1\n2\n3\n4\n5\n");
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);
		view.Type("V1\n2\nV3\n4\n5\n");
		view.PublishPendingEdits();
		DocumentSnapshot current = Snapshot("1\n2\nS3\n4\nS5\n", version: 1, key: opened.DocumentKey);
		view.AcknowledgeApply(Acknowledgment(published[0], DocumentMutationOutcome.StaleVersion, current));

		Assert.IsTrue(view.HasConflict);

		if (keepsViewText)
			view.KeepViewText();
		else
			view.TakeStoreText();

		Assert.IsFalse(view.HasConflict);
		Assert.AreEqual(expected, view.Text);
		Assert.HasCount(2, published);
		Assert.AreEqual(expected, published[1].Content);
		Assert.AreEqual(1, published[1].Identity.Version);
	}

	[TestMethod]
	[DataRow(DocumentTextViewConflictPolicy.KeepViewText, "V1\n2\nV3\n4\nS5\n")]
	[DataRow(DocumentTextViewConflictPolicy.TakeStoreText, "V1\n2\nS3\n4\nS5\n")]
	public void ConflictPolicy_ThatSettlesAConflict_TakesOneSideAtOnce_PublishesTheResult_AndNeverReportsAConflict(
		DocumentTextViewConflictPolicy policy,
		string expected
	)
	{
		var view = new TestTextView(conflictPolicy: policy);
		DocumentSnapshot opened = Snapshot("1\n2\n3\n4\n5\n");
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);

		int conflictChanges = 0;
		view.ConflictChanged += (_, _) => conflictChanges++;

		view.Type("V1\n2\nV3\n4\n5\n");
		view.PublishPendingEdits();

		DocumentSnapshot current = Snapshot("1\n2\nS3\n4\nS5\n", version: 1, key: opened.DocumentKey);
		DocumentViewApplyResult acknowledged = view.AcknowledgeApply(Acknowledgment(published[0], DocumentMutationOutcome.StaleVersion, current));

		// The view settles the region itself, as a clean merge shows its text and publishes it, so the host never sees a conflict.
		Assert.AreEqual(DocumentViewApplyOutcome.Applied, acknowledged.Outcome);
		Assert.IsFalse(view.HasConflict);
		Assert.AreEqual(0, conflictChanges);
		Assert.AreEqual(expected, view.Text);
		Assert.AreEqual(current.Content, view.SynchronizedText);
		Assert.HasCount(2, published);
		Assert.AreEqual(expected, published[1].Content);
		Assert.AreEqual(1, published[1].Identity.Version);
	}

	[TestMethod]
	public void ConflictPolicy_Raise_IsTheDefaultAndKeepsTheConflictForTheHost()
	{
		Assert.AreEqual(DocumentTextViewConflictPolicy.Raise, DocumentTextViewOptions.Default.ConflictPolicy);
		Assert.IsNull(DocumentTextViewOptions.Default.PublishDebounceDelay);

		var view = new TestTextView(conflictPolicy: DocumentTextViewConflictPolicy.Raise);
		DocumentSnapshot opened = Snapshot("1\n2\n3\n4\n5\n");
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);
		view.Type("V1\n2\nV3\n4\n5\n");
		view.PublishPendingEdits();
		DocumentSnapshot current = Snapshot("1\n2\nS3\n4\nS5\n", version: 1, key: opened.DocumentKey);
		view.AcknowledgeApply(Acknowledgment(published[0], DocumentMutationOutcome.StaleVersion, current));

		Assert.IsTrue(view.HasConflict);
		Assert.HasCount(1, published);
	}

	[TestMethod]
	public void Options_AreSelfValidating()
	{
		var negative = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new DocumentTextViewOptions { PublishDebounceDelay = TimeSpan.FromMilliseconds(-1) }
		);

		var undefined = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new DocumentTextViewOptions { ConflictPolicy = (DocumentTextViewConflictPolicy)99 }
		);

		// Each validator names the property that the caller assigned.
		Assert.AreEqual(nameof(DocumentTextViewOptions.PublishDebounceDelay), negative.ParamName);
		Assert.AreEqual(nameof(DocumentTextViewOptions.ConflictPolicy), undefined.ParamName);

		Assert.AreEqual(TimeSpan.Zero, new DocumentTextViewOptions { PublishDebounceDelay = TimeSpan.Zero }.PublishDebounceDelay);
	}

	[TestMethod]
	public void Constructor_NullOptions_IsAnArgumentError()
	{
		var noOptions = Assert.ThrowsExactly<ArgumentNullException>(() => new OptionsTextView(options: null!));
		var noViewId = Assert.ThrowsExactly<ArgumentNullException>(() =>
			new OptionsTextView(viewId: null!, options: DocumentTextViewOptions.Default)
		);

		Assert.AreEqual("options", noOptions.ParamName);
		Assert.AreEqual("viewId", noViewId.ParamName);
	}

	[TestMethod]
	[DataRow(DocumentTextViewConflictPolicy.KeepViewText, "base\nline typed in second\n")]
	[DataRow(DocumentTextViewConflictPolicy.TakeStoreText, "base\nline typed in first\n")]
	public async Task TwoViews_TypingAtTheSamePlace_WithAConflictPolicy_ConvergeWithoutAConflict(
		DocumentTextViewConflictPolicy policy,
		string expected
	)
	{
		await using var host = new CoordinatorTestHost();
		File.WriteAllText(host.DocumentPath, "base\n");

		var first = new TestTextView("first");
		var second = new TestTextView("second", conflictPolicy: policy);

		await host.Coordinator.OpenWithViewAsync(host.DocumentPath, first, s_openOptions, TestContext.CancellationToken);
		await host.Coordinator.OpenWithViewAsync(host.DocumentPath, second, s_openOptions, TestContext.CancellationToken);

		first.Type("base\nline typed in first\n");
		second.Type("base\nline typed in second\n");

		await host.Coordinator.PublishPendingEditsAsync(TestDocumentUris.Of(host.DocumentPath), TestContext.CancellationToken);

		Assert.IsFalse(second.HasConflict);
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.DocumentPath), out DocumentSnapshot? current));
		Assert.AreEqual(expected, current.Content);
		Assert.AreEqual(expected, first.Text);
		Assert.AreEqual(expected, second.Text);
	}

	[TestMethod]
	[DataRow(IdentityChange.Rename, false)]
	[DataRow(IdentityChange.Rename, true)]
	[DataRow(IdentityChange.SaveAs, false)]
	[DataRow(IdentityChange.SaveAs, true)]
	[DataRow(IdentityChange.FolderRename, false)]
	[DataRow(IdentityChange.FolderRename, true)]
	public async Task IdentityChange_OfAViewWithPendingEdits_MergesTheChangeAnotherViewPublished_OrReportsAConflict(
		IdentityChange kind,
		bool conflicts
	)
	{
		await using var host = new CoordinatorTestHost();
		File.WriteAllText(host.DocumentPath, ThreeLines);

		var first = new TestTextView("first");
		var second = new TestTextView("second");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: first,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: second,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		// The second view publishes, and the refresh skips the first view because it holds pending edits.
		first.Type("ONE\ntwo\nthree\n");
		second.Type(conflicts ? "One\ntwo\nthree\n" : "one\ntwo\nTHREE\n");

		second.PublishPendingEdits();

		using var destination = new TemporaryFolder();
		string newPath = await ChangeIdentityAsync(host, kind, destination.Path);

		Assert.AreEqual(newPath, first.DocumentUri?.LocalPath);
		Assert.AreEqual(conflicts, first.HasConflict);

		DocumentViewCoordinatorPublicationResult published = await host.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(newPath),
			TestContext.CancellationToken
		);

		if (conflicts)
		{
			Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, published.ViewSynchronization.Outcome);
			Assert.AreEqual("ONE\ntwo\nthree\n", first.Text);

			first.KeepViewText();
		}
		else
		{
			Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		}

		string expected = conflicts ? "ONE\ntwo\nthree\n" : "ONE\ntwo\nTHREE\n";

		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(newPath), out DocumentSnapshot? current));
		Assert.AreEqual(expected, current.Content);
		Assert.AreEqual(expected, first.Text);
		Assert.AreEqual(expected, second.Text);
	}

	[TestMethod]
	public async Task IdentityChange_DuringAnOpenConflict_KeepsTheConflict_AndItsResolutionKeepsTheLaterChangeOfTheOtherView()
	{
		await using var host = new CoordinatorTestHost();
		File.WriteAllText(host.DocumentPath, "1\n2\n3\n4\n5\n");

		var other = new TestTextView("other");
		var conflicted = new TestTextView("conflicted");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: other,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: conflicted,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		other.Type("1\nB\n3\n4\n5\n");
		conflicted.Type("1\nA\n3\n4\n5\n");

		other.PublishPendingEdits();
		conflicted.PublishPendingEdits();

		Assert.IsTrue(conflicted.HasConflict);

		other.Type("1\nB\n3\n4\nB5\n");
		other.PublishPendingEdits();
		using var destination = new TemporaryFolder();
		string newPath = await ChangeIdentityAsync(host, IdentityChange.Rename, destination.Path);

		Assert.IsTrue(conflicted.HasConflict);
		Assert.AreEqual(newPath, conflicted.DocumentUri?.LocalPath);

		conflicted.KeepViewText();

		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(newPath), out DocumentSnapshot? current));
		Assert.AreEqual("1\nA\n3\n4\nB5\n", current.Content);
		Assert.AreEqual(current.Content, conflicted.Text);
		Assert.AreEqual(current.Content, other.Text);
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task ConflictChanged_WhoseHandlerResolvesInlineOrPosted_LeavesNoViewBlocked(bool resolvesInline)
	{
		await using var host = new CoordinatorTestHost();
		File.WriteAllText(host.DocumentPath, "base\n");

		var first = new TestTextView("first");
		var second = new TestTextView("second");

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: first,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		await host.Coordinator.OpenWithViewAsync(
			filePath: host.DocumentPath,
			view: second,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		Queue<Action> posted = new();

		second.ConflictChanged += (_, _) =>
		{
			if (!second.HasConflict)
				return;

			if (resolvesInline)
				second.KeepViewText();
			else
				posted.Enqueue(second.KeepViewText);
		};

		first.Type("base\nfirst\n");
		second.Type("base\nsecond\n");

		DocumentViewCoordinatorPublicationResult published = await host.Coordinator.PublishPendingEditsAsync(
			TestDocumentUris.Of(host.DocumentPath),
			TestContext.CancellationToken
		);

		if (!resolvesInline)
		{
			// A conflict blocks by its state, so its issue carries no failure.
			Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, published.ViewSynchronization.Outcome);
			Assert.IsNull(published.ViewSynchronization.Issues.Single().Failure);

			while (posted.TryDequeue(out Action? resolve))
				resolve();
		}

		published = await host.Coordinator.PublishPendingEditsAsync(TestDocumentUris.Of(host.DocumentPath), TestContext.CancellationToken);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.AreEqual("base\nsecond\n", published.Snapshot?.Content);
		Assert.AreEqual("base\nsecond\n", first.Text);

		DocumentViewCoordinatorDocumentResult<DocumentDeleteResult> deleted = await host.Coordinator.DeleteAsync(
			new DocumentDeleteRequest(published.Snapshot!.Identity, published.Snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDeleteOutcome.Deleted, deleted.StoreResult?.Outcome);
	}

	// The identity changes that hand the views a snapshot: each returns the new path of the document.
	public enum IdentityChange
	{
		Rename,
		SaveAs,
		FolderRename,
	}

	private async Task<string> ChangeIdentityAsync(CoordinatorTestHost host, IdentityChange kind, string destinationDirectory)
	{
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.DocumentPath), out DocumentSnapshot? current));

		switch (kind)
		{
			case IdentityChange.Rename:
			{
				string newPath = Path.Combine(host.FolderPath, "renamed.txt");

				DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await host.Coordinator.RenameAsync(
					new DocumentRenameRequest(current.Identity, current.OnDiskStamp, newPath),
					TestContext.CancellationToken
				);

				Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.StoreResult.Outcome);
				return renamed.StoreResult.Snapshot!.DocumentUri.LocalPath!;
			}

			case IdentityChange.SaveAs:
			{
				string newPath = Path.Combine(host.FolderPath, "copy.txt");

				DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult> saved = await host.Coordinator.SaveAsAsync(
					new DocumentSaveAsRequest(current.Identity, current.OnDiskStamp, newPath),
					TestContext.CancellationToken
				);

				Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saved.StoreResult.Outcome);
				return saved.StoreResult.Snapshot!.DocumentUri.LocalPath!;
			}

			default:
			{
				string newDirectory = Path.Combine(destinationDirectory, "moved");

				DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult> moved = await host.Coordinator.RenameFolderAsync(
					new DocumentFolderRenameRequest(host.FolderPath, newDirectory),
					TestContext.CancellationToken
				);

				Assert.AreEqual(DocumentFolderRenameOutcome.Renamed, moved.StoreResult?.Outcome);
				return moved.StoreResult!.Snapshots.Single().DocumentUri.LocalPath!;
			}
		}
	}
}
