using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using StreamJsonRpc;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class ConnectionSessionFactoryTests
{
	public TestContext TestContext { get; set; } = null!;

	private static ConnectionSessionFactory CreateFactory(ClientCollaboratorTestHost host, RecordingFailureHandlers failures)
	{
		return new(
			context: host.Context,
			serverMessageRouter: host.Router,
			settingsSnapshotCache: host.SettingsCache,
			standardErrorReader: host.StandardErrorReader,
			handleProcessExited: failures.HandleProcessExited,
			handleJsonRpcDisconnected: failures.HandleJsonRpcDisconnected,
			handleServerOutputLimit: failures.HandleServerOutputLimit,
			hangReport: HangReportOptions.Default
		);
	}

	private static LanguageServerOutputOptions StandardErrorBound(int maxLineCharacters)
	{
		return LanguageServerOutputOptions.Default with { MaxStandardErrorLineCharacters = maxLineCharacters };
	}

	private static ClientCollaboratorTestHost HostWithStandardErrorBound(int maxLineCharacters) =>
		new(options: LanguageServerClientOptions.Default with { ServerOutput = StandardErrorBound(maxLineCharacters) });

	private static async Task AssertDisposedAsync(ConnectionSession session) =>
		await ((RecordingLanguageServerConnection)session.Connection).Disposed.WaitAsync(TestPolling.DefaultTimeout).ConfigureAwait(false);

	[TestMethod]
	public void Create_TakesTheNextGenerationAndOwnsTheConnection()
	{
		var host = new ClientCollaboratorTestHost();
		var connection = new RecordingLanguageServerConnection(new MemoryStream(), new MemoryStream());

		ConnectionSession first = host.SessionFactory.Create(connection);
		ConnectionSession second = host.SessionFactory.Create(new RecordingLanguageServerConnection(Stream.Null, Stream.Null));

		Assert.AreEqual(1, first.ConnectionGeneration);
		Assert.AreEqual(2, second.ConnectionGeneration);
		Assert.AreSame(connection, first.Connection);
		Assert.AreSame(connection.ReadStream, first.ReadStream);
		Assert.AreSame(connection.WriteStream, first.WriteStream);
		Assert.IsNull(host.State.ActiveSession, "Creating a session does not activate it.");
	}

	[TestMethod]
	public void AttachJsonRpc_WiresTheHandlerTheRpcTargetAndTheJsonRpcInstance()
	{
		var host = new ClientCollaboratorTestHost();
		ConnectionSession session = host.SessionFactory.Create(new RecordingLanguageServerConnection(Stream.Null, Stream.Null));

		host.SessionFactory.AttachJsonRpc(session);

		Assert.IsInstanceOfType<TolerantHeaderDelimitedMessageHandler>(session.MessageHandler);
		Assert.IsNotNull(session.RpcTarget);
		Assert.IsNotNull(session.JsonRpc);
		Assert.AreSame(session.JsonRpc.Completion, session.RpcCompletionTask);
		Assert.IsNotNull(session.ProcessExitedHandler);

		session.JsonRpc.Dispose();
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task AttachJsonRpc_ForASessionWithAProcess_PassesItsExitToTheProcessExitHandler()
	{
		using Process process = ProcessTestHelpers.StartProcessThatExitsAfterOneInputLine();

		var failures = new RecordingFailureHandlers();

		ConnectionSessionFactory factory = CreateFactory(new ClientCollaboratorTestHost(), failures);
		ConnectionSession session = factory.Create(new RecordingLanguageServerConnection(Stream.Null, Stream.Null, process));

		factory.AttachJsonRpc(session);

		try
		{
			await process.StandardInput.WriteLineAsync("exit".AsMemory(), TestContext.CancellationToken).ConfigureAwait(false);

			ConnectionSession exitedSession = await failures
				.ProcessExited.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.AreSame(session, exitedSession);
		}
		finally
		{
			session.JsonRpc?.Dispose();

			if (!process.HasExited)
				process.Kill(entireProcessTree: true);
		}
	}

	[TestMethod]
	public async Task AttachJsonRpc_PassesAJsonRpcDisconnectToTheDisconnectHandlerWithTheSession()
	{
		var failures = new RecordingFailureHandlers();

		ConnectionSessionFactory factory = CreateFactory(new ClientCollaboratorTestHost(), failures);
		ConnectionSession session = factory.Create(new RecordingLanguageServerConnection(Stream.Null, Stream.Null));

		factory.AttachJsonRpc(session);
		session.JsonRpc!.Dispose();

		(ConnectionSession disconnectedSession, JsonRpcDisconnectedEventArgs eventArgs) = await failures
			.Disconnected.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreSame(session, disconnectedSession);
		Assert.AreEqual(DisconnectedReason.LocallyDisposed, eventArgs.Reason);
	}

	[TestMethod]
	public async Task StartListening_StartsTheJsonRpcListener()
	{
		var failures = new RecordingFailureHandlers();

		ConnectionSessionFactory factory = CreateFactory(new ClientCollaboratorTestHost(), failures);
		ConnectionSession session = factory.Create(new RecordingLanguageServerConnection(new MemoryStream(), Stream.Null));

		factory.AttachJsonRpc(session);
		factory.StartListening(session);

		// An empty server stream ends the conversation as soon as the listener reads it, which an unstarted listener never does.
		(ConnectionSession disconnectedSession, JsonRpcDisconnectedEventArgs eventArgs) = await failures
			.Disconnected.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreSame(session, disconnectedSession);
		Assert.AreNotEqual(DisconnectedReason.LocallyDisposed, eventArgs.Reason);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task StartListening_KeepsTheStandardErrorLoopOfTheProcessOnTheSession()
	{
		using Process process = ProcessTestHelpers.StartProcessThatWritesToStandardError("server diagnostics");

		var host = new ClientCollaboratorTestHost();
		ConnectionSession session = host.SessionFactory.Create(new RecordingLanguageServerConnection(new MemoryStream(), Stream.Null, process));

		host.SessionFactory.AttachJsonRpc(session);
		host.SessionFactory.StartListening(session);

		Assert.IsNotNull(session.StandardErrorLoopTask);

		await session.StandardErrorLoopTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual("server diagnostics", session.GetRecentStandardErrorSummary());

		session.JsonRpc?.Dispose();
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task StartListening_WhenAStandardErrorLineOutgrowsItsBound_HandsTheFailureToTheLimitHandler()
	{
		using Process process = ProcessTestHelpers.StartProcessThatWritesToStandardError(new string('e', 64));

		var failures = new RecordingFailureHandlers();

		ConnectionSessionFactory factory = CreateFactory(HostWithStandardErrorBound(20), failures);
		ConnectionSession session = factory.Create(new RecordingLanguageServerConnection(new MemoryStream(), Stream.Null, process));

		factory.AttachJsonRpc(session);
		factory.StartListening(session);

		(ConnectionSession limitedSession, ServerOutputLimitException failure) = await failures
			.ServerOutputLimit.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreSame(session, limitedSession);
		Assert.Contains(nameof(LanguageServerOutputOptions.MaxStandardErrorLineCharacters), failure.Message);

		session.JsonRpc?.Dispose();
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task StartListening_WhenAStandardErrorLineOutgrowsItsBoundUnderTheComposition_DetachesRaisesUnavailableAndDisposes()
	{
		using Process process = ProcessTestHelpers.StartProcessThatWritesToStandardError(new string('e', 64));
		using var logger = new RecordingLogger(LogLevel.Warning);

		var host = new ClientCollaboratorTestHost(
			logger,

			options: LanguageServerClientOptions.Default with
			{
				ServerOutput = StandardErrorBound(20),
			}
		);

		using var serverOutput = new GatedReadStream();

		ConnectionSession session = host.SessionFactory.Create(new RecordingLanguageServerConnection(serverOutput, Stream.Null, process));

		host.SessionFactory.AttachJsonRpc(session);
		host.MakeReady(session);
		host.SessionFactory.StartListening(session);

		await TestPolling
			.UntilAsync(() => host.UnavailableRaises.Count == 1, TestPolling.DefaultTimeout, "The supervisor never saw the standard-error bound.")
			.ConfigureAwait(false);

		Assert.IsNull(host.State.ActiveSession);

		Assert.Contains(
			log =>
				log.StartsWith("Error|", StringComparison.Ordinal)
				&& log.Contains(nameof(LanguageServerOutputOptions.MaxStandardErrorLineCharacters), StringComparison.Ordinal),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);

		await AssertDisposedAsync(session).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task CreateMessageHandler_ForAFrameThatAnnouncesMoreBytesThanTheBound_FailsTheReadWithTheBoundNamed()
	{
		var host = new ClientCollaboratorTestHost(
			options: LanguageServerClientOptions.Default with
			{
				ServerOutput = LanguageServerOutputOptions.Default with { MaxFrameBytes = 100 },
			}
		);

		using var announcement = new MemoryStream(Encoding.ASCII.GetBytes("Content-Length: 1000\r\n\r\n"));
		using HeaderDelimitedMessageHandler handler = host.SessionFactory.CreateMessageHandler(Stream.Null, announcement, connectionGeneration: 1);

		ServerOutputLimitException failure = await Assert
			.ThrowsExactlyAsync<ServerOutputLimitException>(async () => await handler.ReadAsync(TestContext.CancellationToken).ConfigureAwait(false))
			.ConfigureAwait(false);

		Assert.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), failure.Message);
	}

	[TestMethod]
	public void StartListening_WithoutAJsonRpcInstance_ThrowsInvalidOperationException()
	{
		var host = new ClientCollaboratorTestHost();
		ConnectionSession session = ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation: 1, process: null);

		Assert.ThrowsExactly<InvalidOperationException>(() => host.SessionFactory.StartListening(session));
	}

	[TestMethod]
	public void CreateJsonRpc_WithoutAMessageHandlerOrRpcTarget_ThrowsInvalidOperationException()
	{
		var host = new ClientCollaboratorTestHost();
		ConnectionSession session = ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(generation: 1, process: null);

		Assert.ThrowsExactly<InvalidOperationException>(() => host.SessionFactory.CreateJsonRpc(session));

		session.MessageHandler = host.SessionFactory.CreateMessageHandler(Stream.Null, Stream.Null, session.ConnectionGeneration);

		Assert.ThrowsExactly<InvalidOperationException>(() => host.SessionFactory.CreateJsonRpc(session));
	}

	[TestMethod]
	public void CreateMessageHandler_ReadsWithTheProtocolOptionsAndTheClientLogger()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		var host = new ClientCollaboratorTestHost(logger);

		using HeaderDelimitedMessageHandler handler = host.SessionFactory.CreateMessageHandler(Stream.Null, Stream.Null, connectionGeneration: 1);
		var formatter = (SystemTextJsonFormatter)handler.Formatter;

		_ = JsonSerializer.Deserialize<HoverResponse>("[ 1 ]", formatter.JsonSerializerOptions);

		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void CreateMessageHandler_CalledTwice_ReusesTheMessageConvertersOfTheFirstCall()
	{
		var host = new ClientCollaboratorTestHost();

		using HeaderDelimitedMessageHandler first = host.SessionFactory.CreateMessageHandler(Stream.Null, Stream.Null, connectionGeneration: 1);
		using HeaderDelimitedMessageHandler second = host.SessionFactory.CreateMessageHandler(Stream.Null, Stream.Null, connectionGeneration: 2);

		JsonConverter<HoverResponse> firstConverter = ((SystemTextJsonFormatter)first.Formatter)
			.JsonSerializerOptions.Converters.OfType<JsonConverter<HoverResponse>>()
			.Single();

		JsonConverter<HoverResponse> secondConverter = ((SystemTextJsonFormatter)second.Formatter)
			.JsonSerializerOptions.Converters.OfType<JsonConverter<HoverResponse>>()
			.Single();

		Assert.AreSame(firstConverter, secondConverter);
	}

	[TestMethod]
	public void CreateRpcTarget_BindsTheTargetToItsGeneration()
	{
		var host = new ClientCollaboratorTestHost(canAcceptServerMessagesForGeneration: static generation => generation == 5);

		Assert.HasCount(1, host.SessionFactory.CreateRpcTarget(5).WorkspaceFolders()!);
		Assert.IsEmpty(host.SessionFactory.CreateRpcTarget(4).WorkspaceFolders()!);
	}

	[TestMethod]
	public async Task StartListening_WhenTheServerStreamEndsUnderTheComposition_DetachesRaisesUnavailableAndDisposes()
	{
		var host = new ClientCollaboratorTestHost();
		ConnectionSession session = host.SessionFactory.Create(new RecordingLanguageServerConnection(new MemoryStream(), Stream.Null));

		host.SessionFactory.AttachJsonRpc(session);
		host.MakeReady(session);
		host.SessionFactory.StartListening(session);

		await TestPolling
			.UntilAsync(() => host.UnavailableRaises.Count == 1, TestPolling.DefaultTimeout, "The supervisor never saw the disconnect.")
			.ConfigureAwait(false);

		Assert.AreSequenceEqual([1], [.. host.UnavailableRaises]);
		Assert.IsNull(host.State.ActiveSession);

		await AssertDisposedAsync(session).ConfigureAwait(false);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task AttachJsonRpc_WhenTheProcessExitsUnderTheComposition_DetachesRaisesUnavailableAndDisposes()
	{
		using Process process = ProcessTestHelpers.StartProcessThatExitsAfterOneInputLine();

		var host = new ClientCollaboratorTestHost();
		ConnectionSession session = host.SessionFactory.Create(new RecordingLanguageServerConnection(Stream.Null, Stream.Null, process));

		host.SessionFactory.AttachJsonRpc(session);
		host.MakeReady(session);

		try
		{
			await process.StandardInput.WriteLineAsync("exit".AsMemory(), TestContext.CancellationToken).ConfigureAwait(false);

			await TestPolling
				.UntilAsync(() => host.UnavailableRaises.Count == 1, TestPolling.DefaultTimeout, "The supervisor never saw the process exit.")
				.ConfigureAwait(false);

			Assert.AreSequenceEqual([1], [.. host.UnavailableRaises]);
			Assert.IsNull(host.State.ActiveSession);

			await AssertDisposedAsync(session).ConfigureAwait(false);
		}
		finally
		{
			if (!process.HasExited)
				process.Kill(entireProcessTree: true);
		}
	}

	private sealed class RecordingFailureHandlers
	{
		private readonly TaskCompletionSource<ConnectionSession> _processExited = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly TaskCompletionSource<(ConnectionSession Session, JsonRpcDisconnectedEventArgs EventArgs)> _disconnected = new(
			TaskCreationOptions.RunContinuationsAsynchronously
		);

		private readonly TaskCompletionSource<(ConnectionSession Session, ServerOutputLimitException Failure)> _serverOutputLimit = new(
			TaskCreationOptions.RunContinuationsAsynchronously
		);

		public Task<ConnectionSession> ProcessExited => _processExited.Task;

		public Task<(ConnectionSession Session, JsonRpcDisconnectedEventArgs EventArgs)> Disconnected => _disconnected.Task;

		public Task<(ConnectionSession Session, ServerOutputLimitException Failure)> ServerOutputLimit => _serverOutputLimit.Task;

		public void HandleProcessExited(ConnectionSession session) => _processExited.TrySetResult(session);

		public void HandleJsonRpcDisconnected(ConnectionSession session, JsonRpcDisconnectedEventArgs eventArgs) =>
			_disconnected.TrySetResult((session, eventArgs));

		public void HandleServerOutputLimit(ConnectionSession session, ServerOutputLimitException failure) =>
			_serverOutputLimit.TrySetResult((session, failure));
	}
}
