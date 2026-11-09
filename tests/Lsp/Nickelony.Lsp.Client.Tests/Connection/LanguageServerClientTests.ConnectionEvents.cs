using System.Text.Json;
using Microsoft.Extensions.Logging;
using StreamJsonRpc;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	[TestMethod]
	public async Task MarkConnectionUnhealthy_DuringInFlightRequest_LeavesRequestPendingAndBlocksFutureRequests()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		ConnectionSession session = scripted.Session;

		Task<JsonElement> requestTask = client.SendRequestAsync<JsonElement>(
			"workspace/configuration",
			new WorkspaceConfigurationParams([]),
			CancellationToken.None
		);

		Task completedTask = await Task.WhenAny(requestTask, Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreNotSame(requestTask, completedTask);

		client.TryMarkConnectionUnhealthy(client.ConnectionGeneration);

		Assert.IsFalse(client.IsReady);

		await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(async () =>
				await client
					.SendRequestAsync<JsonElement>("workspace/configuration", new WorkspaceConfigurationParams([]), CancellationToken.None)
					.ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		completedTask = await Task.WhenAny(requestTask, Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken)).ConfigureAwait(false);
		Assert.AreNotSame(requestTask, completedTask);

		session.JsonRpc!.Dispose();

		await Assert.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(() => requestTask).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task ActiveSessionDisconnect_WhileRequestIsInFlight_FailsPendingRequestWithConnectionUnavailableAndMarksClientNotReady()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Task<JsonElement> requestTask = client.SendRequestAsync<JsonElement>(
			"workspace/configuration",
			new WorkspaceConfigurationParams([]),
			CancellationToken.None
		);

		Task completedTask = await Task.WhenAny(requestTask, Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreNotSame(requestTask, completedTask);

		scripted.Session.JsonRpc!.Dispose();

		// Disposal completion is the event under test; the bound only needs to accommodate a loaded machine.
		completedTask = await Task.WhenAny(requestTask, Task.Delay(TimeSpan.FromSeconds(5), TestContext.CancellationToken)).ConfigureAwait(false);

		Assert.AreSame(requestTask, completedTask);
		Assert.IsFalse(client.IsReady);

		await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(async () =>
				await client
					.SendRequestAsync<JsonElement>("workspace/configuration", new WorkspaceConfigurationParams([]), CancellationToken.None)
					.ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		await Assert.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(() => requestTask).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task JsonRpc_Disconnected_LocallyDisposedActiveConnection_LogsExpectedShutdownAtInfoLevel()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		long activeGeneration = scripted.Generation;

		scripted.Client.Composition.Supervisor.HandleJsonRpcDisconnected(
			scripted.Session,
			new JsonRpcDisconnectedEventArgs("active connection closed", DisconnectedReason.LocallyDisposed)
		);

		Assert.Contains(
			log =>
				log.StartsWith("Info|", StringComparison.Ordinal)
				&& log.Contains("expected local shutdown", StringComparison.OrdinalIgnoreCase)
				&& log.Contains($"generation {activeGeneration}", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task JsonRpc_Disconnected_UnexpectedActiveConnectionPublishesUnavailableGenerationAfterReset()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		long activeGeneration = scripted.Generation;
		long unavailableGeneration = 0;
		long publishedGenerationDuringCallback = -1;

		client.ConnectionUnavailable += (_, eventArgs) =>
		{
			unavailableGeneration = eventArgs.ConnectionGeneration;
			publishedGenerationDuringCallback = client.ConnectionGeneration;
		};

		client.Composition.Supervisor.HandleJsonRpcDisconnected(
			scripted.Session,
			new JsonRpcDisconnectedEventArgs("active connection failed", DisconnectedReason.StreamError)
		);

		Assert.IsFalse(client.IsReady);
		Assert.AreEqual(0L, client.ConnectionGeneration);
		Assert.AreEqual(activeGeneration, unavailableGeneration);
		Assert.AreEqual(0L, publishedGenerationDuringCallback);
		Assert.IsNull(client.Composition.State.ActiveSession);
	}

	[TestMethod]
	public async Task JsonRpc_Disconnected_DuringClientDisposal_LogsDebugWithoutWarning()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		var releaseTeardown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(
				logger: logger.CreateLogger<LanguageServerClient>(),
				testHooks: new LanguageServerClientTestHooks { BeforeTeardown = () => releaseTeardown.Task }
			)
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		ConnectionSession session = scripted.Session;

		// Teardown is parked at its first step, so the session is still the active one when the disconnect arrives; a
		// disconnect from an already-detached session would take the stale-generation branch instead.
		Task disposeTask = client.DisposeAsync().AsTask();

		client.Composition.Supervisor.HandleJsonRpcDisconnected(
			session,
			new JsonRpcDisconnectedEventArgs("disposing connection closed", DisconnectedReason.StreamError)
		);

		Assert.IsFalse(client.IsReady);

		Assert.Contains(
			log =>
				log.StartsWith("Debug|", StringComparison.Ordinal)
				&& log.Contains("during client disposal", StringComparison.OrdinalIgnoreCase)
				&& log.Contains($"generation {session.ConnectionGeneration}", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);

		Assert.DoesNotContain(
			log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("disconnected unexpectedly", StringComparison.OrdinalIgnoreCase),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);

		releaseTeardown.TrySetResult(true);
		await disposeTask.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task JsonRpc_Disconnected_OldConnectionGenerationDoesNotAffectActiveSession()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		ConnectionSession oldSession = scripted.Session;

		await scripted.RestartAsync().ConfigureAwait(false);

		ConnectionSession newSession = scripted.Session;

		client.Composition.Supervisor.HandleJsonRpcDisconnected(
			oldSession,
			new JsonRpcDisconnectedEventArgs("old connection closed", DisconnectedReason.LocallyDisposed)
		);

		Assert.IsTrue(client.IsReady);

		client.Composition.Supervisor.HandleJsonRpcDisconnected(
			newSession,
			new JsonRpcDisconnectedEventArgs("active connection closed", DisconnectedReason.LocallyDisposed)
		);

		Assert.IsFalse(client.IsReady);
		Assert.IsNull(client.Composition.State.ActiveSession);
	}

	[TestMethod]
	public async Task Process_Exited_SupersededConnectionGenerationDoesNotAffectActiveSessionOrWarn()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		ConnectionSession oldSession = scripted.Session;

		await scripted.RestartAsync().ConfigureAwait(false);

		client.Composition.Supervisor.HandleProcessExited(oldSession);

		Assert.AreEqual(oldSession.ConnectionGeneration + 1, client.ConnectionGeneration);
		Assert.IsTrue(client.IsReady);

		Assert.DoesNotContain(
			log =>
				log.StartsWith("Warn|", StringComparison.Ordinal)
				&& log.Contains($"generation {oldSession.ConnectionGeneration}", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("exited unexpectedly", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task Process_Exited_ActiveConnection_DetachesActiveSessionImmediately()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		long activeGeneration = scripted.Generation;
		long unavailableGeneration = 0;
		long publishedGenerationDuringCallback = -1;

		client.ConnectionUnavailable += (_, eventArgs) =>
		{
			unavailableGeneration = eventArgs.ConnectionGeneration;
			publishedGenerationDuringCallback = client.ConnectionGeneration;
		};

		client.Composition.Supervisor.HandleProcessExited(scripted.Session);

		Assert.IsFalse(client.IsReady);
		Assert.AreEqual(0L, client.ConnectionGeneration);
		Assert.AreEqual(activeGeneration, unavailableGeneration);
		Assert.AreEqual(0L, publishedGenerationDuringCallback);
		Assert.IsNull(client.Composition.State.ActiveSession);
	}
}
