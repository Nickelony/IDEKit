using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the cap on the restarts of a server that starts and then dies again and again.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderRestartLimitTests
{
	[TestMethod]
	public async Task AServerThatDiesAfterEveryStart_IsStartedNoMoreOnceTheRestartLimitIsSpent()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, new FakeTimeProvider(), maxRestarts: 2);

		var failures = new List<StartupFailedEventArgs>();
		provider.StartupFailed += (_, eventArgs) => failures.Add(eventArgs);

		for (int attempt = 0; attempt < 6; attempt++)
		{
			await RequestAsync(provider).ConfigureAwait(false);
			client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		}

		// The first start is no restart, so a limit of two allows three starts.
		Assert.AreEqual(3, client.StartCallCount);
		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);

		StartupFailure failure = Assert.ContainsSingle(failures).Failure;

		Assert.AreEqual(ProviderFailureCodes.RestartLimitReached, failure.Code);
		Assert.IsTrue(failure.IsPersistent);

		// The message tells the host about the restarts, not about a start that failed.
		Assert.AreNotEqual(notExpected: TestProviders.Profile.PersistentStartupFailureMessage, actual: failure.Message);
		Assert.Contains("restart", failure.Message);
	}

	[TestMethod]
	public async Task TheRestartLimitReport_HasItsOwnMessageOptionAndIgnoresThePersistentMessageOfTheProfile()
	{
		using var client = new FakeStatefulLanguageServerClient();

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootFolderPaths: [TestPaths.Root],
			client,
			options: new LanguageServerFeatureProviderOptions { MaxServerRestarts = 1 },

			profile: TestProviders.Profile with
			{
				PersistentStartupFailureMessage = "The persistent message of the profile.",
				RestartLimitReachedFailureMessage = "The server was restarted too often.",
			},

			timeProvider: new FakeTimeProvider()
		);

		var failures = new List<StartupFailedEventArgs>();
		provider.StartupFailed += (_, eventArgs) => failures.Add(eventArgs);

		for (int attempt = 0; attempt < 4; attempt++)
		{
			await RequestAsync(provider).ConfigureAwait(false);
			client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		}

		StartupFailure failure = Assert.ContainsSingle(failures).Failure;

		Assert.AreEqual(ProviderFailureCodes.RestartLimitReached, failure.Code);
		Assert.AreEqual("The server was restarted too often.", failure.Message);
	}

	[TestMethod]
	public async Task AServerThatDiesAfterEveryStart_HasItsSessionEndedOnceTheRestartLimitIsSpent()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, new FakeTimeProvider(), maxRestarts: 1);

		for (int attempt = 0; attempt < 2; attempt++)
		{
			await RequestAsync(provider).ConfigureAwait(false);
			client.RaiseConnectionUnavailable(client.ConnectionGeneration);

			Assert.AreEqual(0, client.StopCallCount, "A start that the budget admits leaves the client alone.");
		}

		// The third start is refused. The client keeps the last session until a start replaces it, so only stopping the client ends its process,
		// and the client stays usable for a restart on request.
		await RequestAsync(provider).ConfigureAwait(false);

		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.AreEqual(1, client.StopCallCount);
		Assert.AreEqual(0, client.DisposeCallCount);
	}

	[TestMethod]
	public async Task OnceTheRestartLimitEndedTheSession_TheMembersThatReachTheClientReturnTheirFallback()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, new FakeTimeProvider(), maxRestarts: 1);

		for (int attempt = 0; attempt < 3; attempt++)
		{
			await RequestAsync(provider).ConfigureAwait(false);
			client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		}

		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.AreEqual(1, client.StopCallCount);

		// The provider gave up on the session, so the members must not forward to the client.
		Assert.AreEqual(
			WorkspaceFolderChangeOutcome.Unavailable,
			await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, TestContext.CancellationToken).ConfigureAwait(false)
		);

		Assert.AreEqual(
			WorkspaceFolderChangeOutcome.Unavailable,
			await provider.RemoveWorkspaceFolderAsync(TestPaths.Root, TestContext.CancellationToken).ConfigureAwait(false)
		);

		await provider.SetTraceAsync(ServerTraceMode.Verbose, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNull(await RequestAsync(provider).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task RestartServerAsync_AfterTheRestartLimitIsSpent_StartsTheServerAndServesRequestsAgain()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, new FakeTimeProvider(), maxRestarts: 1);

		for (int attempt = 0; attempt < 3; attempt++)
		{
			await RequestAsync(provider).ConfigureAwait(false);
			client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		}

		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.IsNull(await RequestAsync(provider).ConfigureAwait(false));

		bool restarted = await provider.RestartServerAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(restarted);
		Assert.AreEqual(LanguageServerFeatureProviderState.Ready, provider.State);
		Assert.IsTrue(provider.IsAvailable);
		Assert.AreEqual(3, client.StartCallCount, "The first start, the one restart the limit allowed, and the restart on request run.");

		await AssertServesARequestAsync(client, provider).ConfigureAwait(false);
		Assert.AreEqual(0, client.DisposeCallCount);
	}

	[TestMethod]
	public async Task RestartServerAsync_AfterTheRestartLimitIsSpent_AppliesTheLimitAgainToTheNewServer()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, new FakeTimeProvider(), maxRestarts: 1);

		var failures = new List<StartupFailedEventArgs>();
		provider.StartupFailed += (_, eventArgs) => failures.Add(eventArgs);

		for (int attempt = 0; attempt < 3; attempt++)
		{
			await RequestAsync(provider).ConfigureAwait(false);
			client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		}

		Assert.IsTrue(await provider.RestartServerAsync(TestContext.CancellationToken).ConfigureAwait(false));

		// The restart on request is recorded, so the new server may not die more than the limit of one before the limit is spent again.
		client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		await RequestAsync(provider).ConfigureAwait(false);
		client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		await RequestAsync(provider).ConfigureAwait(false);

		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.HasCount(2, failures, "The failure is reported again after the restart on request, because the restart cleared the report.");
		Assert.AreEqual(ProviderFailureCodes.RestartLimitReached, failures[1].Failure.Code);
	}

	[TestMethod]
	public async Task RestartServerAsync_AfterTheStartFailuresReachedTheThreshold_StartsTheServerOnceItCanStart()
	{
		using var client = new FakeStatefulLanguageServerClient { StartResult = false };

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootFolderPaths: [TestPaths.Root],
			client,
			options: new LanguageServerFeatureProviderOptions { MaxConsecutiveStartupFailures = 2 }
		);

		for (int attempt = 0; attempt < 4; attempt++)
			await RequestAsync(provider).ConfigureAwait(false);

		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.AreEqual(2, client.StartCallCount, "The latch stopped the starts after the second failure.");

		client.StartResult = true;

		Assert.IsTrue(await provider.RestartServerAsync(TestContext.CancellationToken).ConfigureAwait(false));
		Assert.AreEqual(LanguageServerFeatureProviderState.Ready, provider.State);

		await AssertServesARequestAsync(client, provider).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RestartServerAsync_WhenTheServerStillDoesNotStart_ReportsTheFailureAgainAndReturnsFalse()
	{
		using var client = new FakeStatefulLanguageServerClient { StartResult = false };

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootFolderPaths: [TestPaths.Root],
			client,
			options: new LanguageServerFeatureProviderOptions { MaxConsecutiveStartupFailures = 1 }
		);

		var failures = new List<StartupFailedEventArgs>();
		provider.StartupFailed += (_, eventArgs) => failures.Add(eventArgs);

		await RequestAsync(provider).ConfigureAwait(false);

		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.HasCount(1, failures);

		Assert.IsFalse(await provider.RestartServerAsync(TestContext.CancellationToken).ConfigureAwait(false));
		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.HasCount(2, failures);
	}

	[TestMethod]
	public async Task RestartServerAsync_OnAReadyProvider_EndsTheSessionAndOpensTheTrackedDocumentsOnTheNewOne()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, new FakeTimeProvider(), maxRestarts: 3);

		DocumentUri document = TestDocumentUris.Of(TestPaths.Script("restart.lua"));

		provider.OpenDocument(document, "local x = 1");

		// The open runs in the background on the lane of its own document, so a request about another document does not wait for it, and
		// the restart replays only a document that the open already tracked.
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		await AssertServesARequestAsync(client, provider).ConfigureAwait(false);

		long firstGeneration = client.ConnectionGeneration;
		int opensBefore = client.GetSentMethodCount("textDocument/didOpen");

		Assert.IsTrue(await provider.RestartServerAsync(TestContext.CancellationToken).ConfigureAwait(false));

		Assert.AreEqual(1, client.StopCallCount);
		Assert.AreEqual(firstGeneration + 1, client.ConnectionGeneration);
		Assert.AreEqual(opensBefore + 1, client.GetSentMethodCount("textDocument/didOpen"), "The tracked document is opened on the new session.");
		Assert.AreEqual(LanguageServerFeatureProviderState.Ready, provider.State);
	}

	[TestMethod]
	public async Task RestartServerAsync_WhileADocumentOpenWaitsForTheStart_LeavesTheDocumentMirroredOnTheNewSession()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, new FakeTimeProvider(), maxRestarts: 3);

		string path = TestPaths.Script("restart.lua");

		client.BlockNextEnsureStartedAsync();
		provider.OpenDocument(TestDocumentUris.Of(path), "local x = 1");

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => client.StartCallCount == 1, TestPolling.DefaultTimeout));

		Task<bool> restart = provider.RestartServerAsync(TestContext.CancellationToken);

		client.ReleaseEnsureStartedAsync();

		Assert.IsTrue(await restart.ConfigureAwait(false));

		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		// A document that the server holds takes a change, and a document that no session was told of would be opened again instead.
		provider.UpdateDocument(TestDocumentUris.Of(path), "local x = 2");

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didChange", 1, TestPolling.DefaultTimeout));
		Assert.IsNotNull(provider.GetTrackedSnapshot(path));
		Assert.AreEqual(LanguageServerFeatureProviderState.Ready, provider.State);
	}

	[TestMethod]
	public async Task RestartServerAsync_AfterDisposal_ReturnsFalseAndStartsNothing()
	{
		using var client = new FakeStatefulLanguageServerClient();
		LanguageServerFeatureProvider provider = CreateProvider(client, new FakeTimeProvider(), maxRestarts: 3);

		provider.Dispose();

		Assert.IsFalse(await provider.RestartServerAsync(TestContext.CancellationToken).ConfigureAwait(false));
		Assert.AreEqual(0, client.StartCallCount);
	}

	private static LanguageServerFeatureProvider CreateTimeoutProvider(FakeStatefulLanguageServerClient client, int maxRestarts)
	{
		return TestProviders.Create(
			workspaceRootFolderPaths: [TestPaths.Root],
			client,

			options: new LanguageServerFeatureProviderOptions
			{
				MaxServerRestarts = maxRestarts,
				RequestTimeout = TimeSpan.FromMilliseconds(100),
				RequestTimeoutRestartThreshold = 1,
			}
		);
	}

	[TestMethod]
	public async Task AServerThatTimesOutAfterEveryStart_IsStartedAgainUntilTheTimeoutRestartLimitIsSpent()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateTimeoutProvider(client, maxRestarts: 1);

		var failures = new List<StartupFailedEventArgs>();
		provider.StartupFailed += (_, eventArgs) => failures.Add(eventArgs);

		// Each request times out on its connection, and the provider ends that session on its own account. Those restarts have a limit of their
		// own, so a server that stays slow ends in the failed state instead of being restarted without end.
		for (int attempt = 0; attempt < 4; attempt++)
		{
			client.TimedOutHoverRequestsRemaining = 1;
			await RequestAsync(provider).ConfigureAwait(false);
		}

		Assert.AreEqual(2, client.StartCallCount, "The first start and the one timeout restart that the limit allows run.");
		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.AreEqual(1, client.StopCallCount, "The refusal ends the session that the timeouts left.");

		StartupFailure failure = Assert.ContainsSingle(failures).Failure;

		Assert.AreEqual(ProviderFailureCodes.RestartLimitReached, failure.Code);
		Assert.IsTrue(failure.IsPersistent);
		Assert.Contains("timed out", failure.Message);
	}

	[TestMethod]
	public async Task RestartServerAsync_AfterTheTimeoutRestartLimitIsSpent_StartsTheServerAndServesRequestsAgain()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateTimeoutProvider(client, maxRestarts: 1);

		for (int attempt = 0; attempt < 3; attempt++)
		{
			client.TimedOutHoverRequestsRemaining = 1;
			await RequestAsync(provider).ConfigureAwait(false);
		}

		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);

		Assert.IsTrue(await provider.RestartServerAsync(TestContext.CancellationToken).ConfigureAwait(false));
		Assert.AreEqual(LanguageServerFeatureProviderState.Ready, provider.State);

		await AssertServesARequestAsync(client, provider).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task TheRestartsOfAServerThatDiedAndOfAServerThatTimedOut_AreCountedApart()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateTimeoutProvider(client, maxRestarts: 1);

		// The first start, then a timeout restart that spends the limit of the timeout restarts.
		client.TimedOutHoverRequestsRemaining = 1;

		await RequestAsync(provider).ConfigureAwait(false);
		await RequestAsync(provider).ConfigureAwait(false);

		Assert.AreEqual(2, client.StartCallCount);

		// A crash is a restart of the other kind, whose limit is still free.
		client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		await RequestAsync(provider).ConfigureAwait(false);

		Assert.AreEqual(3, client.StartCallCount);
		Assert.AreNotEqual(LanguageServerFeatureProviderState.Failed, provider.State);
	}

	[TestMethod]
	public async Task AServerThatDiesOutsideTheRestartWindow_IsStartedAgainEveryTime()
	{
		using var client = new FakeStatefulLanguageServerClient();
		var time = new FakeTimeProvider();

		using LanguageServerFeatureProvider provider = CreateProvider(client, time, maxRestarts: 2);

		for (int attempt = 0; attempt < 6; attempt++)
		{
			await RequestAsync(provider).ConfigureAwait(false);
			client.RaiseConnectionUnavailable(client.ConnectionGeneration);

			time.Advance(TimeSpan.FromMinutes(6));
		}

		Assert.AreEqual(6, client.StartCallCount);
		Assert.AreNotEqual(LanguageServerFeatureProviderState.Failed, provider.State);
	}

	[TestMethod]
	public async Task AServerThatRanLongBeforeItDied_IsRestartedExactlyTheLimitOfTimes()
	{
		using var client = new FakeStatefulLanguageServerClient();
		var time = new FakeTimeProvider();

		using LanguageServerFeatureProvider provider = CreateProvider(client, time, maxRestarts: 3);

		// The first start, long before the crashes, leaves the restart window.
		await RequestAsync(provider).ConfigureAwait(false);

		time.Advance(TimeSpan.FromMinutes(10));

		for (int attempt = 0; attempt < 8; attempt++)
		{
			client.RaiseConnectionUnavailable(client.ConnectionGeneration);
			await RequestAsync(provider).ConfigureAwait(false);

			time.Advance(TimeSpan.FromSeconds(1));
		}

		Assert.AreEqual(1 + 3, client.StartCallCount, "The first start and three restarts run; the fourth restart is refused.");
		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
	}

	[TestMethod]
	public void RestartBudget_ForgetsARestartOnceTheWindowPassed()
	{
		var time = new FakeTimeProvider();
		var budget = new RestartBudget(maxRestarts: 1, TimeSpan.FromMinutes(5), time);

		budget.RecordRestart();
		budget.RecordRestart();

		time.Advance(TimeSpan.FromMinutes(6));

		Assert.IsTrue(budget.TryAdmitRestart(out int restartsInWindow));
		Assert.AreEqual(0, restartsInWindow);
	}

	[TestMethod]
	public void RestartBudget_OnceTheLimitIsRecorded_RefusesTheNextRestartAndStaysExhausted()
	{
		var time = new FakeTimeProvider();
		var budget = new RestartBudget(maxRestarts: 1, TimeSpan.FromMinutes(5), time);

		Assert.IsTrue(budget.TryAdmitRestart(out _));

		budget.RecordRestart();

		Assert.IsFalse(budget.TryAdmitRestart(out int restartsInWindow));
		Assert.AreEqual(1, restartsInWindow);
		Assert.IsTrue(budget.IsExhausted);

		time.Advance(TimeSpan.FromHours(1));

		Assert.IsFalse(budget.TryAdmitRestart(out _));
	}

	[TestMethod]
	public void RestartBudget_OnceAnEarlierRestartLeftTheWindow_AdmitsExactlyTheLimit()
	{
		var time = new FakeTimeProvider();
		var budget = new RestartBudget(maxRestarts: 3, TimeSpan.FromMinutes(5), time);

		Assert.IsTrue(budget.TryAdmitRestart(out _));

		budget.RecordRestart();
		time.Advance(TimeSpan.FromMinutes(10));

		int restarts = 0;

		// The server now dies right after every start.
		while (budget.TryAdmitRestart(out _))
		{
			budget.RecordRestart();
			restarts++;

			time.Advance(TimeSpan.FromSeconds(1));
		}

		Assert.AreEqual(3, restarts);
	}

	[TestMethod]
	public void Options_NonPositiveLimitOrWindow_ThrowArgumentOutOfRangeException()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { MaxServerRestarts = 0 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LanguageServerFeatureProviderOptions { ServerRestartWindow = TimeSpan.Zero });
		Assert.AreEqual(3, LanguageServerFeatureProviderOptions.Default.MaxServerRestarts);
		Assert.AreEqual(TimeSpan.FromMinutes(5), LanguageServerFeatureProviderOptions.Default.ServerRestartWindow);
	}

	private static LanguageServerFeatureProvider CreateProvider(FakeStatefulLanguageServerClient client, FakeTimeProvider time, int maxRestarts)
	{
		return TestProviders.Create(
			workspaceRootFolderPaths: [TestPaths.Root],
			client,
			options: new LanguageServerFeatureProviderOptions { MaxServerRestarts = maxRestarts },
			timeProvider: time
		);
	}

	// The fake answers a hover request with nothing, so a served request shows in the traffic that reached the server.
	private async Task AssertServesARequestAsync(FakeStatefulLanguageServerClient client, LanguageServerFeatureProvider provider)
	{
		int hoversBefore = client.GetSentMethodCount("textDocument/hover");

		await RequestAsync(provider).ConfigureAwait(false);

		Assert.AreEqual(hoversBefore + 1, client.GetSentMethodCount("textDocument/hover"));
	}

	private Task<HoverInformation?> RequestAsync(LanguageServerFeatureProvider provider)
	{
		return provider.GetHoverAsync(
			filePath: TestPaths.Script("test.test"),
			documentText: "local value = 1",
			position: new TextPosition(0, 0),
			cancellationToken: TestContext.CancellationToken
		);
	}

	public required TestContext TestContext { get; set; }
}
