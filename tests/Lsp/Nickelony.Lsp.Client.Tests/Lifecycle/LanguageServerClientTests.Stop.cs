namespace Nickelony.Lsp.Client.Tests;

/// <summary>Covers <see cref="LanguageServerClient.StopAsync"/>, which ends the connection and leaves the client able to start another.</summary>
public sealed partial class LanguageServerClientTests
{
	[TestMethod]
	public async Task StopAsync_OnAReadyClient_ReleasesTheConnectionAndAnnouncesTheLossOnce()
	{
		RecordingLanguageServerConnection? createdConnection = null;

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(
				connect: attempt =>
				{
					createdConnection = new RecordingLanguageServerConnection(attempt.Responses, attempt.Recording);
					return createdConnection;
				}
			)
			.ConfigureAwait(false);

		RecordingLanguageServerConnection connection = createdConnection ?? throw new InvalidOperationException("The transport created no connection.");

		var lost = new List<long>();
		scripted.Client.ConnectionUnavailable += (_, eventArgs) => lost.Add(eventArgs.ConnectionGeneration);

		await scripted.Client.StopAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(scripted.Client.IsReady);
		Assert.AreEqual(0L, scripted.Client.ConnectionGeneration);
		Assert.AreEqual(NegotiatedServerCapabilities.None, scripted.Client.NegotiatedCapabilities);
		Assert.AreSequenceEqual([1L], lost);
		Assert.AreEqual(1, connection.DisposeCount);

		// The connection ends the way disposal ends it, with the shutdown sequence before the release.
		string written = scripted.Server.Recording.GetWrittenText();

		Assert.Contains("\"method\":\"shutdown\"", written);
		Assert.Contains("\"method\":\"exit\"", written);
	}

	[TestMethod]
	public async Task StopAsync_ThenEnsureStartedAsync_OpensANewConnectionWithTheNextGeneration()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		await scripted.Client.StopAsync(TestContext.CancellationToken).ConfigureAwait(false);

		int attemptIndex = scripted.Attempts.Count;
		Task<LanguageServerStartupResult> restart = scripted.Client.EnsureStartedAsync(TestContext.CancellationToken);

		await CompleteScriptedStartupAsync(startTask: restart, attempts: scripted.Attempts, attemptIndex, initializeResultJson: ReadyCapabilitiesJson).ConfigureAwait(false);

		Assert.IsTrue(scripted.Client.IsReady);
		Assert.AreEqual(2L, scripted.Client.ConnectionGeneration);
		Assert.HasCount(2, scripted.Attempts);
	}

	[TestMethod]
	public async Task StopAsync_WithoutAConnection_CompletesAtOnceAndOpensNoConnection()
	{
		List<ScriptedStartupAttempt> attempts = [];

		await using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		await client.StopAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsEmpty(attempts);
		Assert.IsFalse(client.IsReady);
	}

	[TestMethod]
	public async Task StopAsync_OfASessionMarkedUnhealthy_EndsItWithoutAnnouncingTheLossAgain()
	{
		RecordingLanguageServerConnection? createdConnection = null;

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(
				connect: attempt =>
				{
					createdConnection = new RecordingLanguageServerConnection(attempt.Responses, attempt.Recording);
					return createdConnection;
				}
			)
			.ConfigureAwait(false);

		RecordingLanguageServerConnection connection = createdConnection ?? throw new InvalidOperationException("The transport created no connection.");

		int announcements = 0;
		scripted.Client.ConnectionUnavailable += (_, _) => announcements++;

		Assert.IsTrue(scripted.Client.TryMarkConnectionUnhealthy(scripted.Client.ConnectionGeneration));
		Assert.AreEqual(0, connection.DisposeCount, "A session marked unhealthy lives until a start replaces it or the client stops it.");

		await scripted.Client.StopAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, announcements);
		Assert.AreEqual(1, connection.DisposeCount);
	}

	[TestMethod]
	public async Task StopAsync_AfterDisposal_ThrowsObjectDisposedException()
	{
		List<ScriptedStartupAttempt> attempts = [];

		LanguageServerClient client = CreateScriptedStartupClient(attempts);

		await client.DisposeAsync().ConfigureAwait(false);

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => client.StopAsync(TestContext.CancellationToken)).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task StopAsync_WhileAStartRuns_WaitsForTheStartAndThenEndsItsSession()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartParkedAsync().ConfigureAwait(false);

		Task stop = scripted.Client.StopAsync(TestContext.CancellationToken);

		await Task.Delay(100, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(stop.IsCompleted, "The call takes its turn with the start, so it never ends the session of a start that is running.");

		LanguageServerStartupResult started = await scripted.CompleteStartAsync().ConfigureAwait(false);

		Assert.IsTrue(started.Succeeded);

		await stop.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(scripted.Client.IsReady);
	}
}
