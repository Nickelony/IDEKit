using Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;
using Nickelony.CodeKit.LanguageFeatures.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Covers the token of the caller: its cancellation propagates from a request and makes no display decision, while a request that
/// a newer evaluation, a cancellation of the request in flight, or the disposal ended stays contained.
/// </summary>
public sealed partial class HoverControllerTests
{
	[TestMethod]
	public void RequestAsync_CanceledByTheCallerWhileTheProviderWorks_CancelsTheTaskAndMakesNoDisplayDecision()
	{
		var completion = new TaskCompletionSource<HoverInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var host = new HoverTestHost { RequestHoverAsync = (_, _) => completion.Task };
		using HoverController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task hoverTask = controller.RequestAsync(cancellation.Token);

		cancellation.Cancel();

		Assert.IsTrue(host.RequestTokens[0].IsCancellationRequested);

		// A provider that ignores the token answers anyway, and the canceled request shows nothing.
		completion.TrySetResult(new HoverInformation("hover") { SymbolName = "symbol" });
		host.Dispatcher.PumpUntil(() => hoverTask.IsCompleted);

		Assert.IsTrue(hoverTask.IsCanceled);
		Assert.IsEmpty(host.DisplayCalls);
	}

	[TestMethod]
	public void RequestAsync_CanceledBeforeTheCall_CancelsTheTaskAndLeavesTheRequestInFlightAlone()
	{
		var completion = new TaskCompletionSource<HoverInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var host = new HoverTestHost { RequestHoverAsync = (_, _) => completion.Task };
		using HoverController controller = host.CreateController();

		Task inFlight = controller.RequestAsync();
		Task canceled = controller.RequestAsync(new CancellationToken(canceled: true));

		Assert.IsTrue(canceled.IsCanceled);
		Assert.HasCount(1, host.RequestTokens);
		Assert.IsFalse(host.RequestTokens[0].IsCancellationRequested);
		Assert.IsEmpty(host.DisplayCalls);

		completion.TrySetResult(new HoverInformation("hover") { SymbolName = "symbol" });
		host.Dispatcher.PumpUntil(() => inFlight.IsCompleted);
		inFlight.GetAwaiter().GetResult();

		Assert.HasCount(1, host.DisplayCalls);
	}

	[TestMethod]
	public void RequestAsync_SupersededByANewerEvaluation_CompletesNormallyWhileTheCallerTokenIsLive()
	{
		var completion = new TaskCompletionSource<HoverInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		int requestCount = 0;

		using var host = new HoverTestHost
		{
			RequestHoverAsync = (_, _) =>
				++requestCount == 1 ? completion.Task : Task.FromResult<HoverInformation?>(new HoverInformation("newer") { SymbolName = "symbol" }),
		};

		using HoverController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task older = controller.RequestAsync(cancellation.Token);
		Task newer = controller.RequestAsync();

		host.Dispatcher.PumpUntil(() => newer.IsCompleted);
		newer.GetAwaiter().GetResult();

		// The newer evaluation canceled the token of the older one, which is not a cancellation of the caller's token.
		Assert.IsTrue(host.RequestTokens[0].IsCancellationRequested);

		completion.TrySetResult(new HoverInformation("older") { SymbolName = "symbol" });
		host.Dispatcher.PumpUntil(() => older.IsCompleted);
		older.GetAwaiter().GetResult();

		Assert.IsTrue(older.IsCompletedSuccessfully);
		Assert.AreEqual("newer", Assert.ContainsSingle(host.DisplayCalls).HoverInfo?.Content);
	}

	[TestMethod]
	public void RequestAsync_CanceledByCancelInFlightRequest_CompletesNormallyWhileTheCallerTokenIsLive()
	{
		var completion = new TaskCompletionSource<HoverInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var host = new HoverTestHost { RequestHoverAsync = (_, _) => completion.Task };
		using HoverController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task hoverTask = controller.RequestAsync(cancellation.Token);

		controller.CancelInFlightRequest();
		completion.TrySetResult(new HoverInformation("hover") { SymbolName = "symbol" });
		host.Dispatcher.PumpUntil(() => hoverTask.IsCompleted);
		hoverTask.GetAwaiter().GetResult();

		Assert.IsTrue(hoverTask.IsCompletedSuccessfully);
		Assert.IsEmpty(host.DisplayCalls);
	}

	[TestMethod]
	public void RequestAsync_DisposedWhileTheProviderWorks_CompletesNormallyWhileTheCallerTokenIsLive()
	{
		var completion = new TaskCompletionSource<HoverInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var host = new HoverTestHost { RequestHoverAsync = (_, _) => completion.Task };
		HoverController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task hoverTask = controller.RequestAsync(cancellation.Token);

		controller.Dispose();
		completion.TrySetResult(new HoverInformation("hover") { SymbolName = "symbol" });
		host.Dispatcher.PumpUntil(() => hoverTask.IsCompleted);
		hoverTask.GetAwaiter().GetResult();

		Assert.IsTrue(hoverTask.IsCompletedSuccessfully);
		Assert.IsEmpty(host.DisplayCalls);
	}
}
