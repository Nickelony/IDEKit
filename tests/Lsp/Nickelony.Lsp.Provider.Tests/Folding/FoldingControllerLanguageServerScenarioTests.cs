using System.Collections.Concurrent;
using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Drives a folding controller over the language-server provider, so a request that fails shows what the editor keeps:
/// the folds on show stay, where an answer that holds no range removes them.
/// </summary>
[TestClass]
public sealed class FoldingControllerLanguageServerScenarioTests
{
	private const string Text = "function f()\n  return 1\nend\n";
	private const int RequestFailureEventId = 1060;

	private static readonly JsonElement s_oneRange = JsonSerializer.SerializeToElement(
		new object[]
		{
			new
			{
				startLine = 0,
				endLine = 2,
				kind = "region",
			},
		}
	);

	private static readonly JsonElement s_noRange = JsonSerializer.SerializeToElement(Array.Empty<object>());

	[TestMethod]
	public async Task ARequestTheServerRejects_KeepsTheFoldsOnShow()
	{
		using var host = new FoldingTestHost();
		await host.StartAsync();

		host.Client.FoldingRangeHandler = static (_, _) =>
			Task.FromException<JsonElement>(new LanguageServerResponseErrorException(-32603, "The server failed.", innerException: null));

		host.AskAgain();

		await host.WaitForRequestsAsync(2);
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.HasCount(1, host.Shown);
		Assert.IsEmpty(host.Logger.Entries);
	}

	[TestMethod]
	public async Task ARequestThatTimesOut_KeepsTheFoldsOnShow()
	{
		using var host = new FoldingTestHost();
		await host.StartAsync();

		var timedOut = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		host.Client.FoldingRangeHandler = async (_, token) =>
		{
			try
			{
				await Task.Delay(Timeout.Infinite, token);
			}
			catch (OperationCanceledException)
			{
				timedOut.TrySetResult();
				throw;
			}

			return s_noRange;
		};

		host.AskAgain();

		await timedOut.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.HasCount(1, host.Shown);
		Assert.IsEmpty(host.Logger.Entries);
	}

	[TestMethod]
	public async Task ARequestThatARestartCutsOff_KeepsTheFoldsOnShow()
	{
		using var host = new FoldingTestHost();
		await host.StartAsync();

		// The connection changes under the request and again under its one retry, so the provider gives up with its fallback.
		host.Client.ConnectionChangedRequestFailuresRemaining = 2;

		host.AskAgain();

		await host.WaitForRequestsAsync(3);
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		Assert.HasCount(1, host.Shown);
		Assert.IsEmpty(host.Logger.Entries);
	}

	[TestMethod]
	public async Task ARequestThatThrows_KeepsTheFoldsOnShow_AndIsLogged()
	{
		using var host = new FoldingTestHost();
		await host.StartAsync();

		host.Client.ThrowInvalidOperationOnNextRequestMethod = "textDocument/foldingRange";

		host.AskAgain();

		await TestPolling.UntilAsync(
			() => host.Logger.Entries.Any(entry => entry.EventId.Id == RequestFailureEventId),
			TestPolling.DefaultTimeout,
			"The controller did not log the failed request."
		);

		Assert.HasCount(1, host.Shown);
	}

	[TestMethod]
	public async Task AnAnswerThatHoldsNoRange_RemovesTheFoldsOnShow()
	{
		using var host = new FoldingTestHost();
		await host.StartAsync();

		host.Client.FoldingRangeResponse = s_noRange;

		host.AskAgain();
		await TestPolling.UntilAsync(() => host.Shown.Count == 2, TestPolling.DefaultTimeout, "The server's empty answer was not shown.");

		Assert.IsEmpty(host.Shown.Last());
	}

	public required TestContext TestContext { get; set; }

	/// <summary>
	/// A folding controller over a provider over a fake server, which has answered one range once the test host
	/// has started.
	/// </summary>
	private sealed class FoldingTestHost : IDisposable
	{
		private readonly FakeUiDispatcher _dispatcher = new();
		private readonly ConcurrentQueue<IReadOnlyList<FoldPlan>> _shown = new();

		private FoldingController? _controller;

		internal FoldingTestHost()
		{
			Client = new FakeStatefulLanguageServerClient { FoldingRangeResponse = s_oneRange };

			Provider = TestProviders.Create(
				[TestPaths.Root],
				Client,

				options: LanguageServerFeatureProviderOptions.Default with
				{
					RequestTimeout = TimeSpan.FromMilliseconds(100.0),
				}
			);
		}

		internal FakeStatefulLanguageServerClient Client { get; }

		internal LanguageServerFeatureProvider Provider { get; }

		internal RecordingLogger Logger { get; } = new();

		internal IReadOnlyCollection<IReadOnlyList<FoldPlan>> Shown => _shown;

		/// <summary>Creates the controller and waits for the fold of the first answer.</summary>
		internal async Task StartAsync()
		{
			string filePath = TestPaths.Script("folding.test");
			var hooks = new FoldingControllerHooks(GetText: static () => Text, ShowFolds: _shown.Enqueue);

			_controller = new FoldingController(documentUri: TestDocumentUris.Of(filePath), Provider, hooks, dispatcher: _dispatcher, logger: Logger);

			await TestPolling.UntilAsync(() => _shown.Count == 1, TestPolling.DefaultTimeout, "The first answer was not shown.");
		}

		/// <summary>
		/// Reports an edit and lets the settle delay pass, so the controller asks the provider again.
		/// </summary>
		internal void AskAgain()
		{
			Assert.IsNotNull(_controller);

			_controller.HandleTextChanged();
			_dispatcher.RunPending();
		}

		internal Task WaitForRequestsAsync(int count)
		{
			return TestPolling.UntilAsync(
				() => Client.GetSentMethodCount("textDocument/foldingRange") >= count,
				TestPolling.DefaultTimeout,
				$"The server did not receive {count} folding-range requests."
			);
		}

		public void Dispose()
		{
			_controller?.Dispose();
			Provider.Dispose();
			Logger.Dispose();
		}
	}
}
