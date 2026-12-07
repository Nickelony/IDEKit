using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

// A view that waits on anything outside the call learns from the token that the coordinator stops waiting for it.
public sealed partial class DocumentViewCoordinatorTests
{
	[TestMethod]
	public async Task AttachViewAsync_WhenTheCallerCancelsItsToken_CancelsTheTokenOfTheOpenAndNotTheTokenOfTheClose()
	{
		await using var fixture = new CoordinatorTestHost();

		DocumentSnapshot snapshot = await OpenOtherDocumentAsync(fixture, "shown.txt");
		GatedDocumentView view = new GatedDocumentView("late").GateOn(Open);

		using var cancellation = new CancellationTokenSource();

		Task<DocumentViewCoordinatorOpenResult> attach = fixture.Coordinator.AttachViewAsync(snapshot.DocumentUri, view, cancellation.Token);

		await view.StartedAsync(Open);

		Assert.IsFalse(view.TokenOf(Open).IsCancellationRequested);

		await cancellation.CancelAsync();

		DocumentViewCoordinatorOpenResult result = await attach.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Canceled, result.Outcome);
		Assert.IsTrue(view.TokenOf(Open).IsCancellationRequested);

		// The close must run to its end whatever the caller does, so it observes the stop of the coordinator and nothing else.
		Assert.AreEqual(1, view.CloseCount);
		Assert.IsFalse(view.TokenOf(Close).IsCancellationRequested);

		view.Resume(Open);
	}

	[TestMethod]
	public async Task OpenWithViewAsync_WhenTheViewEndsItsOpenWithACancellationOfItsOwn_ReportsOpenFailedAndLeavesNothingTracked()
	{
		await using var fixture = new CoordinatorTestHost();

		var cancellation = new OperationCanceledException();
		var timingOut = new FakeCoordinatorView(fixture, "timing-out") { OpenFault = () => cancellation };

		DocumentViewCoordinatorOpenResult result = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			view: timingOut,
			options: s_openOptions,
			cancellationToken: TestContext.CancellationToken
		);

		// Neither the token of the caller nor the lifetime of the coordinator is canceled, so the view chose to end the call.
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.OpenFailed, result.Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.OpenFailed, result.Failure!.Code);
		Assert.AreSame(cancellation, result.Failure.Exception);
		Assert.AreEqual(1, timingOut.CloseCount);
		Assert.IsEmpty(fixture.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task OpenWithViewAsync_WhenTheCallerCancelsWhileTheViewEndsItsOpenWithACancellation_ReportsCanceled()
	{
		await using var fixture = new CoordinatorTestHost();

		using var cancellation = new CancellationTokenSource();

		var canceling = new FakeCoordinatorView(fixture, "canceling")
		{
			OpenFault = () =>
			{
				cancellation.Cancel();
				return new OperationCanceledException(cancellation.Token);
			},
		};

		DocumentViewCoordinatorOpenResult result = await fixture.Coordinator.OpenWithViewAsync(
			filePath: fixture.DocumentPath,
			view: canceling,
			options: s_openOptions,
			cancellationToken: cancellation.Token
		);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Canceled, result.Outcome);
		Assert.IsNull(result.Failure);
		Assert.IsEmpty(fixture.Store.GetSnapshots());
	}

	[TestMethod]
	public async Task StopAsync_WhileAViewOpens_CancelsTheTokenOfTheOpenSoTheStopCompletes()
	{
		await using var fixture = new CoordinatorTestHost();

		GatedDocumentView view = new GatedDocumentView("stuck") { HonorsCancellation = true }.GateOn(Open);

		Task<DocumentViewCoordinatorOpenResult> open = StartOpen(fixture, view);

		await view.StartedAsync(Open);

		Assert.IsFalse(view.TokenOf(Open).IsCancellationRequested);

		// The attach is an active operation, and a view that ignored the stop would hold it, and the stop with it, for good.
		Task stop = fixture.Coordinator.StopAsync();

		await stop.WaitAsync(s_viewTimeout);

		Assert.IsTrue(view.TokenOf(Open).IsCancellationRequested);
		Assert.IsFalse(fixture.Coordinator.IsViewAttached(view));

		await EndAsync(open);
	}

	[TestMethod]
	public async Task StopAsync_WhileAViewRefreshes_CancelsTheTokenOfTheRefreshSoTheOperationAndTheStopComplete()
	{
		await using var fixture = new CoordinatorTestHost();

		(GatedDocumentView view, DocumentSnapshot snapshot) = await AttachGatedAsync(fixture, "stuck", Refresh);

		view.HonorsCancellation = true;

		Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> replace = fixture.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, "edited", snapshot.FileFormat),
			TestContext.CancellationToken
		);

		await view.StartedAsync(Refresh);

		Assert.IsFalse(view.TokenOf(Refresh).IsCancellationRequested);

		Task stop = fixture.Coordinator.StopAsync();

		await stop.WaitAsync(s_viewTimeout);

		Assert.IsTrue(view.TokenOf(Refresh).IsCancellationRequested);

		// The store applied the change, and the view that was told to stop is reported as unsynchronized.
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await replace.WaitAsync(s_viewTimeout);

		Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
		Assert.AreNotEqual(DocumentViewSynchronizationOutcome.Synchronized, replaced.ViewSynchronization.Outcome);
	}

	[TestMethod]
	public async Task StopAsync_HandsTheCanceledLifetimeToTheCloseOfEachView()
	{
		await using var fixture = new CoordinatorTestHost();

		(GatedDocumentView view, _) = await AttachGatedAsync(fixture, "closing");

		Assert.IsFalse(view.TokenOf(Close).IsCancellationRequested);

		await fixture.Coordinator.StopAsync();

		Assert.AreEqual(1, view.CloseCount);
		Assert.IsTrue(view.TokenOf(Close).IsCancellationRequested);
	}

	// An attach that the stop interrupted ends with its result or with the cancellation, whichever the interleaving gives.
	private static async Task EndAsync(Task<DocumentViewCoordinatorOpenResult> open)
	{
		try
		{
			await open.WaitAsync(s_viewTimeout);
		}
		catch (OperationCanceledException)
		{
			// The stop canceled the open of the view.
		}
	}
}
