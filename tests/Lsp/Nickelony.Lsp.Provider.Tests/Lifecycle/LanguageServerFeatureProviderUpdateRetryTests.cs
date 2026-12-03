using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the retry of an update that a recovery start skipped, against the calls the host makes while the retry waits.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderUpdateRetryTests
{
	private const string DidOpenMethod = "textDocument/didOpen";
	private const string DidChangeMethod = "textDocument/didChange";
	private const string DidSaveMethod = "textDocument/didSave";
	private const string DidCloseMethod = "textDocument/didClose";

	[TestMethod]
	public async Task MarkDocumentSaved_AfterAnUpdateThatTheRecoveryStartSkipped_ReachesTheServerAfterTheRetriedChange()
	{
		await using RetryScenario scenario = await RetryScenario.StartAsync(TestContext.CancellationToken);

		// The save is queued in the document's lane behind the update, which the parked change still holds back.
		scenario.Provider.MarkDocumentSaved(scenario.TrackedUri);

		await scenario.ReleaseParkedChangeAsync();
		await scenario.SettleStartAsync();

		Assert.IsTrue(await scenario.Client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.DefaultTimeout));

		string[] methods = [.. scenario.Client.GetSentMethodNames().Where(method => method is DidChangeMethod or DidSaveMethod)];

		Assert.AreSequenceEqual([DidChangeMethod, DidChangeMethod, DidSaveMethod], methods);
		Assert.AreEqual(RetryScenario.ThirdContent, scenario.LastChangedText());
	}

	[TestMethod]
	public async Task CloseDocument_QueuedBehindALaneOperationWhenTheRetryResumes_IsNotUndoneByTheRetry()
	{
		await using RetryScenario scenario = await RetryScenario.StartAsync(TestContext.CancellationToken);

		var laneParked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var laneRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Task? parkedOperation = null;

		// The retry resumes once the start settled. Before it reaches the lane, an operation parks the lane and the close queues behind it,
		// so the document is still tracked when the retry resumes and the close has not run.
		scenario.Provider.TestHooks.UpdateRetryObserver = _ =>
		{
			parkedOperation = scenario.Provider.Composition.Scheduler.EnqueuePerDocumentAsync(
				scenario.TrackedUri,

				async token =>
				{
					laneParked.SetResult();
					await laneRelease.Task.WaitAsync(token);

					return true;
				},

				CancellationToken.None
			);

			scenario.Provider.CloseDocument(scenario.TrackedUri);
		};

		await scenario.ReleaseParkedChangeAsync();
		await scenario.SettleStartAsync();
		await laneParked.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken);

		// The retry queues its update behind the close within a dispatcher turn of the observer returning.
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken);

		laneRelease.SetResult();
		await parkedOperation!;

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => scenario.TrackedCount(DidCloseMethod) == 1, TestPolling.DefaultTimeout));

		// The replay opened the document once more, and the closed document is not opened again by the retried update.
		Assert.IsFalse(await TestPolling.ForConditionAsync(() => scenario.TrackedCount(DidOpenMethod) > 2, TestPolling.AbsenceWindow));
		Assert.AreEqual(2, scenario.TrackedCount(DidOpenMethod));
	}

	public required TestContext TestContext { get; set; }

	/// <summary>
	/// Brings a provider to the point where an update is skipped by a recovery start and its retry waits
	/// for the held start.
	/// </summary>
	private sealed class RetryScenario : IAsyncDisposable
	{
		internal const string ThirdContent = "local tracked = 3";

		private readonly string _requestFilePath = TestPaths.Script("request.test");
		private readonly string _trackedUriText = new Uri(TestPaths.Script("tracked.test")).AbsoluteUri;

		private readonly TaskCompletionSource _retryWaits = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly CancellationToken _cancellationToken;

		private Task<HoverInformation?>? _hover;

		private RetryScenario(
			FakeStatefulLanguageServerClient client,
			LanguageServerFeatureProvider provider,
			DocumentUri trackedUri,
			CancellationToken cancellationToken
		)
		{
			Client = client;
			Provider = provider;
			TrackedUri = trackedUri;

			_cancellationToken = cancellationToken;
		}

		internal FakeStatefulLanguageServerClient Client { get; }

		internal LanguageServerFeatureProvider Provider { get; }

		internal DocumentUri TrackedUri { get; }

		/// <summary>
		/// Opens a document, parks its lane inside a change, and queues an update behind it while the connection
		/// is down.
		/// </summary>
		internal static async Task<RetryScenario> StartAsync(CancellationToken cancellationToken)
		{
			var client = new FakeStatefulLanguageServerClient
			{
				SupportsDidSave = true,
				TextDocumentSyncKind = TextDocumentSyncKind.Full,
				HoverResponse = JsonSerializer.SerializeToElement(new { contents = new { kind = "markdown", value = "Hover docs." } }),
			};

			LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);
			DocumentUri trackedUri = TestDocumentUris.Of(TestPaths.Script("tracked.test"));

			provider.OpenDocument(trackedUri, "local tracked = 1");
			Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

			client.BlockNextChangeNotification();
			provider.UpdateDocument(trackedUri, "local tracked = 2");
			Assert.IsTrue(await client.WaitForMethodCountAsync(DidChangeMethod, 1, TestPolling.DefaultTimeout));

			var startupFailed = new TaskCompletionSource<StartupFailure>(TaskCreationOptions.RunContinuationsAsynchronously);
			provider.StartupFailed += (_, eventArgs) => startupFailed.TrySetResult(eventArgs.Failure);

			client.IsReady = false;
			client.StartResult = false;

			provider.UpdateDocument(trackedUri, ThirdContent);

			await startupFailed.Task.WaitAsync(TestPolling.DefaultTimeout, cancellationToken);

			return new RetryScenario(client, provider, trackedUri, cancellationToken);
		}

		/// <summary>
		/// Holds the recovery start, releases the parked change so the update runs and is skipped,
		/// and waits until its retry reaches the held start.
		/// </summary>
		internal async Task ReleaseParkedChangeAsync()
		{
			Client.StartResult = true;
			Client.BlockNextEnsureStartedAsync();

			_hover = Provider.GetHoverAsync(
				filePath: _requestFilePath,
				documentText: "local request = 1",
				position: new TextPosition(0, 0),
				cancellationToken: _cancellationToken
			);

			await TestPolling.WaitForAsync(
				action: () => Task.FromResult(Client.StartCallCount),
				isSatisfied: startCallCount => startCallCount >= 3,
				timeout: TestPolling.DefaultTimeout,
				failureMessage: "The recovery startup was not started.",
				describeLastResult: startCallCount => $"StartCallCount={startCallCount}"
			);

			Provider.TestHooks.StartupLockWaitObserver = () => _retryWaits.TrySetResult();

			Client.ReleaseChangeNotification();

			await _retryWaits.Task.WaitAsync(TestPolling.DefaultTimeout, _cancellationToken);
		}

		/// <summary>Lets the held recovery start finish, which replays the document and lets the retry run.</summary>
		internal async Task SettleStartAsync()
		{
			Client.ReleaseEnsureStartedAsync();
			Assert.IsNotNull(await _hover!.WaitAsync(TestPolling.DefaultTimeout, _cancellationToken));
		}

		internal int TrackedCount(string method) => Client.GetNotificationParameters(method).Count(IsTracked);

		internal string LastChangedText()
		{
			JsonElement last = Client.GetNotificationParameters(DidChangeMethod).Last(IsTracked);
			return last.GetProperty("contentChanges")[0].GetProperty("text").GetString()!;
		}

		private bool IsTracked(JsonElement parameters) => parameters.GetProperty("textDocument").GetProperty("uri").GetString() == _trackedUriText;

		public ValueTask DisposeAsync()
		{
			Provider.Dispose();
			Client.Dispose();

			return ValueTask.CompletedTask;
		}
	}
}
