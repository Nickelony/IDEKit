using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.Autosave;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Drafts;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class DocumentDraftRestorerTests
{
	// What the store reads from the host's file: UTF-8 without a mark, and no line terminator in the one-line text.
	private static readonly TextFileFormat s_fileFormat = new(TextEncoding.Utf8, HasBom: false, LineTerminatorStyle.None);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task ACrashedSession_ComesBackAsUnsavedChanges_WithTheFileUntouched()
	{
		using var temp = new TemporaryFolder();
		var drafts = new DocumentDraftStore(new StubDocumentReader(), Path.Combine(temp.Path, "drafts"));

		DocumentUri uri;
		string path;

		// The first session types and never saves: its synchronizer wrote the draft, and the process ends without a close.
		await using (var crashed = new CoordinatorTestHost())
		{
			path = crashed.DocumentPath;

			using var synchronizer = new DocumentDraftSynchronizer(crashed.Coordinator, drafts, new FakeUiDispatcher());
			DocumentSnapshot opened = await crashed.OpenViewAsync();

			uri = opened.DocumentUri;

			await crashed.Coordinator.ReplaceAsync(
				new DocumentReplaceRequest(opened.Identity, "typed before the crash", opened.FileFormat),
				TestContext.CancellationToken
			);

			await synchronizer.FlushAsync(TestContext.CancellationToken);

			// Copy the file out, because the host owns its directory and removes it on disposal.
			File.Copy(path, temp.GetFilePath("copy.txt"));
		}

		// The next session finds the same file and the draft.
		await using var restarted = new CoordinatorTestHost();
		File.Copy(temp.GetFilePath("copy.txt"), restarted.DocumentPath, overwrite: true);

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();
		Assert.AreEqual(uri, draft.DocumentUri);

		// The restarted file lives at another path, so the draft is re-pointed at it, which a host does for a moved workspace.
		DocumentDraft here = draft with
		{
			DocumentUri = DocumentUri.FromLocalPath(restarted.DocumentPath),
			BaseStamp = await StampOfAsync(restarted.DocumentPath),
		};

		DocumentDraftRestoreResult result = await new DocumentDraftRestorer(restarted.Coordinator).RestoreAsync(here, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.Restored, result.Outcome);
		Assert.AreEqual("typed before the crash", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
		Assert.AreEqual("initial", File.ReadAllText(restarted.DocumentPath));
	}

	[TestMethod]
	public async Task AFileChangedSinceTheDraft_IsNeverOverwritten()
	{
		await using var host = new CoordinatorTestHost();

		DocumentDraft draft = await DraftAsync(host, "typed");

		File.WriteAllText(host.DocumentPath, "changed by another program");

		DocumentDraftRestoreResult result = await new DocumentDraftRestorer(host.Coordinator).RestoreAsync(draft, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.FileChanged, result.Outcome);
		Assert.AreEqual("changed by another program", result.Snapshot!.Content);
		Assert.IsFalse(result.Snapshot.IsDirty);
		Assert.AreEqual("changed by another program", File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	public async Task ADraftWrittenAfterAConflictedSave_IsNeverRestoredOverTheChangedFile()
	{
		await using var host = new CoordinatorTestHost();
		using var temp = new TemporaryFolder();

		var drafts = new DocumentDraftStore(host.Coordinator.Documents, temp.Path);

		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());
		using var synchronizer = new DocumentDraftSynchronizer(host.Coordinator, drafts, new FakeUiDispatcher());

		DocumentSnapshot opened = await host.OpenViewAsync();

		await host.Coordinator.ReplaceAsync(new DocumentReplaceRequest(opened.Identity, "typed", opened.FileFormat), TestContext.CancellationToken);

		File.WriteAllText(host.DocumentPath, "changed by another program");

		// The save is refused, and the typing goes on, so the draft the synchronizer writes belongs to the text the user sees.
		_ = await autosaver.SaveAllAsync(TestContext.CancellationToken);

		host.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current);

		await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(current!.Identity, "typed more", current.FileFormat),
			TestContext.CancellationToken
		);

		await synchronizer.FlushAsync(TestContext.CancellationToken);

		DocumentDraft draft = (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts.Single();

		// The next session reads the file as the other program left it.
		await using var store = new DocumentStore(new LocalDocumentFileSystem());
		var restarted = new DocumentViewCoordinator(store, new ScriptedUiDispatcher(RunInline));

		DocumentDraftRestoreResult result = await new DocumentDraftRestorer(restarted).RestoreAsync(draft, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.FileChanged, result.Outcome);
		Assert.AreEqual("changed by another program", result.Snapshot!.Content);
		Assert.IsFalse(result.Snapshot.IsDirty);

		await restarted.DisposeAsync();
	}

	[TestMethod]
	public async Task AFileChangedSinceTheDraft_WithRestoreOverChangedFile_ReplacesTheTextAndSaysSo()
	{
		await using var host = new CoordinatorTestHost();

		DocumentDraft draft = await DraftAsync(host, "typed");

		File.WriteAllText(host.DocumentPath, "changed by another program");

		var restorer = new DocumentDraftRestorer(host.Coordinator, new DocumentDraftRestorerOptions { RestoreOverChangedFile = true });

		DocumentDraftRestoreResult result = await restorer.RestoreAsync(draft, TestContext.CancellationToken);

		// The library did the replace, checked its result and wrote nothing: the file keeps the other change until the user saves.
		Assert.AreEqual(DocumentDraftRestoreOutcome.RestoredOverChangedFile, result.Outcome);
		Assert.AreEqual("typed", result.Snapshot!.Content);
		Assert.IsTrue(result.Snapshot.IsDirty);
		Assert.IsNull(result.Failure);
		Assert.AreEqual("changed by another program", File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	public async Task AFileThatDidNotChange_WithRestoreOverChangedFile_IsRestoredAsBefore()
	{
		await using var host = new CoordinatorTestHost();

		DocumentDraft draft = await DraftAsync(host, "typed");

		var restorer = new DocumentDraftRestorer(host.Coordinator, new DocumentDraftRestorerOptions { RestoreOverChangedFile = true });

		DocumentDraftRestoreResult result = await restorer.RestoreAsync(draft, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.Restored, result.Outcome);
		Assert.AreEqual("typed", result.Snapshot!.Content);
	}

	[TestMethod]
	public async Task AChangedFile_WithRestoreOverChangedFile_StillRefusesOverAViewThatHoldsEdits()
	{
		await using var host = new CoordinatorTestHost();

		DocumentDraft draft = await DraftAsync(host, "typed");

		// The file changes after the draft was typed and before the view opens it, so the store holds a stamp that differs from the draft's.
		File.WriteAllText(host.DocumentPath, "changed by another program");

		DocumentSnapshot opened = await host.OpenViewAsync();

		Assert.AreNotEqual(draft.BaseStamp, opened.OnDiskStamp);

		// A view that holds edits the store does not have blocks the replacement, so the draft is not put over them.
		host.View.HasPendingEdits = true;

		var restorer = new DocumentDraftRestorer(host.Coordinator, new DocumentDraftRestorerOptions { RestoreOverChangedFile = true });

		DocumentDraftRestoreResult blocked = await restorer.RestoreAsync(draft, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.ReplaceFailed, blocked.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewHoldsPendingEdits, blocked.Failure?.Code);
		Assert.Contains(host.View.ViewId, blocked.Failure!.Message);
		Assert.AreEqual("changed by another program", blocked.Snapshot!.Content);
	}

	[TestMethod]
	public async Task AChangedFileWithUnsavedChanges_WithRestoreOverChangedFile_StillKeepsTheUnsavedChanges()
	{
		await using var host = new CoordinatorTestHost();

		DocumentDraft draft = await DraftAsync(host, "draft text");

		File.WriteAllText(host.DocumentPath, "changed by another program");

		DocumentSnapshot opened = await host.OpenViewAsync();

		Assert.AreNotEqual(draft.BaseStamp, opened.OnDiskStamp);

		await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "typed since", opened.FileFormat),
			TestContext.CancellationToken
		);

		var restorer = new DocumentDraftRestorer(host.Coordinator, new DocumentDraftRestorerOptions { RestoreOverChangedFile = true });

		DocumentDraftRestoreResult result = await restorer.RestoreAsync(draft, TestContext.CancellationToken);

		// The option goes over a file that changed, not over typing that the document holds.
		Assert.AreEqual(DocumentDraftRestoreOutcome.UnsavedChanges, result.Outcome);
		Assert.AreEqual("typed since", result.Snapshot!.Content);
	}

	[TestMethod]
	public async Task AReplacementTheStoreRefuses_IsReplaceFailedWithTheAnswerOfTheStore()
	{
		RecordingDocumentStore? recording = null;
		await using var host = new CoordinatorTestHost(wrapStore: store => recording = new RecordingDocumentStore(store));

		DocumentDraft draft = await DraftAsync(host, "typed");

		// Another writer changes the document between the check and the replacement, so the store sees an older version.
		recording!.OnMember = member =>
		{
			if (member != nameof(IDocumentStore.Replace))
				return;

			recording.OnMember = null;

			Assert.IsTrue(host.Store.TryGetSnapshot(DocumentUri.FromLocalPath(host.DocumentPath), out DocumentSnapshot? current));
			host.Store.Replace(new DocumentReplaceRequest(current.Identity, "other writer", current.FileFormat));
		};

		DocumentDraftRestoreResult result = await new DocumentDraftRestorer(host.Coordinator).RestoreAsync(draft, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.ReplaceFailed, result.Outcome);
		Assert.AreEqual(DocumentReplacementFailureCodes.TargetNotChanged, result.Failure?.Code);
		Assert.Contains(nameof(DocumentMutationOutcome.StaleVersion), result.Failure!.Message);
		Assert.AreEqual("other writer", result.Snapshot!.Content);
	}

	[TestMethod]
	public async Task ADraftRestoredNormally_HasNoFailure()
	{
		await using var host = new CoordinatorTestHost();

		DocumentDraftRestoreResult result = await new DocumentDraftRestorer(host.Coordinator).RestoreAsync(
			await DraftAsync(host, "typed"),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentDraftRestoreOutcome.Restored, result.Outcome);
		Assert.IsNull(result.Failure);
	}

	[TestMethod]
	public async Task Constructor_NullOptions_IsAnArgumentError()
	{
		await using var host = new CoordinatorTestHost();

		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentDraftRestorer(host.Coordinator, (DocumentDraftRestorerOptions)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentDraftRestorer(null!, DocumentDraftRestorerOptions.Default));
	}

	[TestMethod]
	public async Task ADocumentWithUnsavedChanges_KeepsThem()
	{
		await using var host = new CoordinatorTestHost();

		DocumentDraft draft = await DraftAsync(host, "draft text");
		DocumentSnapshot opened = await host.OpenViewAsync();

		await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(opened.Identity, "typed since", opened.FileFormat),
			TestContext.CancellationToken
		);

		DocumentDraftRestoreResult result = await new DocumentDraftRestorer(host.Coordinator).RestoreAsync(draft, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.UnsavedChanges, result.Outcome);
		Assert.AreEqual("typed since", result.Snapshot!.Content);
	}

	[TestMethod]
	public async Task ADraftThatEqualsTheFile_IsAlreadySaved()
	{
		await using var host = new CoordinatorTestHost();

		DocumentDraft draft = await DraftAsync(host, "initial");

		DocumentDraftRestoreResult result = await new DocumentDraftRestorer(host.Coordinator).RestoreAsync(draft, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.AlreadySaved, result.Outcome);
		Assert.IsFalse(result.Snapshot!.IsDirty);
	}

	[TestMethod]
	public async Task AFileThatIsGone_FailsToOpenInsteadOfBeingCreated()
	{
		await using var host = new CoordinatorTestHost();

		DocumentDraft draft = await DraftAsync(host, "typed");

		File.Delete(host.DocumentPath);

		DocumentDraftRestoreResult result = await new DocumentDraftRestorer(host.Coordinator).RestoreAsync(draft, TestContext.CancellationToken);

		Assert.AreEqual(DocumentDraftRestoreOutcome.OpenFailed, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.IsFalse(File.Exists(host.DocumentPath));
	}

	[TestMethod]
	public async Task ADraftOfAnUntitledDocument_IsRejected()
	{
		await using var host = new CoordinatorTestHost();

		var draft = new DocumentDraft(
			DocumentUri: DocumentUri.Untitled("Untitled-1"),
			DisplayName: "Untitled-1",
			Content: "text",
			FileFormat: TestSnapshots.FileFormat,
			BaseStamp: FileStamp.Missing,
			WrittenAt: DateTimeOffset.UtcNow
		);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			new DocumentDraftRestorer(host.Coordinator).RestoreAsync(draft, TestContext.CancellationToken)
		);
	}

	private static Task RunInline(Action action)
	{
		action();
		return Task.CompletedTask;
	}

	// The draft the synchronizer would have written for the host's document after the text was typed over the file as it is now.
	private async Task<DocumentDraft> DraftAsync(CoordinatorTestHost host, string text)
	{
		return new DocumentDraft(
			DocumentUri: DocumentUri.FromLocalPath(host.DocumentPath),
			DisplayName: "document.txt",
			Content: text,
			FileFormat: s_fileFormat,
			BaseStamp: await StampOfAsync(host.DocumentPath),
			WrittenAt: DateTimeOffset.UtcNow
		);
	}

	private async Task<FileStamp> StampOfAsync(string path) =>
		await new LocalDocumentFileSystem().CaptureStampAsync(path, TestContext.CancellationToken);
}
