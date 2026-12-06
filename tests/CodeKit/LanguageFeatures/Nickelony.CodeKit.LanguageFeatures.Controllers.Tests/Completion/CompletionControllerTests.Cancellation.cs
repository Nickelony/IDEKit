using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Covers the token of the caller: its cancellation propagates from a request, while a request that a newer request,
/// a cancellation of the request in flight, or the disposal ended stays contained and reports <see langword="false"/>.
/// </summary>
public sealed partial class CompletionControllerTests
{
	[TestMethod]
	public void RequestAsync_CanceledByTheCallerWhileTheProviderWorks_CancelsTheTaskAndPresentsNothing()
	{
		using var host = new CompletionControllerTestHost(text: "sample");
		using CompletionController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		var answer = new CompletionControllerTestHost.GatedAnswer("sample");

		host.Provider.Answer = answer.AnswerAsync;

		Task<bool> request = controller.RequestAsync(cancellationToken: cancellation.Token);

		host.Dispatcher.PumpUntil(() => answer.Started.IsCompleted);
		cancellation.Cancel();

		Assert.IsTrue(answer.Token.IsCancellationRequested);

		// A provider that ignores the token answers anyway, and the canceled request presents nothing.
		answer.Release();
		host.Dispatcher.PumpUntil(() => request.IsCompleted);

		Assert.IsTrue(request.IsCanceled);
		Assert.IsEmpty(host.Presenter.Applied);
		Assert.IsEmpty(host.Logger.Entries);
	}

	[TestMethod]
	public void RequestAsync_CanceledBeforeTheCall_CancelsTheTaskAndLeavesTheRequestInFlightAlone()
	{
		using var host = new CompletionControllerTestHost(text: "sample");
		using CompletionController controller = host.CreateController();

		var answer = new CompletionControllerTestHost.GatedAnswer("sample");

		host.Provider.Answer = answer.AnswerAsync;

		Task<bool> inFlight = controller.RequestAsync();

		host.Dispatcher.PumpUntil(() => answer.Started.IsCompleted);

		Task<bool> canceled = controller.RequestAsync(cancellationToken: new CancellationToken(canceled: true));

		Assert.IsTrue(canceled.IsCanceled);
		Assert.HasCount(1, host.Provider.Requests);
		Assert.IsFalse(answer.Token.IsCancellationRequested);

		answer.Release();

		Assert.IsTrue(host.RunToCompletion(inFlight));
		Assert.HasCount(1, host.Presenter.Applied);
	}

	[TestMethod]
	public void RequestAsync_SupersededByANewerRequest_ReportsFalseWhileTheCallerTokenIsLive()
	{
		using var host = new CompletionControllerTestHost(text: "sample");
		using CompletionController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		var first = new CompletionControllerTestHost.GatedAnswer("stale");

		host.Provider.Answer = first.AnswerAsync;

		Task<bool> older = controller.RequestAsync(cancellationToken: cancellation.Token);

		host.Dispatcher.PumpUntil(() => first.Started.IsCompleted);

		host.Provider.Answer = (_, _) => Task.FromResult<IReadOnlyList<CompletionItem>>([new CompletionItem("sample")]);

		Assert.IsTrue(host.RunToCompletion(controller.RequestAsync()));

		// The newer request canceled the token of the older one, which is not a cancellation of the caller's token.
		Assert.IsTrue(first.Token.IsCancellationRequested);

		first.Release();

		Assert.IsFalse(host.RunToCompletion(older));
		Assert.IsTrue(older.IsCompletedSuccessfully);
	}

	[TestMethod]
	public void RequestAsync_CanceledByCancelInFlightRequest_ReportsFalseWhileTheCallerTokenIsLive()
	{
		using var host = new CompletionControllerTestHost(text: "sample");
		using CompletionController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		var answer = new CompletionControllerTestHost.GatedAnswer("sample");

		host.Provider.Answer = answer.AnswerAsync;

		Task<bool> request = controller.RequestAsync(cancellationToken: cancellation.Token);

		host.Dispatcher.PumpUntil(() => answer.Started.IsCompleted);
		controller.CancelInFlightRequest();
		answer.Release();

		Assert.IsFalse(host.RunToCompletion(request));
		Assert.IsTrue(request.IsCompletedSuccessfully);
		Assert.IsEmpty(host.Presenter.Applied);
	}

	[TestMethod]
	public void RequestAsync_DisposedWhileTheProviderWorks_ReportsFalseWhileTheCallerTokenIsLive()
	{
		using var host = new CompletionControllerTestHost(text: "sample");
		CompletionController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		var answer = new CompletionControllerTestHost.GatedAnswer("sample");

		host.Provider.Answer = answer.AnswerAsync;

		Task<bool> request = controller.RequestAsync(cancellationToken: cancellation.Token);

		host.Dispatcher.PumpUntil(() => answer.Started.IsCompleted);
		controller.Dispose();
		answer.Release();

		Assert.IsFalse(host.RunToCompletion(request));
		Assert.IsTrue(request.IsCompletedSuccessfully);
		Assert.IsEmpty(host.Presenter.Applied);
	}
}
