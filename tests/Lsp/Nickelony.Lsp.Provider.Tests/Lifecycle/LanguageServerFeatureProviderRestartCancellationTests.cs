using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers what a canceled token does while the provider restarts the server: the caller leaves, and the restart,
/// which serves every caller, goes on.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderRestartCancellationTests
{
	private static readonly TimeSpan s_promptly = TimeSpan.FromSeconds(3);

	private static Task<HoverInformation?> HoverAsync(LanguageServerFeatureProvider provider, CancellationToken cancellationToken)
	{
		return provider.GetHoverAsync(
			filePath: TestPaths.Script("cancel.test"),
			documentText: "local value = 1",
			position: new TextPosition(0, 0),
			cancellationToken
		);
	}

	[TestMethod]
	public async Task CallersCanceledWhileTheServerRestarts_LeaveAtOnceAndTheRestartCompletesOnce()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await HoverAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

		client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		client.BlockNextEnsureStartedAsync();

		using var ownerSource = new CancellationTokenSource();
		using var waiterSource = new CancellationTokenSource();

		Task<HoverInformation?> owner = HoverAsync(provider, ownerSource.Token);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => client.StartCallCount == 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		Task<HoverInformation?> waiter = HoverAsync(provider, waiterSource.Token);

		ownerSource.Cancel();
		waiterSource.Cancel();

		// The start is still held, so only a caller that does not wait for it can end now.
		await Assert.ThrowsAsync<OperationCanceledException>(() => owner.WaitAsync(s_promptly, TestContext.CancellationToken)).ConfigureAwait(false);
		await Assert.ThrowsAsync<OperationCanceledException>(() => waiter.WaitAsync(s_promptly, TestContext.CancellationToken)).ConfigureAwait(false);

		client.ReleaseEnsureStartedAsync();

		Assert.IsTrue(
			await TestPolling
				.ForConditionAsync(() => provider.State == LanguageServerFeatureProviderState.Ready, TestPolling.DefaultTimeout)
				.ConfigureAwait(false)
		);

		Assert.AreEqual(2, client.StartCallCount, "The callers shared one restart.");
	}

	[TestMethod]
	public async Task ACallerThatJoinsARunningRestart_IsAnsweredWhenItCompletes()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await HoverAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

		client.RaiseConnectionUnavailable(client.ConnectionGeneration);
		client.BlockNextEnsureStartedAsync();

		Task<HoverInformation?> first = HoverAsync(provider, TestContext.CancellationToken);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => client.StartCallCount == 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		Task<HoverInformation?> second = HoverAsync(provider, TestContext.CancellationToken);

		client.ReleaseEnsureStartedAsync();

		await Task.WhenAll(first, second).WaitAsync(s_promptly, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(2, client.StartCallCount);
		Assert.AreEqual(LanguageServerFeatureProviderState.Ready, provider.State);
	}

	[TestMethod]
	public async Task RestartServerAsync_CanceledWhileItsStartRuns_LeavesAtOnceAndTheRestartCompletes()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		await HoverAsync(provider, TestContext.CancellationToken).ConfigureAwait(false);

		client.BlockNextEnsureStartedAsync();

		using var source = new CancellationTokenSource();
		Task<bool> restart = provider.RestartServerAsync(source.Token);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => client.StartCallCount == 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		source.Cancel();

		await Assert
			.ThrowsAsync<OperationCanceledException>(() => restart.WaitAsync(s_promptly, TestContext.CancellationToken))
			.ConfigureAwait(false);

		client.ReleaseEnsureStartedAsync();

		Assert.IsTrue(
			await TestPolling
				.ForConditionAsync(() => provider.State == LanguageServerFeatureProviderState.Ready, TestPolling.DefaultTimeout)
				.ConfigureAwait(false)
		);

		Assert.AreEqual(2, client.StartCallCount);
	}

	public required TestContext TestContext { get; set; }
}
