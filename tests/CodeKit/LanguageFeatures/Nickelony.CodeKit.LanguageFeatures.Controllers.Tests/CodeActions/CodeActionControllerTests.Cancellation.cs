using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.Testing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Covers the token of the caller: its cancellation propagates from a request and ends a run as
/// <see cref="CodeActionRunOutcome.Canceled"/>, while a request that a newer request, a cancellation of the in-flight request,
/// or the disposal ended stays contained.
/// </summary>
public sealed partial class CodeActionControllerTests
{
	[TestMethod]
	public void RequestAsync_CanceledByTheCallerWhileTheProviderWorks_CancelsTheTaskAndKeepsThePublishedState()
	{
		using var host = new CodeActionTestHost { RequestCodeActionsAsync = static (_, _) => CodeActionTestHost.OneItem() };
		using CodeActionController controller = host.CreateController();

		host.RunToCompletion(controller.RequestAsync());

		var completion = new TaskCompletionSource<IReadOnlyList<CodeAction>>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var cancellation = new CancellationTokenSource();

		host.RequestCodeActionsAsync = (_, _) => completion.Task;

		Task refresh = controller.RequestAsync(cancellation.Token);
		host.Dispatcher.PumpUntil(() => host.RequestTokens.Count == 2);

		cancellation.Cancel();

		// A provider that ignores the token answers anyway, and the canceled request publishes nothing.
		completion.SetResult([CodeActionTestHost.CreateItem("Late")]);
		host.Dispatcher.PumpUntil(() => refresh.IsCompleted);

		Assert.IsTrue(refresh.IsCanceled);
		Assert.IsTrue(host.RequestTokens[1].IsCancellationRequested);
		Assert.AreEqual("Fix it", controller.Actions.Single().Title);
	}

	[TestMethod]
	public void RequestAsync_CanceledBeforeTheCall_CancelsTheTaskAndLeavesTheRequestInFlightAlone()
	{
		using var host = new CodeActionTestHost();
		var completion = new TaskCompletionSource<IReadOnlyList<CodeAction>>(TaskCreationOptions.RunContinuationsAsynchronously);

		host.RequestCodeActionsAsync = (_, _) => completion.Task;

		using CodeActionController controller = host.CreateController();

		Task inFlight = controller.RequestAsync();
		host.Dispatcher.PumpUntil(() => host.RequestTokens.Count == 1);

		Task canceled = controller.RequestAsync(new CancellationToken(canceled: true));

		Assert.IsTrue(canceled.IsCanceled);
		Assert.HasCount(1, host.Requests);
		Assert.HasCount(1, host.Contexts);
		Assert.IsFalse(host.RequestTokens[0].IsCancellationRequested);

		completion.SetResult([CodeActionTestHost.CreateItem("Fix it")]);
		host.RunToCompletion(inFlight);

		Assert.IsTrue(controller.HasActions);
	}

	[TestMethod]
	public void RequestAsync_SupersededByANewerRequest_CompletesNormallyWhileTheCallerTokenIsLive()
	{
		using var host = new CodeActionTestHost();
		var first = new TaskCompletionSource<IReadOnlyList<CodeAction>>(TaskCreationOptions.RunContinuationsAsynchronously);

		int requestCount = 0;

		host.RequestCodeActionsAsync = (_, _) =>
			++requestCount == 1 ? first.Task : Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionTestHost.CreateItem("second")]);

		using CodeActionController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task older = controller.RequestAsync(cancellation.Token);
		host.Dispatcher.PumpUntil(() => host.RequestTokens.Count == 1);

		host.RunToCompletion(controller.RequestAsync());

		// The newer request canceled the token of the older one, which is not a cancellation of the caller's token.
		Assert.IsTrue(host.RequestTokens[0].IsCancellationRequested);

		first.SetResult([CodeActionTestHost.CreateItem("first")]);
		host.RunToCompletion(older);

		Assert.IsTrue(older.IsCompletedSuccessfully);
		Assert.AreEqual("second", controller.Actions.Single().Title);
	}

	[TestMethod]
	public void RequestAsync_CanceledByCancelInFlightRequest_CompletesNormallyWhileTheCallerTokenIsLive()
	{
		using var host = new CodeActionTestHost();
		var completion = new TaskCompletionSource<IReadOnlyList<CodeAction>>(TaskCreationOptions.RunContinuationsAsynchronously);

		host.RequestCodeActionsAsync = (_, _) => completion.Task;

		using CodeActionController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task request = controller.RequestAsync(cancellation.Token);
		host.Dispatcher.PumpUntil(() => host.RequestTokens.Count == 1);

		controller.CancelInFlightRequest();
		completion.SetResult([CodeActionTestHost.CreateItem("Fix it")]);
		host.RunToCompletion(request);

		Assert.IsTrue(request.IsCompletedSuccessfully);
		Assert.IsFalse(controller.HasActions);
	}

	[TestMethod]
	public void RequestAsync_DisposedWhileTheProviderWorks_CompletesNormallyWhileTheCallerTokenIsLive()
	{
		using var host = new CodeActionTestHost();
		var completion = new TaskCompletionSource<IReadOnlyList<CodeAction>>(TaskCreationOptions.RunContinuationsAsynchronously);

		host.RequestCodeActionsAsync = (_, _) => completion.Task;

		CodeActionController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		Task request = controller.RequestAsync(cancellation.Token);
		host.Dispatcher.PumpUntil(() => host.RequestTokens.Count == 1);

		controller.Dispose();
		completion.SetResult([CodeActionTestHost.CreateItem("Fix it")]);
		host.RunToCompletion(request);

		Assert.IsTrue(request.IsCompletedSuccessfully);
		Assert.IsFalse(controller.HasActions);
	}

	[TestMethod]
	public void RunAsync_CanceledBeforeTheCall_ReportsCanceledAndRunsNothing()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				Publish(host, controller, new CodeAction("Fix it", s_edit, command: s_command));

				Task<CodeActionRunOutcome> execution = controller.RunAsync(controller.Actions[0], new CancellationToken(canceled: true));

				host.RunToCompletion(execution);

				Assert.AreEqual(CodeActionRunOutcome.Canceled, execution.Result);
				Assert.IsEmpty(events);
				Assert.IsEmpty(provider.Ran);

				// The refused call did not mark the action as running, so the next call runs it.
				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, controller.Actions[0]));
			}
		}
	}

	[TestMethod]
	public void RunAsync_CanceledByTheCallerWhileTheProviderResolves_ReportsCanceledAndLogsNoFailure()
	{
		var logger = new RecordingLogger();

		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController(
			logger
		);

		using (host)
		{
			using (controller)
			{
				provider.Resolve = async (action, cancellationToken) =>
				{
					await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
					return action;
				};

				Publish(host, controller, new CodeAction("Add using", kind: "quickfix", data: "offer"));

				using var cancellation = new CancellationTokenSource();

				Task<CodeActionRunOutcome> execution = controller.RunAsync(controller.Actions[0], cancellation.Token);

				cancellation.Cancel();
				host.RunToCompletion(execution);

				Assert.AreEqual(CodeActionRunOutcome.Canceled, execution.Result);
				Assert.AreSequenceEqual(["resolve"], events);
				Assert.IsEmpty(host.Applied);
				Assert.IsEmpty(logger.Entries.Where(static entry => entry.EventId.Id is 1030 or 1031 or 1033));

				// The controller is not disposed, so another action still runs.
				provider.Resolve = static (action, _) => Task.FromResult(new CodeAction(action.Title, s_edit));

				Assert.AreEqual(CodeActionRunOutcome.Completed, Execute(host, controller, controller.Actions[0]));
			}
		}
	}

	[TestMethod]
	public void RunAsync_CanceledByTheCallerWhileTheHookRuns_ReportsCanceledAndRunsNoCommand()
	{
		(CodeActionTestHost host, ScriptedProvider provider, CodeActionController controller, List<string> events) = CreateResolvingController();

		using (host)
		{
			using (controller)
			{
				var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

				host.ApplyEditAsync = _ =>
				{
					events.Add("apply");
					return gate.Task;
				};

				Publish(host, controller, new CodeAction("Fix and clean", s_edit, command: s_command));

				using var cancellation = new CancellationTokenSource();

				Task<CodeActionRunOutcome> execution = controller.RunAsync(controller.Actions[0], cancellation.Token);

				host.Dispatcher.PumpUntil(() => host.ExecuteTokens.Count == 1);
				cancellation.Cancel();

				// The hook received the caller's token, linked with the lifetime's.
				Assert.IsTrue(host.ExecuteTokens[0].IsCancellationRequested);

				// A hook that ignores the token returns anyway, and the command of the canceled run does not start.
				gate.SetResult(true);
				host.RunToCompletion(execution);

				Assert.AreEqual(CodeActionRunOutcome.Canceled, execution.Result);
				Assert.AreSequenceEqual(["apply"], events);
				Assert.IsEmpty(provider.Ran);
			}
		}
	}
}
