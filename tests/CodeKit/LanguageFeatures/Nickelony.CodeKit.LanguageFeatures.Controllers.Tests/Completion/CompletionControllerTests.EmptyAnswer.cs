using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

public sealed partial class CompletionControllerTests
{
	[TestMethod]
	public void RequestAsync_EmptyAnswerWithTheDefaultOptions_ClosesTheShownPopupWithACloseDecision()
	{
		using var host = new CompletionControllerTestHost(text: "sample");
		using CompletionController controller = host.CreateController();

		host.Presenter.IsListVisible = true;

		Assert.IsFalse(host.RunToCompletion(controller.RequestAsync()));

		// A dismissal ends the session and cancels the request that newer typing scheduled, which an empty answer must not do.
		Assert.IsEmpty(host.Presenter.DismissThreadIds);
		Assert.AreEqual(CompletionSessionDirective.Close, Assert.ContainsSingle(host.Presenter.Applied));
		Assert.AreSequenceEqual([host.Dispatcher.OwnerThreadId], host.Presenter.ApplyThreadIds);
		Assert.IsFalse(controller.CurrentPresentation.IsListVisible);
	}

	[TestMethod]
	public void RequestAsync_EmptyAnswerWithNoPopupShown_ClosesNothing()
	{
		using var host = new CompletionControllerTestHost(text: "sample");
		using CompletionController controller = host.CreateController();

		Assert.IsFalse(host.RunToCompletion(controller.RequestAsync()));
		Assert.IsEmpty(host.Presenter.DismissThreadIds);
		Assert.IsEmpty(host.Presenter.Applied);
	}

	[TestMethod]
	public void RequestAsync_EmptyAnswerWithClosesOnEmptyAnswerOff_LeavesThePopup()
	{
		using var host = new CompletionControllerTestHost(text: "sample")
		{
			Options = CompletionControllerOptions.Default with
			{
				RequestDebounceDelay = CompletionControllerTestHost.s_debounceDelay,
				ClosesOnEmptyAnswer = false,
			},
		};

		using CompletionController controller = host.CreateController();

		host.Presenter.IsListVisible = true;

		Assert.IsFalse(host.RunToCompletion(controller.RequestAsync()));
		Assert.IsEmpty(host.Presenter.DismissThreadIds);
		Assert.IsTrue(controller.CurrentPresentation.IsListVisible);
	}

	[TestMethod]
	public void RequestAsync_ThrowingProvider_LeavesTheShownPopup()
	{
		using var host = new CompletionControllerTestHost(text: "sample");

		host.Provider.Answer = (_, _) => throw new InvalidOperationException("Completion provider failed.");

		using CompletionController controller = host.CreateController();

		host.Presenter.IsListVisible = true;

		Assert.IsFalse(host.RunToCompletion(controller.RequestAsync()));
		Assert.IsEmpty(host.Presenter.DismissThreadIds);
		Assert.IsTrue(controller.CurrentPresentation.IsListVisible);
	}

	[TestMethod]
	public void RequestAsync_CanceledRequest_LeavesTheShownPopup()
	{
		using var host = new CompletionControllerTestHost(text: "sample");
		using CompletionController controller = host.CreateController();

		var answer = new CompletionControllerTestHost.GatedAnswer();

		host.Provider.Answer = answer.AnswerAsync;
		host.Presenter.IsListVisible = true;

		Task<bool> request = controller.RequestAsync();

		host.Dispatcher.PumpUntil(() => answer.Started.IsCompleted);
		controller.CancelInFlightRequest();
		answer.Release();

		Assert.IsFalse(host.RunToCompletion(request));
		Assert.IsEmpty(host.Presenter.DismissThreadIds);
		Assert.IsTrue(controller.CurrentPresentation.IsListVisible);
	}

	[TestMethod]
	public void RequestAsync_SupersededEmptyAnswer_LeavesTheShownPopup()
	{
		using var host = new CompletionControllerTestHost(text: "sample");
		using CompletionController controller = host.CreateController();

		var first = new CompletionControllerTestHost.GatedAnswer();

		host.Provider.Answer = first.AnswerAsync;
		host.Presenter.IsListVisible = true;

		Task<bool> firstRequest = controller.RequestAsync();

		host.Dispatcher.PumpUntil(() => first.Started.IsCompleted);

		// The newer request answers with items, so the popup shown at the end belongs to it and the older empty answer must not close it.
		host.Provider.Answer = (_, _) => Task.FromResult<IReadOnlyList<CompletionItem>>([new CompletionItem("sample")]);

		Assert.IsTrue(host.RunToCompletion(controller.RequestAsync()));

		first.Release();
		host.Dispatcher.PumpUntil(() => firstRequest.IsCompleted);

		Assert.IsFalse(firstRequest.GetAwaiter().GetResult());
		Assert.IsEmpty(host.Presenter.DismissThreadIds);
		Assert.IsTrue(controller.CurrentPresentation.IsListVisible);
	}

	[TestMethod]
	public void RequestAsync_AnswerTheWordFilteredOut_LeavesTheShownPopup()
	{
		using var host = new CompletionControllerTestHost(text: "zzz");

		host.Provider = ScriptedCompletionProvider.Answering("alpha");

		using CompletionController controller = host.CreateController();

		host.Presenter.IsListVisible = true;

		Assert.IsFalse(host.RunToCompletion(controller.RequestAsync()));
		Assert.HasCount(1, host.Presenter.Applied);
		Assert.IsTrue(host.Presenter.Applied[0].AllItemsFilteredOut);
		Assert.IsEmpty(host.Presenter.DismissThreadIds);
		Assert.IsTrue(controller.CurrentPresentation.IsListVisible);
	}
}
