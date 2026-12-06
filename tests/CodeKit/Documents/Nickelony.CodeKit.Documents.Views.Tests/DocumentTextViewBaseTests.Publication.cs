using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

public sealed partial class DocumentTextViewBaseTests
{
	[TestMethod]
	public void PublishPendingEdits_RaisesTheApplyRequestWithTheEditorText_AndItsAcknowledgmentMovesTheBase()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);
		view.Type("print(2)");

		view.PublishPendingEdits();

		Assert.AreEqual("print(2)", published.Single().Content);
		Assert.AreEqual(opened.Identity, published[0].Identity);

		DocumentSnapshot applied = Snapshot("print(2)", version: 1, key: opened.DocumentKey);

		DocumentViewApplyResult acknowledged = view.AcknowledgeApply(Acknowledgment(published[0], DocumentMutationOutcome.Changed, applied));

		Assert.AreEqual(DocumentViewApplyOutcome.Applied, acknowledged.Outcome);
		Assert.IsFalse(view.HasPendingEdits);
		Assert.AreEqual("print(2)", view.SynchronizedText);
	}

	[TestMethod]
	public void Edited_IsRaisedAfterEachChangeOfAViewThatHoldsItsTextBack_EvenWhenTheChangeUndoesTheEdit()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));

		int edits = 0;

		view.Edited += (_, _) => edits++;

		view.Type("print(2)");
		view.Type("print(3)");

		Assert.AreEqual(2, edits);

		view.Type("print(1)");

		Assert.AreEqual(3, edits);
		Assert.IsFalse(view.HasPendingEdits);
	}

	[TestMethod]
	public void Edited_IsRaisedByAViewWithAPublishDelay_AndNotByAViewThatPublishesEachChange()
	{
		var debounced = new TestTextView(publishDebounceDelay: TimeSpan.FromSeconds(1));
		var immediate = new TestTextView(publishDebounceDelay: TimeSpan.Zero);

		debounced.Open(Snapshot("print(1)"));
		immediate.Open(Snapshot("print(1)"));

		int debouncedEdits = 0;
		int immediateEdits = 0;

		debounced.Edited += (_, _) => debouncedEdits++;
		immediate.Edited += (_, _) => immediateEdits++;

		debounced.Type("print(2)");
		immediate.Type("print(2)");

		Assert.AreEqual(1, debouncedEdits);
		Assert.AreEqual(0, immediateEdits);
	}

	[TestMethod]
	public void Edited_IsNotRaisedWhenTheViewAdoptsASnapshotOrAfterADisposal()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");

		int edits = 0;

		view.Edited += (_, _) => edits++;
		view.Open(opened);
		view.Refresh(Snapshot("print(2)", version: 1, key: opened.DocumentKey));

		Assert.AreEqual(0, edits);

		view.Dispose();
		view.Type("print(3)");

		Assert.AreEqual(0, edits);
	}

	[TestMethod]
	public void PublishPendingEdits_OfADetachedViewOrOneWithoutPendingEdits_RaisesNothing()
	{
		var view = new TestTextView();
		List<DocumentReplaceRequest> published = CapturePublications(view);

		view.PublishPendingEdits();
		view.Open(Snapshot("print(1)"));
		view.PublishPendingEdits();

		Assert.IsEmpty(published);
	}

	[TestMethod]
	public void PublishPendingEdits_WhileAPublicationIsInFlight_HoldsBack_AndRepublishesAgainstTheNewBaseOnceItIsAcknowledged()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);

		view.Type("print(A)");
		view.PublishPendingEdits();
		view.Type("print(B)");
		view.PublishPendingEdits();

		Assert.HasCount(1, published);

		DocumentSnapshot appliedA = Snapshot("print(A)", version: 1, key: opened.DocumentKey);
		view.AcknowledgeApply(Acknowledgment(published[0], DocumentMutationOutcome.Changed, appliedA));

		Assert.HasCount(2, published);
		Assert.AreEqual("print(B)", published[1].Content);
		Assert.AreEqual(appliedA.Identity, published[1].Identity);
	}

	[TestMethod]
	public void AcknowledgeApply_OfAnotherRequestOrOtherText_DoesNotEndThePublicationInFlight()
	{
		var view = new TestTextView();
		DocumentSnapshot opened = Snapshot("print(1)");
		view.Open(opened);
		List<DocumentReplaceRequest> published = CapturePublications(view);
		view.Type("print(A)");
		view.PublishPendingEdits();

		// A rejection of a request at another version is not this publication.
		DocumentSnapshot stale = Snapshot("print(1)", version: 0, key: opened.DocumentKey);

		view.AcknowledgeApply(new DocumentMutationResult(DocumentMutationOutcome.StaleVersion, stale.Identity with { Version = 7 }, stale));

		// A discard requested against the same version carries other text, so it is not this publication either.
		DocumentSnapshot discarded = Snapshot("print(1)", version: 1, key: opened.DocumentKey);
		view.AcknowledgeApply(Acknowledgment(published[0], DocumentMutationOutcome.Changed, discarded));

		view.Type("print(B)");
		view.PublishPendingEdits();

		Assert.HasCount(1, published);
	}

	[TestMethod]
	public void Close_ForgetsThePublicationInFlight()
	{
		var view = new TestTextView();
		view.Open(Snapshot("print(1)"));
		List<DocumentReplaceRequest> published = CapturePublications(view);
		view.Type("print(A)");
		view.PublishPendingEdits();

		view.Close();
		view.Open(Snapshot("print(1)"));
		view.Type("print(B)");
		view.PublishPendingEdits();

		Assert.HasCount(2, published);
		Assert.AreEqual("print(B)", published[1].Content);
	}

	[TestMethod]
	public async Task PublishPendingEdits_TwiceBeforeAQueuedAcknowledgment_LeavesTheLatestTextInTheStore()
	{
		var queue = new QueuedDispatch();
		await using var host = new CoordinatorTestHost(queue);
		var view = new TestTextView();

		await queue.RunUntilAsync(host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, s_openOptions), TestContext.CancellationToken);

		view.Type("A");
		view.PublishPendingEdits();
		view.Type("B");
		view.PublishPendingEdits();

		await queue.RunUntilAsync(TestPolling.UntilAsync(() => !view.HasPendingEdits, TestPolling.DefaultTimeout), TestContext.CancellationToken);

		Assert.IsTrue(host.Store.TryGetSnapshot(view.DocumentUri!, out DocumentSnapshot? current));
		Assert.AreEqual("B", current.Content);
		Assert.AreEqual(2, current.Version);
	}

	[TestMethod]
	public async Task PublishPendingEditsAsync_AfterAnUnacknowledgedPublication_WaitsForTheTextThatWasHeldBack()
	{
		// The newest action runs first, so the blocking probe would run before the acknowledgment of the republished text unless the call waits
		// for that apply too.
		var queue = new QueuedDispatch(runsNewestFirst: true);
		await using var host = new CoordinatorTestHost(queue);
		var view = new TestTextView();

		await queue.RunUntilAsync(host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, s_openOptions), TestContext.CancellationToken);

		view.Type("A");
		view.PublishPendingEdits();
		view.Type("B");

		// The acknowledgment of the first publication is queued before the call asks, so the call meets the publication in flight.
		await TestPolling.UntilAsync(() => queue.Count == 1, TestPolling.DefaultTimeout);

		DocumentViewCoordinatorPublicationResult published = await queue.RunUntilAsync(
			host.Coordinator.PublishPendingEditsAsync(view.DocumentUri!, TestContext.CancellationToken),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.IsTrue(host.Store.TryGetSnapshot(view.DocumentUri!, out DocumentSnapshot? current));
		Assert.AreEqual("B", current.Content);
	}

	[TestMethod]
	public async Task PublishPendingEdits_ThroughTheInlineCoordinator_IsAcknowledgedBeforeItReturns()
	{
		await using var host = new CoordinatorTestHost();
		var view = new TestTextView();

		await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, s_openOptions);
		view.Type("published");

		view.PublishPendingEdits();

		Assert.IsFalse(view.HasPendingEdits);
		Assert.IsTrue(host.Store.TryGetSnapshot(view.DocumentUri!, out DocumentSnapshot? current));
		Assert.AreEqual("published", current.Content);

		// The acknowledgment ended the publication, so the next one is raised at once.
		view.Type("again");
		view.PublishPendingEdits();

		Assert.IsTrue(host.Store.TryGetSnapshot(view.DocumentUri!, out current));
		Assert.AreEqual("again", current.Content);
	}

	[TestMethod]
	public async Task NoPublishDelay_HoldsTypedTextBack_UntilTheCoordinatorAsksForIt()
	{
		await using var host = new CoordinatorTestHost();
		var view = new TestTextView();

		DocumentSnapshot opened = (await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, s_openOptions)).Snapshot!;

		int raised = 0;
		view.ApplyRequested += (_, _) => raised++;
		view.Type("typed");

		Assert.AreEqual(0, raised);
		Assert.IsTrue(view.HasPendingEdits);

		DocumentViewCoordinatorPublicationResult published = await host.Coordinator.PublishPendingEditsAsync(
			opened.DocumentUri,
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, published.ViewSynchronization.Outcome);
		Assert.AreEqual(1, raised);
		Assert.IsFalse(view.HasPendingEdits);
		Assert.IsTrue(host.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual("typed", current.Content);
	}

	[TestMethod]
	public async Task ZeroPublishDelay_PublishesEachChange()
	{
		await using var host = new CoordinatorTestHost();
		var view = new TestTextView(publishDebounceDelay: TimeSpan.Zero);

		DocumentSnapshot opened = (await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, s_openOptions)).Snapshot!;

		view.Type("first");
		view.Type("second");

		Assert.IsFalse(view.HasPendingEdits);
		Assert.IsTrue(host.Store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? current));
		Assert.AreEqual("second", current.Content);
		Assert.AreEqual(2, current.Version);
		Assert.IsTrue(view.IsDirty);
	}

	[TestMethod]
	public void ZeroPublishDelay_DoesNotPublishTheTextThatAnAdoptedSnapshotReplaced()
	{
		var view = new TestTextView(publishDebounceDelay: TimeSpan.Zero);
		view.Open(Snapshot("print(1)"));

		int raised = 0;
		view.ApplyRequested += (_, _) => raised++;

		view.Refresh(Snapshot("print(2)", version: 1));

		Assert.AreEqual("print(2)", view.Text);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void PositivePublishDelay_DebouncesTyping_AndPublishesOnceWhenTheDelayElapses()
	{
		var dispatcher = new FakeUiDispatcher();
		var delay = TimeSpan.FromMilliseconds(300);
		var view = new TestTextView(dispatcher: dispatcher, publishDebounceDelay: delay);

		view.Open(Snapshot("print(1)"));
		List<DocumentReplaceRequest> published = CapturePublications(view);

		view.Type("print(2)");
		view.Type("print(3)");

		Assert.IsEmpty(published);
		Assert.AreEqual(1, dispatcher.PendingCount);
		Assert.AreSequenceEqual([delay, delay], dispatcher.RequestedDelays);

		dispatcher.RunPending();

		Assert.AreEqual("print(3)", published.Single().Content);
	}

	[TestMethod]
	public void PositivePublishDelay_ADirectPublicationCancelsTheDebouncedOne()
	{
		var dispatcher = new FakeUiDispatcher();
		var view = new TestTextView(dispatcher: dispatcher, publishDebounceDelay: TimeSpan.FromMilliseconds(300));

		view.Open(Snapshot("print(1)"));
		List<DocumentReplaceRequest> published = CapturePublications(view);

		view.Type("print(2)");
		view.PublishPendingEdits();

		Assert.HasCount(1, published);
		Assert.AreEqual(0, dispatcher.PendingCount);
	}

	[TestMethod]
	public void PositivePublishDelay_ATickWithNothingPending_PublishesNothing()
	{
		var dispatcher = new FakeUiDispatcher();
		var view = new TestTextView(dispatcher: dispatcher, publishDebounceDelay: TimeSpan.FromMilliseconds(300));

		view.Open(Snapshot("print(1)"));
		List<DocumentReplaceRequest> published = CapturePublications(view);

		// The tick is armed by the first change, and the second change restores the synchronized text before the tick runs.
		view.Type("print(2)");
		view.Type("print(1)");

		Assert.AreEqual(1, dispatcher.PendingCount);
		Assert.IsFalse(view.HasPendingEdits);

		dispatcher.RunPending();

		Assert.IsEmpty(published);
	}

	[TestMethod]
	public void PositivePublishDelay_ATickAfterDisposal_PublishesNothing()
	{
		// The tick stands for a timer that fired before the disposal canceled it, so it still runs.
		var dispatcher = new FakeUiDispatcher { RunsCanceledCallbacks = true };
		var view = new TestTextView(dispatcher: dispatcher, publishDebounceDelay: TimeSpan.FromMilliseconds(300));

		view.Open(Snapshot("print(1)"));
		List<DocumentReplaceRequest> published = CapturePublications(view);

		view.Type("print(2)");

		Assert.AreEqual(1, dispatcher.PendingCount);

		view.Dispose();

		Assert.IsTrue(view.HasPendingEdits, "The premise: the edit is still pending, so only the disposal stops its publication.");

		dispatcher.RunPending();

		Assert.IsEmpty(published);
	}
}
