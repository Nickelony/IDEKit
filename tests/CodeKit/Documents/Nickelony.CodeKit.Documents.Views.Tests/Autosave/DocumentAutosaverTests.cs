using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Autosave;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class DocumentAutosaverTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task SaveAllAsync_WritesEveryFileDocumentWithUnsavedChanges()
	{
		await using var host = new CoordinatorTestHost();
		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());

		await TypeAsync(host, await host.OpenViewAsync(), "typed");

		DocumentAutosaveResult result = await autosaver.SaveAllAsync(TestContext.CancellationToken);

		Assert.AreEqual("typed", File.ReadAllText(host.DocumentPath));
		Assert.AreEqual(host.DocumentPath, result.Saved.Single().DocumentUri.LocalPath);
		Assert.IsFalse(result.Saved.Single().IsDirty);
		Assert.IsEmpty(result.NotSaved);
	}

	[TestMethod]
	public async Task SaveAllAsync_AnUntitledDocument_IsReportedAsNotSaved()
	{
		await using var host = new CoordinatorTestHost();
		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());

		DocumentViewCoordinatorOpenResult created = await host.Coordinator.CreateUntitledWithViewAsync(
			initialText: string.Empty,
			view: host.View,
			options: null,
			cancellationToken: TestContext.CancellationToken
		);

		await TypeAsync(host, created.Snapshot!, "notes");

		DocumentAutosaveResult result = await autosaver.SaveAllAsync(TestContext.CancellationToken);

		DocumentAutosaveSkip skip = Assert.ContainsSingle(result.NotSaved);

		Assert.IsEmpty(result.Saved);
		Assert.AreEqual(DocumentAutosaveSkipKind.Untitled, skip.Kind);
		Assert.AreEqual("untitled:Untitled-1", skip.DocumentUri.ToString());
		Assert.IsNull(skip.SaveResult);
	}

	[TestMethod]
	public async Task SaveAllAsync_AFileChangedOnDiskSinceItWasRead_IsNeverOverwritten()
	{
		await using var host = new CoordinatorTestHost();
		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());

		await TypeAsync(host, await host.OpenViewAsync(), "typed");

		File.WriteAllText(host.DocumentPath, "changed by another program");

		DocumentAutosaveResult result = await autosaver.SaveAllAsync(TestContext.CancellationToken);

		DocumentAutosaveSkip skip = Assert.ContainsSingle(result.NotSaved);

		Assert.IsEmpty(result.Saved);
		Assert.AreEqual(host.DocumentPath, skip.DocumentUri.LocalPath);
		Assert.AreEqual(DocumentAutosaveSkipKind.SaveFailed, skip.Kind);
		Assert.AreEqual(DocumentSaveOutcome.ExternalFileConflict, skip.SaveResult?.Outcome);
		Assert.AreEqual("changed by another program", File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	public async Task SaveAllAsync_AfterAConflict_RefusesEveryLaterSaveUntilTheConflictIsResolved()
	{
		await using var host = new CoordinatorTestHost();
		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());

		DocumentSnapshot typed = await TypeAsync(host, await host.OpenViewAsync(), "typed");

		File.WriteAllText(host.DocumentPath, "changed by another program");

		DocumentAutosaveResult first = await autosaver.SaveAllAsync(TestContext.CancellationToken);
		DocumentAutosaveResult second = await autosaver.SaveAllAsync(TestContext.CancellationToken);

		Assert.HasCount(1, first.NotSaved);
		Assert.IsEmpty(second.Saved);
		Assert.HasCount(1, second.NotSaved);
		Assert.AreEqual(DocumentSaveOutcome.ExternalFileConflict, second.NotSaved[0].SaveResult?.Outcome);
		Assert.AreEqual("changed by another program", File.ReadAllText(host.DocumentPath));

		// The reload still reports the conflict, and resolving it for the typed text lets the next save through.
		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> reload = await host.Coordinator.ReloadAsync(
			new DocumentReloadRequest(Current(host).Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, reload.StoreResult?.Outcome);

		DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult> resolved = await host.Coordinator.ResolveExternalConflictAsync(
			new DocumentConflictResolutionRequest(
				Current(host).Identity,
				reload.StoreResult!.ObservedOnDiskStamp!.Value,
				DocumentConflictResolutionMode.ResolveWithLogical
			),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithLogical, resolved.StoreResult?.Outcome);
		Assert.AreEqual(typed.Content, File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	public async Task ASecondSave_AfterAConflict_IsRefusedToo()
	{
		await using var host = new CoordinatorTestHost();

		DocumentSnapshot typed = await TypeAsync(host, await host.OpenViewAsync(), "typed");

		File.WriteAllText(host.DocumentPath, "changed by another program");

		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> first = await host.Coordinator.SaveAsync(
			new DocumentSaveRequest(typed.Identity, typed.OnDiskStamp),
			TestContext.CancellationToken
		);

		// A host saves from the snapshot it holds, which the first refusal left on the stamp the text was read from.
		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> second = await host.Coordinator.SaveAsync(
			new DocumentSaveRequest(first.StoreResult!.Snapshot!.Identity, first.StoreResult.Snapshot.OnDiskStamp),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentSaveOutcome.ExternalFileConflict, first.StoreResult.Outcome);
		Assert.AreEqual(DocumentSaveOutcome.ExternalFileConflict, second.StoreResult?.Outcome);
		Assert.AreEqual("changed by another program", File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	public async Task SaveAllAsync_AViewThatCannotPublish_ListsTheDocumentAsHeldByTheView()
	{
		await using var host = new CoordinatorTestHost();
		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());

		var view = new FakePublishingView("editor");

		DocumentSnapshot opened = (await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken))
			.Snapshot!;

		view.Type("typed, not yet published");
		view.ThrowOnPublish = true;

		DocumentAutosaveResult result = await autosaver.SaveAllAsync(TestContext.CancellationToken);

		DocumentAutosaveSkip skip = Assert.ContainsSingle(result.NotSaved);

		Assert.IsEmpty(result.Saved);
		Assert.AreEqual(opened.DocumentUri, skip.DocumentUri);
		Assert.AreEqual(DocumentAutosaveSkipKind.HeldByView, skip.Kind);
		Assert.IsNull(skip.SaveResult);
		Assert.AreEqual("initial", File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	public async Task SaveAllAsync_ADocumentThatClosedWhileTheViewsPublished_IsNotListed()
	{
		await using var host = new CoordinatorTestHost();
		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());

		var view = new FakePublishingView("editor");

		DocumentSnapshot opened = (await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken))
			.Snapshot!;

		view.OnPublish = () => host.Store.Close(new DocumentCloseRequest(opened.Identity));

		DocumentAutosaveResult result = await autosaver.SaveAllAsync(TestContext.CancellationToken);

		// The document is gone, so it has nothing to save and keeps no text that a close could lose.
		Assert.IsEmpty(result.Saved);
		Assert.IsEmpty(result.NotSaved);
	}

	[TestMethod]
	public async Task SaveAllAsync_ATokenCanceledWhileTheViewsPublish_ThrowsInsteadOfListingTheDocument()
	{
		await using var host = new CoordinatorTestHost();
		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());
		using var cancellation = new CancellationTokenSource();

		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken);

		view.Type("typed");
		view.OnPublish = cancellation.Cancel;

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => autosaver.SaveAllAsync(cancellation.Token));

		Assert.AreEqual("initial", File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	public async Task SaveAllAsync_NothingUnsaved_ReturnsEmptyLists()
	{
		await using var host = new CoordinatorTestHost();
		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());

		await host.OpenViewAsync();

		DocumentAutosaveResult result = await autosaver.SaveAllAsync(TestContext.CancellationToken);

		Assert.IsEmpty(result.Saved);
		Assert.IsEmpty(result.NotSaved);
	}

	[TestMethod]
	public async Task HandleFocusLost_SavesAndAnnouncesTheResult()
	{
		await using var host = new CoordinatorTestHost();
		using var autosaver = new DocumentAutosaver(host.Coordinator, new FakeUiDispatcher());

		var announced = new TaskCompletionSource<DocumentAutosaveResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		autosaver.Autosaved += (object? _, AutosavedEventArgs e) => announced.TrySetResult(e.Result);

		await TypeAsync(host, await host.OpenViewAsync(), "typed");

		autosaver.HandleFocusLost();

		DocumentAutosaveResult result = await announced.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken);

		Assert.AreEqual("typed", File.ReadAllText(host.DocumentPath));
		Assert.HasCount(1, result.Saved);
	}

	[TestMethod]
	public async Task HandleFocusLost_WithTheOptionOff_SavesNothing()
	{
		await using var host = new CoordinatorTestHost();

		using var autosaver = new DocumentAutosaver(
			host.Coordinator,
			new FakeUiDispatcher(),
			new DocumentAutosaveOptions { SaveOnFocusLoss = false }
		);

		await TypeAsync(host, await host.OpenViewAsync(), "typed");

		autosaver.HandleFocusLost();

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.AreEqual("initial", File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	public async Task AnIdlePeriod_ArmsAfterAChange_AndSavesWhenItElapses()
	{
		await using var host = new CoordinatorTestHost();

		var clock = new FakeUiDispatcher();
		using var autosaver = new DocumentAutosaver(host.Coordinator, clock, new DocumentAutosaveOptions { IdleDelay = TimeSpan.FromSeconds(3) });

		var announced = new TaskCompletionSource<DocumentAutosaveResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		autosaver.Autosaved += (object? _, AutosavedEventArgs e) => announced.TrySetResult(e.Result);

		DocumentSnapshot typed = await TypeAsync(host, await host.OpenViewAsync(), "one");
		await TypeAsync(host, typed, "two");

		Assert.AreEqual(1, clock.PendingCount);
		Assert.AreEqual(TimeSpan.FromSeconds(3), clock.RequestedDelays[^1]);
		Assert.AreEqual("initial", File.ReadAllText(host.DocumentPath));

		clock.RunPending();
		await announced.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken);

		Assert.AreEqual("two", File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	public async Task AnEditThatAViewHoldsBack_ArmsTheIdleSave_AndTheSaveWritesIt()
	{
		await using var host = new CoordinatorTestHost();

		var clock = new FakeUiDispatcher();
		using var autosaver = new DocumentAutosaver(host.Coordinator, clock, new DocumentAutosaveOptions { IdleDelay = TimeSpan.FromSeconds(3) });

		var announced = new TaskCompletionSource<DocumentAutosaveResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		autosaver.Autosaved += (object? _, AutosavedEventArgs e) => announced.TrySetResult(e.Result);

		var view = new FakePublishingView("editor");

		await host.Coordinator.OpenWithViewAsync(filePath: host.DocumentPath, view, options: null, cancellationToken: TestContext.CancellationToken);

		// The view publishes nothing until it is asked, so no event of the store announces the typing.
		view.Type("typed, not yet published");

		Assert.AreEqual(1, clock.PendingCount);
		Assert.AreEqual(TimeSpan.FromSeconds(3), clock.RequestedDelays[^1]);
		Assert.AreEqual("initial", File.ReadAllText(host.DocumentPath));

		clock.RunPending();
		await announced.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken);

		Assert.AreEqual("typed, not yet published", File.ReadAllText(host.DocumentPath));
	}

	[TestMethod]
	public void Options_AnIdleDelayThatIsNotPositive_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DocumentAutosaveOptions { IdleDelay = TimeSpan.Zero });
		Assert.IsNull(DocumentAutosaveOptions.Default.IdleDelay);
		Assert.IsTrue(DocumentAutosaveOptions.Default.SaveOnFocusLoss);
	}

	private static DocumentSnapshot Current(CoordinatorTestHost host)
	{
		return host.Store.TryGetSnapshot(TestDocumentUris.Of(host.DocumentPath), out DocumentSnapshot? snapshot)
			? snapshot
			: throw new AssertFailedException("The document is not tracked.");
	}

	private async Task<DocumentSnapshot> TypeAsync(CoordinatorTestHost host, DocumentSnapshot snapshot, string text)
	{
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat),
			TestContext.CancellationToken
		);

		return replaced.StoreResult?.Snapshot ?? throw new AssertFailedException("The replacement did not reach the store.");
	}
}
