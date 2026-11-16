using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the restart that the callers of a down connection share and its interplay with a restart on request:
/// which call stops the server, who sees a fault, and what a canceled or racing caller leaves behind.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderSharedRestartTests
{
	private static Task<HoverInformation?> HoverAsync(LanguageServerFeatureProvider provider, CancellationToken cancellationToken)
	{
		return provider.GetHoverAsync(
			filePath: TestPaths.Script("shared-restart.test"),
			documentText: "local value = 1",
			position: new TextPosition(0, 0),
			cancellationToken
		);
	}

	[TestMethod]
	public async Task RestartServerAsync_QueuedBehindASharedRestart_StopsAndStartsTheServerItself()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await HoverAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

		client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		client.BlockNextEnsureStartedAsync();

		using var source = new CancellationTokenSource();
		Task<HoverInformation?> hover = HoverAsync(provider, source.Token);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => client.StartCallCount == 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		Task<bool> restart = provider.RestartServerAsync(TestContext.CancellationToken);

		client.ReleaseEnsureStartedAsync();

		Assert.IsTrue(await restart.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
		Assert.AreEqual(1, client.StopCallCount, "The restart on request stopped the session that the shared restart had started.");
		Assert.AreEqual(3, client.StartCallCount, "The restart on request started the server itself and did not join the finished restart.");
		Assert.IsTrue(client.IsReady);

		await hover.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task RestartServerAsync_CanceledBetweenItsStopAndItsStart_StillStartsTheServer()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await HoverAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

		using var source = new CancellationTokenSource();

		// The provider announces the changed capabilities once the session has ended, which is where the caller cancels, and the start is
		// held so that the caller is still waiting for it when it observes the cancellation.
		provider.CapabilitiesChanged += (_, _) => source.Cancel();
		client.BlockNextEnsureStartedAsync();

		await Assert
			.ThrowsAsync<OperationCanceledException>(() =>
				provider.RestartServerAsync(source.Token).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			)
			.ConfigureAwait(false);

		client.ReleaseEnsureStartedAsync();

		Assert.IsTrue(
			await TestPolling
				.ForConditionAsync(() => provider.State == LanguageServerFeatureProviderState.Ready, TestPolling.DefaultTimeout)
				.ConfigureAwait(false)
		);

		Assert.AreEqual(2, client.StartCallCount, "The restart goes on after its caller left.");
		Assert.IsTrue(client.IsReady);
	}

	[TestMethod]
	public async Task RestartServerAsync_RacingDisposal_ReturnsFalse()
	{
		using var client = new FakeStatefulLanguageServerClient();
		LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await HoverAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

		// The provider is disposed while the stop runs, so the stop reports the disposed client as the real one does.
		client.BeforeStopping = () =>
		{
			provider.Dispose();
			throw new ObjectDisposedException("client");
		};

		Assert.IsFalse(await provider.RestartServerAsync(TestContext.CancellationToken).ConfigureAwait(false));
		Assert.AreEqual(1, client.StartCallCount, "No server starts after disposal.");
	}

	[TestMethod]
	public async Task RestartServerAsync_WhoseStartFailsWithTheDisposalOfTheClient_ReturnsFalse()
	{
		using var client = new FakeStatefulLanguageServerClient();
		LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await HoverAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

		// The provider is disposed while the restart starts the server, and the disposed client fails that start with its own exception.
		client.BeforeReturningStartResult = () =>
		{
			provider.Dispose();
			throw new ObjectDisposedException("client");
		};

		Assert.IsFalse(await provider.RestartServerAsync(TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task RestartServerAsync_WhoseStartFailsWithAnObjectDisposedExceptionOutsideDisposal_Throws()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await HoverAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

		client.BeforeReturningStartResult = static () => throw new ObjectDisposedException("client");

		await Assert.ThrowsAsync<ObjectDisposedException>(() => provider.RestartServerAsync(TestContext.CancellationToken)).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task ASharedRestartThatFaultsAfterEveryCallerLeft_RaisesNoUnobservedTaskException()
	{
		const string Marker = "the shared restart faults and nobody awaits it";

		var unobserved = new List<string>();

		void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs eventArgs)
		{
			lock (unobserved)
				unobserved.AddRange(eventArgs.Exception.InnerExceptions.Select(static exception => exception.Message));
		}

		TaskScheduler.UnobservedTaskException += OnUnobserved;

		try
		{
			await FaultTheRestartAsync().ConfigureAwait(false);

			for (int round = 0; round < 5; round++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				await Task.Yield();
			}
		}
		finally
		{
			TaskScheduler.UnobservedTaskException -= OnUnobserved;
		}

		lock (unobserved)
			Assert.DoesNotContain(Marker, unobserved);

		// The restart runs in a method of its own, so no local of this method keeps its task alive for the collection above.
		async Task FaultTheRestartAsync()
		{
			using var client = new FakeStatefulLanguageServerClient();
			using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

			await HoverAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

			client.RaiseConnectionUnavailable(client.ConnectionGeneration);
			client.BlockNextEnsureStartedAsync();

			bool faulted = false;

			client.BeforeReturningStartResult = () =>
			{
				faulted = true;
				throw new IOException(Marker);
			};

			using var source = new CancellationTokenSource();
			Task<HoverInformation?> hover = HoverAsync(provider, source.Token);

			Assert.IsTrue(await TestPolling.ForConditionAsync(() => client.StartCallCount == 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

			source.Cancel();

			await Assert
				.ThrowsAsync<OperationCanceledException>(() => hover.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken))
				.ConfigureAwait(false);

			client.ReleaseEnsureStartedAsync();

			Assert.IsTrue(await TestPolling.ForConditionAsync(() => Volatile.Read(ref faulted), TestPolling.DefaultTimeout).ConfigureAwait(false));

			// Failed starts count toward the hard-failure latch; the provider settles before it is disposed.
			await TestPolling
				.ForConditionAsync(() => provider.State != LanguageServerFeatureProviderState.Starting, TestPolling.DefaultTimeout)
				.ConfigureAwait(false);
		}
	}

	public required TestContext TestContext { get; set; }
}
