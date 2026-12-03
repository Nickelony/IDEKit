using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using StreamJsonRpc;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Builds the session teardown and the standard-error reader with their collaborators,
/// and sessions over in-memory streams, without a client.
/// </summary>
internal sealed class SessionTeardownTestHost
{
	/// <param name="logger">The logger that receives the teardown and standard-error diagnostics.</param>
	/// <param name="shutdownRequestTimeout">
	/// How long the teardown waits for the shutdown request and the exit notification; 1.5 seconds when omitted.
	/// </param>
	/// <param name="disposeWaitTimeout">
	/// How long the teardown waits for the background loops; 0.5 seconds when omitted.
	/// </param>
	/// <param name="serverOutput">
	/// The bounds on server output the collaborators read; the defaults when omitted.
	/// </param>
	/// <param name="responsivenessProbe">
	/// The probe that an unresponsive teardown sends first; none when omitted.
	/// </param>
	/// <param name="timeProvider">The clock of the teardown timers; the system clock when omitted.</param>
	internal SessionTeardownTestHost(
		ILogger logger,
		TimeSpan? shutdownRequestTimeout = null,
		TimeSpan? disposeWaitTimeout = null,
		LanguageServerOutputOptions? serverOutput = null,
		ResponsivenessProbe? responsivenessProbe = null,
		TimeProvider? timeProvider = null
	)
	{
		Lifetime = new ClientLifetime(
			disposeWaitTimeout: disposeWaitTimeout ?? TimeSpan.FromMilliseconds(500),
			workspaceDisplayText: TestPaths.Root,
			ownerType: typeof(LanguageServerClient),
			logger
		);

		var context = new ConnectionCollaboratorContext(
			State: new ConnectionState(requireTextDocumentSynchronization: false),
			logger,
			CanAcceptServerMessagesForGeneration: static _ => true,
			TryMarkConnectionUnhealthy: static _ => false,
			RaiseConnectionUnavailable: static _ => { },
			Roots: WorkspaceRoots.Create([TestPaths.Root], TestPaths.IdentityPolicy),
			Lifetime,
			Hooks: new LanguageServerClientHooks(),
			ServerOutput: serverOutput ?? LanguageServerOutputOptions.Default,
			ApplyWorkspaceEditGate: new SemaphoreSlim(1, 1),
			TimeProvider: timeProvider ?? TimeProvider.System
		);

		var backgroundTaskObserver = new BackgroundTaskObserver(Lifetime, markConnectionUnhealthy: static () => { }, logger);

		var protocolSender = new ProtocolSender(
			context,
			settingsCache: new SettingsSnapshotCache(static () => new JsonObject(), logger),
			backgroundTaskObserver
		);

		StandardErrorReader = new StandardErrorReader(context);

		Teardown = new SessionTeardown(
			context,
			protocolSender,
			StandardErrorReader,
			backgroundTaskObserver,
			shutdownRequestTimeout: shutdownRequestTimeout ?? TimeSpan.FromMilliseconds(1500),
			responsivenessProbe
		);
	}

	/// <summary>The teardown that disposes the sessions.</summary>
	internal SessionTeardown Teardown { get; }

	/// <summary>The capture that reads the standard error of a session and reports it.</summary>
	internal StandardErrorReader StandardErrorReader { get; }

	/// <summary>The lifetime of the client that the collaborators belong to.</summary>
	internal ClientLifetime Lifetime { get; }

	/// <summary>Makes the collaborators report that the owning client started disposal.</summary>
	internal void MarkClientDisposed() => _ = Lifetime.EnsureDisposedAsync(static () => Task.CompletedTask);

	/// <summary>
	/// Creates a session whose JSON-RPC instance writes to <paramref name="serverInputStream"/> and reads
	/// from <paramref name="serverOutputStream"/>.
	/// </summary>
	/// <remarks>
	/// A session created without a <paramref name="connection"/>
	/// carries a <see cref="RecordingLanguageServerConnection"/> over the same streams and process, because a session
	/// that a client creates always has a connection. The message handler logs to <paramref name="handlerLogger"/>,
	/// or nowhere when it is omitted.
	/// </remarks>
	internal static ConnectionSession CreateSession(
		long generation,
		Process? process,
		Stream serverOutputStream,
		Stream serverInputStream,
		ILanguageServerConnection? connection = null,
		ILogger? handlerLogger = null
	)
	{
		// The client's own handler, so the teardown drains the same outbound pipe that a client session writes through.
		var messageHandler = new TolerantHeaderDelimitedMessageHandler(
			writeStream: serverInputStream,
			readStream: serverOutputStream,
			formatter: new TolerantSystemTextJsonFormatter { JsonSerializerOptions = LspSerialization.ForMessages(NullLogger.Instance) },
			connectionGeneration: generation,
			logger: handlerLogger ?? NullLogger.Instance
		);

		var jsonRpc = new JsonRpc(messageHandler, new object());

		jsonRpc.StartListening();

		return new ConnectionSession(connectionGeneration: generation, process, readStream: serverOutputStream, writeStream: serverInputStream)
		{
			Connection = connection ?? new RecordingLanguageServerConnection(serverOutputStream, serverInputStream, process),
			MessageHandler = messageHandler,
			JsonRpc = jsonRpc,
			RpcCompletionTask = jsonRpc.Completion,
		};
	}
}
