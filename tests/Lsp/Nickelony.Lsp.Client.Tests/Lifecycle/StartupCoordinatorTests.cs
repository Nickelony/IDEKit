using System.Diagnostics;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class StartupCoordinatorTests
{
	public TestContext TestContext { get; set; } = null!;

	private static ClientCollaboratorTestHost CreateHost(
		RecordingLanguageServerTransport transport,
		LanguageServerClientOptions? options = null,
		LanguageServerClientTestHooks? testHooks = null
	)
	{
		return new(options: options, testHooks: testHooks, transport: transport);
	}

	private static RecordingLanguageServerTransport CreateTransportWithoutConnection() =>
		new(static (_, _) => Task.FromResult<ILanguageServerConnection>(null!));

	/// <summary>
	/// A coordinator whose gate another attempt holds and whose state has an active session that is not ready,
	/// so a caller that waits at the gate can show what it leaves alone.
	/// </summary>
	private sealed class WaitingCallerScenario
	{
		public required ClientCollaboratorTestHost Host { get; init; }
		public required RecordingLanguageServerTransport Transport { get; init; }
		public required ConnectionSession ActiveSession { get; init; }

		public void AssertStartStateUntouched()
		{
			Assert.AreSame(ActiveSession, Host.State.ActiveSession, "The active session is kept.");
			Assert.AreEqual(0, ((RecordingLanguageServerConnection)ActiveSession.Connection).DisposeCount, "The active session is not disposed.");
			Assert.AreEqual(1, Transport.ConnectCount, "A caller that waited at the gate opens no connection.");
		}
	}

	private async Task<WaitingCallerScenario> CreateWaitingCallerScenarioAsync()
	{
		RecordingLanguageServerTransport transport = CreateTransportWithoutConnection();
		ClientCollaboratorTestHost host = CreateHost(transport);

		Assert.IsFalse((await host.Startup.EnsureStartedAsync(TestContext.CancellationToken).ConfigureAwait(false)).Succeeded);

		ConnectionSession activeSession = ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation: 1, process: null);

		host.State.SetActiveSession(activeSession);

		await host.StartLock.WaitAsync(TestContext.CancellationToken).ConfigureAwait(false);

		return new WaitingCallerScenario
		{
			Host = host,
			Transport = transport,
			ActiveSession = activeSession,
		};
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheClientIsReady_ReturnsAReadyResultWithoutConnecting()
	{
		RecordingLanguageServerTransport transport = CreateTransportWithoutConnection();
		ClientCollaboratorTestHost host = CreateHost(transport);

		host.MakeReady(ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation: 1, process: null));

		LanguageServerStartupResult result = await host.Startup.EnsureStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(result.Succeeded);
		Assert.IsNull(result.Exception);
		Assert.AreEqual(0, transport.ConnectCount);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_AfterTheLifetimeIsDisposed_ThrowsObjectDisposedException()
	{
		RecordingLanguageServerTransport transport = CreateTransportWithoutConnection();
		ClientCollaboratorTestHost host = CreateHost(transport);

		_ = host.Lifetime.EnsureDisposedAsync(static () => Task.CompletedTask);

		await Assert
			.ThrowsExactlyAsync<ObjectDisposedException>(() => host.Startup.EnsureStartedAsync(TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreEqual(0, transport.ConnectCount);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheTransportReturnsNoConnection_ReturnsANotReadyResultWithTheCause()
	{
		ClientCollaboratorTestHost host = CreateHost(CreateTransportWithoutConnection());

		LanguageServerStartupResult result = await host.Startup.EnsureStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsFalse(host.State.IsReady);
		Assert.IsNull(host.State.ActiveSession);

		InvalidOperationException cause = Assert.IsInstanceOfType<InvalidOperationException>(result.Exception);

		Assert.Contains("returned no connection", cause.Message);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheCallerCancelsWhileConnecting_ThrowsAndLeavesTheClientNotReady()
	{
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
		var connectReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var transport = new RecordingLanguageServerTransport(
			async (_, cancellationToken) =>
			{
				connectReached.SetResult();
				await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);

				return null!;
			}
		);

		ClientCollaboratorTestHost host = CreateHost(transport);
		Task<LanguageServerStartupResult> startTask = host.Startup.EnsureStartedAsync(cancellation.Token);

		await connectReached.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => startTask).ConfigureAwait(false);

		Assert.IsFalse(host.State.IsReady);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenDisposalCancelsTheConnect_ReturnsANotReadyResultWithoutAFailure()
	{
		var connectReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var transport = new RecordingLanguageServerTransport(
			async (_, cancellationToken) =>
			{
				connectReached.SetResult();
				await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);

				return null!;
			}
		);

		ClientCollaboratorTestHost host = CreateHost(transport);
		Task<LanguageServerStartupResult> startTask = host.Startup.EnsureStartedAsync(TestContext.CancellationToken);

		await connectReached.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		_ = host.Lifetime.EnsureDisposedAsync(static () => Task.CompletedTask);
		host.Lifetime.Cancel();

		LanguageServerStartupResult result = await startTask
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsNull(result.Exception, "A disposal that cancels the connect is no startup failure.");
		Assert.IsFalse(host.State.IsReady);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheCallerCancelsWhileWaitingForTheGate_ThrowsAndLeavesTheStartStateAlone()
	{
		WaitingCallerScenario scenario = await CreateWaitingCallerScenarioAsync().ConfigureAwait(false);

		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
		Task<LanguageServerStartupResult> waitingTask = scenario.Host.Startup.EnsureStartedAsync(cancellation.Token);

		Assert.IsFalse(waitingTask.IsCompleted, "The caller must be waiting at the gate.");

		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => waitingTask).ConfigureAwait(false);

		scenario.AssertStartStateUntouched();
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheLifetimeIsCanceledWhileWaitingForTheGate_ReturnsANotReadyResultAndLeavesTheStartStateAlone()
	{
		WaitingCallerScenario scenario = await CreateWaitingCallerScenarioAsync().ConfigureAwait(false);

		Task<LanguageServerStartupResult> waitingTask = scenario.Host.Startup.EnsureStartedAsync(TestContext.CancellationToken);

		Assert.IsFalse(waitingTask.IsCompleted, "The caller must be waiting at the gate.");

		scenario.Host.Lifetime.Cancel();

		LanguageServerStartupResult result = await waitingTask
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsNull(result.Exception, "A caller that waited at the gate has no attempt whose failure it could report.");

		scenario.AssertStartStateUntouched();
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheGateIsDisposedAfterTheLifetimeIsCanceled_ReturnsANotReadyResultAndLeavesTheStartStateAlone()
	{
		WaitingCallerScenario scenario = await CreateWaitingCallerScenarioAsync().ConfigureAwait(false);

		scenario.Host.Lifetime.Cancel();
		scenario.Host.StartLock.Dispose();

		LanguageServerStartupResult result = await scenario
			.Host.Startup.EnsureStartedAsync(TestContext.CancellationToken)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsNull(result.Exception);

		scenario.AssertStartStateUntouched();
	}

	[TestMethod]
	public async Task EnsureStartedAsync_ConnectRequest_CarriesTheLoggerOfTheClient()
	{
		RecordingLanguageServerTransport transport = CreateTransportWithoutConnection();
		ClientCollaboratorTestHost host = CreateHost(transport);

		_ = await host.Startup.EnsureStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		LanguageServerConnectRequest? request = transport.LastRequest;

		Assert.IsNotNull(request);
		Assert.AreSame(host.Logger, request.Logger);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_StartsTheServerMessageDispatcherWithTheFirstAttempt()
	{
		ClientCollaboratorTestHost host = CreateHost(CreateTransportWithoutConnection());

		Assert.AreSame(Task.CompletedTask, host.Router.ServerMessageDispatcherTask, "Constructing the collaborators starts no loop.");

		_ = await host.Startup.EnsureStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreNotSame(Task.CompletedTask, host.Router.ServerMessageDispatcherTask);

		await host.Teardown.RunAsync().ConfigureAwait(false);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WithAnActiveSessionThatIsNotReady_DetachesAndDisposesItBeforeConnecting()
	{
		ClientCollaboratorTestHost host = CreateHost(CreateTransportWithoutConnection());
		ConnectionSession previous = ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation: 1, process: null);

		host.State.SetActiveSession(previous);

		_ = await host.Startup.EnsureStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNull(host.State.ActiveSession);

		await ((RecordingLanguageServerConnection)previous.Connection)
			.Disposed.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheLifetimeIsCanceledWhileConnecting_DisposesTheConnectionWithoutActivatingIt()
	{
		bool activated = false;
		ClientCollaboratorTestHost? host = null;
		RecordingLanguageServerConnection? connection = null;

		var transport = new RecordingLanguageServerTransport(
			(_, _) =>
			{
				host?.Lifetime.Cancel();
				connection = new RecordingLanguageServerConnection(Stream.Null, Stream.Null);

				return Task.FromResult<ILanguageServerConnection>(connection);
			}
		);

		host = CreateHost(
			transport,

			testHooks: new LanguageServerClientTestHooks
			{
				SessionActivated = _ =>
				{
					activated = true;
					return Task.CompletedTask;
				},
			}
		);

		Assert.IsFalse((await host.Startup.EnsureStartedAsync(TestContext.CancellationToken).ConfigureAwait(false)).Succeeded);

		Assert.IsFalse(activated, "A session created after the lifetime was canceled is never activated.");
		Assert.IsNull(host.State.ActiveSession);
		Assert.IsNotNull(connection);

		await connection.Disposed.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task EnsureStartedAsync_WhenTheServerProcessAlreadyExited_ReturnsAFailedResultThatNamesTheExitCodeBeforeTheHandshake()
	{
		using Process process = ProcessTestHelpers.StartProcessThatExitsWithCode(7);

		Assert.IsTrue(await ProcessTestHelpers.WaitForProcessExitAsync(process.Id).ConfigureAwait(false));

		bool handshakeStarted = false;
		var connection = new RecordingLanguageServerConnection(Stream.Null, Stream.Null, process);

		ClientCollaboratorTestHost host = CreateHost(
			new RecordingLanguageServerTransport((_, _) => Task.FromResult<ILanguageServerConnection>(connection)),

			testHooks: new LanguageServerClientTestHooks
			{
				SessionActivated = _ =>
				{
					handshakeStarted = true;
					return Task.CompletedTask;
				},
			}
		);

		LanguageServerStartupResult result = await host.Startup.EnsureStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);

		// Only a call that disposal ended reports no failure, so an exited server is a failure that names its exit code.
		LanguageServerConnectionUnavailableException failure = Assert.IsExactInstanceOfType<LanguageServerConnectionUnavailableException>(
			result.Exception
		);

		Assert.Contains("exited with code 7", failure.Message);

		Assert.IsFalse(handshakeStarted, "A server that exited during startup is reported before the handshake begins.");
		Assert.IsNull(host.State.ActiveSession);

		await connection.Disposed.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task EnsureStartedAsync_WhenTheServerProcessExitsDuringTheHandshake_ReturnsAFailedResultThatNamesTheExitCode()
	{
		using Process process = ProcessTestHelpers.StartDisposableProcess();
		using var readStream = new GatedReadStream();

		var connection = new RecordingLanguageServerConnection(readStream, Stream.Null, process);

		ClientCollaboratorTestHost host = CreateHost(
			new RecordingLanguageServerTransport((_, _) => Task.FromResult<ILanguageServerConnection>(connection)),

			testHooks: new LanguageServerClientTestHooks
			{
				// The server answers nothing, so the initialize request waits until the exit ends the session.
				SessionActivated = async cancellationToken =>
				{
					process.Kill();
					await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
				},
			}
		);

		LanguageServerStartupResult result = await host
			.Startup.EnsureStartedAsync(TestContext.CancellationToken)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);

		LanguageServerConnectionUnavailableException failure = Assert.IsExactInstanceOfType<LanguageServerConnectionUnavailableException>(
			result.Exception
		);

		Assert.Contains("exited with code", failure.Message);
		Assert.IsNull(host.State.ActiveSession);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task EnsureStartedAsync_WhenAFailureThatIsNoConnectionLossIsFollowedByTheExit_ReturnsThatFailureAndNotAConnectionLoss()
	{
		using Process process = ProcessTestHelpers.StartDisposableProcess();
		var serverRejection = new InvalidOperationException("The server rejected the initialize request.");

		var connection = new RecordingLanguageServerConnection(Stream.Null, Stream.Null, process);

		ClientCollaboratorTestHost host = CreateHost(
			new RecordingLanguageServerTransport((_, _) => Task.FromResult<ILanguageServerConnection>(connection)),

			testHooks: new LanguageServerClientTestHooks
			{
				// The process exits after the failure that ends the attempt, so the result must not depend on that timing.
				SessionActivated = async cancellationToken =>
				{
					process.Kill();
					await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

					throw serverRejection;
				},
			}
		);

		LanguageServerStartupResult result = await host
			.Startup.EnsureStartedAsync(TestContext.CancellationToken)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.AreSame(serverRejection, result.Exception);
		Assert.IsNull(host.State.ActiveSession);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task EnsureStartedAsync_WhenDisposalEndsALostConnectionDuringTheHandshake_ReturnsANotReadyResultWithoutAFailure()
	{
		using Process process = ProcessTestHelpers.StartDisposableProcess();
		var connection = new RecordingLanguageServerConnection(Stream.Null, Stream.Null, process);

		ClientCollaboratorTestHost? host = null;

		host = CreateHost(
			new RecordingLanguageServerTransport((_, _) => Task.FromResult<ILanguageServerConnection>(connection)),

			testHooks: new LanguageServerClientTestHooks
			{
				SessionActivated = cancellationToken =>
				{
					_ = host!.Lifetime.EnsureDisposedAsync(static () => Task.CompletedTask);
					throw new IOException("The connection was closed by the disposal.");
				},
			}
		);

		LanguageServerStartupResult result = await host
			.Startup.EnsureStartedAsync(TestContext.CancellationToken)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsNull(result.Exception, "A call that disposal ended reports no failure.");
		Assert.IsNull(host.State.ActiveSession);
	}
}
