using Nickelony.CodeKit.LanguageFeatures.Controllers.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Covers the token of the caller: its cancellation propagates from a request and shows nothing, while a request that
/// a newer request, a dismissal, a cancellation of the request in flight, or the disposal ended stays contained and reports
/// <see langword="false"/>.
/// </summary>
public sealed partial class SignatureHelpControllerTests
{
	[TestMethod]
	[DataRow(true, DisplayName = "WithTheSynchronizationContext")]
	[DataRow(false, DisplayName = "WithoutTheSynchronizationContext")]
	public void RequestAsync_CanceledByTheCallerWhileTheProviderWorks_CancelsTheTaskAndShowsNothing(bool installSynchronizationContext)
	{
		var completion = new TaskCompletionSource<SignatureHelpInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var host = new SignatureHelpTestHost(installSynchronizationContext) { RequestSignatureHelpAsync = (_, _, _) => completion.Task };
		using SignatureHelpController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task<bool> request = controller.RequestAsync(5, cancellationToken: cancellation.Token);

		cancellation.Cancel();

		Assert.IsTrue(host.RequestTokens[0].IsCancellationRequested);

		// A provider that ignores the token answers anyway, and the canceled request shows nothing.
		completion.TrySetResult(CreateDefaultSignatureHelp());
		host.Dispatcher.PumpUntil(() => request.IsCompleted);

		Assert.IsTrue(request.IsCanceled);
		Assert.IsEmpty(host.ShownSignatures);
		Assert.IsFalse(controller.CurrentPresentation.IsPresentationVisibleOrRequestPending);
	}

	[TestMethod]
	public void RequestAsync_CanceledBeforeTheCall_CancelsTheTaskAndLeavesTheRequestInFlightAlone()
	{
		var completion = new TaskCompletionSource<SignatureHelpInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var host = new SignatureHelpTestHost { RequestSignatureHelpAsync = (_, _, _) => completion.Task };
		using SignatureHelpController controller = host.CreateController();

		Task<bool> inFlight = controller.RequestAsync(5, cancellationToken: TestContext.CancellationToken);
		Task<bool> canceled = controller.RequestAsync(5, cancellationToken: new CancellationToken(canceled: true));

		Assert.IsTrue(canceled.IsCanceled);
		Assert.HasCount(1, host.RequestTokens);
		Assert.IsFalse(host.RequestTokens[0].IsCancellationRequested);

		completion.TrySetResult(CreateDefaultSignatureHelp());
		host.Dispatcher.PumpUntil(() => inFlight.IsCompleted);

		Assert.IsTrue(inFlight.GetAwaiter().GetResult());
		Assert.HasCount(1, host.ShownSignatures);
	}

	[TestMethod]
	public void RequestAsync_SupersededByANewerRequest_ReportsFalseWhileTheCallerTokenIsLive()
	{
		var completion = new TaskCompletionSource<SignatureHelpInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		int requestCount = 0;

		using var host = new SignatureHelpTestHost
		{
			RequestSignatureHelpAsync = (_, _, _) =>
				++requestCount == 1 ? completion.Task : Task.FromResult<SignatureHelpInformation?>(CreateDefaultSignatureHelp()),
		};

		using SignatureHelpController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task<bool> older = controller.RequestAsync(5, cancellationToken: cancellation.Token);
		Task<bool> newer = controller.RequestAsync(9, cancellationToken: TestContext.CancellationToken);

		host.Dispatcher.PumpUntil(() => newer.IsCompleted);

		// The newer request canceled the token of the older one, which is not a cancellation of the caller's token.
		Assert.IsTrue(host.RequestTokens[0].IsCancellationRequested);

		completion.TrySetResult(CreateDefaultSignatureHelp());
		host.Dispatcher.PumpUntil(() => older.IsCompleted);

		Assert.IsTrue(newer.GetAwaiter().GetResult());
		Assert.IsFalse(older.GetAwaiter().GetResult());
		Assert.IsTrue(older.IsCompletedSuccessfully);
		Assert.AreEqual(9, Assert.ContainsSingle(host.ShownOffsets));
	}

	[TestMethod]
	public void RequestAsync_CanceledByCancelInFlightRequest_ReportsFalseWhileTheCallerTokenIsLive()
	{
		var completion = new TaskCompletionSource<SignatureHelpInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var host = new SignatureHelpTestHost { RequestSignatureHelpAsync = (_, _, _) => completion.Task };
		using SignatureHelpController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task<bool> request = controller.RequestAsync(5, cancellationToken: cancellation.Token);

		controller.CancelInFlightRequest();
		completion.TrySetResult(CreateDefaultSignatureHelp());
		host.Dispatcher.PumpUntil(() => request.IsCompleted);

		Assert.IsFalse(request.GetAwaiter().GetResult());
		Assert.IsTrue(request.IsCompletedSuccessfully);
		Assert.IsEmpty(host.ShownSignatures);
	}

	[TestMethod]
	public void RequestAsync_DismissedWhileTheProviderWorks_ReportsFalseWhileTheCallerTokenIsLive()
	{
		var completion = new TaskCompletionSource<SignatureHelpInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var host = new SignatureHelpTestHost { RequestSignatureHelpAsync = (_, _, _) => completion.Task };
		using SignatureHelpController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task<bool> request = controller.RequestAsync(5, cancellationToken: cancellation.Token);

		controller.Dismiss();
		completion.TrySetResult(CreateDefaultSignatureHelp());
		host.Dispatcher.PumpUntil(() => request.IsCompleted);

		Assert.IsFalse(request.GetAwaiter().GetResult());
		Assert.IsTrue(request.IsCompletedSuccessfully);
		Assert.IsEmpty(host.ShownSignatures);
	}

	[TestMethod]
	public void RequestAsync_DisposedWhileTheProviderWorks_ReportsFalseWhileTheCallerTokenIsLive()
	{
		var completion = new TaskCompletionSource<SignatureHelpInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var host = new SignatureHelpTestHost { RequestSignatureHelpAsync = (_, _, _) => completion.Task };
		SignatureHelpController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task<bool> request = controller.RequestAsync(5, cancellationToken: cancellation.Token);

		controller.Dispose();
		completion.TrySetResult(CreateDefaultSignatureHelp());
		host.Dispatcher.PumpUntil(() => request.IsCompleted);

		Assert.IsFalse(request.GetAwaiter().GetResult());
		Assert.IsTrue(request.IsCompletedSuccessfully);
		Assert.IsEmpty(host.ShownSignatures);
	}
}
