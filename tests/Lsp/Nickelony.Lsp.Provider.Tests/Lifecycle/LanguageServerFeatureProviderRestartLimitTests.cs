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
	public async Task TheRestartLimitReport_ReachesTheHostWhateverThePersistentMessageOfTheProfileSays()
	{
		using var client = new FakeStatefulLanguageServerClient();

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootDirectoryPaths: [TestPaths.Root],
			client,
			options: new LanguageServerFeatureProviderOptions { MaxServerRestarts = 1 },
			profile: TestProviders.Profile with { PersistentStartupFailureMessage = " " },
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
		Assert.IsFalse(string.IsNullOrWhiteSpace(failure.Message));
	}

	[TestMethod]
	public async Task AServerThatDiesAfterEveryStart_IsTornDownOnceTheRestartLimitIsSpent()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, new FakeTimeProvider(), maxRestarts: 1);

		for (int attempt = 0; attempt < 2; attempt++)
		{
			await RequestAsync(provider).ConfigureAwait(false);
			client.RaiseConnectionUnavailable(client.ConnectionGeneration);

			Assert.AreEqual(0, client.DisposeCallCount, "A start that the budget admits leaves the client alone.");
		}

		// The third start is refused. The client keeps the last session until a start replaces it, so only the disposal ends its process.
		await RequestAsync(provider).ConfigureAwait(false);

		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.AreEqual(1, client.DisposeCallCount);
	}

	[TestMethod]
	public async Task OnceTheRestartLimitEndedTheClient_TheMembersThatReachTheClientReturnTheirFallback()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = CreateProvider(client, new FakeTimeProvider(), maxRestarts: 1);

		for (int attempt = 0; attempt < 3; attempt++)
		{
			await RequestAsync(provider).ConfigureAwait(false);
			client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		}

		Assert.AreEqual(LanguageServerFeatureProviderState.Failed, provider.State);
		Assert.AreEqual(1, client.DisposeCallCount);

		// The disposed client refuses a call, as the real one does, so the members must not forward to it.
		Assert.IsFalse(await provider.AddWorkspaceFolderAsync(TestPaths.SecondaryRoot, TestContext.CancellationToken).ConfigureAwait(false));
		Assert.IsFalse(await provider.RemoveWorkspaceFolderAsync(TestPaths.Root, TestContext.CancellationToken).ConfigureAwait(false));

		await provider.SetTraceAsync(ServerTraceMode.Verbose, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNull(await RequestAsync(provider).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task AServerThatTimesOutAfterEveryStart_IsStartedAgainWithoutSpendingTheRestartLimit()
	{
		using var client = new FakeStatefulLanguageServerClient();

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootDirectoryPaths: [TestPaths.Root],
			client,

			options: new LanguageServerFeatureProviderOptions
			{
				MaxServerRestarts = 1,
				RequestTimeout = TimeSpan.FromMilliseconds(100),
				RequestTimeoutRestartThreshold = 1,
			}
		);

		// Each request times out on its connection, and the provider ends that session on its own account, so the start that replaces it
		// is no sign of a server that keeps dying.
		for (int attempt = 0; attempt < 4; attempt++)
		{
			client.TimedOutHoverRequestsRemaining = 1;
			await RequestAsync(provider).ConfigureAwait(false);
		}

		Assert.AreEqual(4, client.StartCallCount);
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
			workspaceRootDirectoryPaths: [TestPaths.Root],
			client,
			options: new LanguageServerFeatureProviderOptions { MaxServerRestarts = maxRestarts },
			timeProvider: time
		);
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
