using System.Diagnostics;
using System.Text.Json;
using Nickelony.Lsp.Protocol;
using StreamJsonRpc;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Assembles the connection sessions of <see cref="ILanguageServerClient"/> around the connections that the client's
/// transport returns.
/// </summary>
/// <remarks>
/// The factory reports a process exit or a JSON-RPC disconnect
/// only by calling the handler it was given for that event. The order of the steps and the reason for it live
/// in the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ClientInternals.md">client internals guide</see>.
/// </remarks>
internal sealed class ConnectionSessionFactory
{
	private readonly ConnectionCollaboratorContext _context;
	private readonly ConnectionState _connectionState;
	private readonly ServerMessageRouter _serverMessageRouter;
	private readonly SettingsSnapshotCache _settingsSnapshotCache;
	private readonly StandardErrorReader _standardErrorReader;
	private readonly ILogger _logger;
	private readonly Action<ConnectionSession> _handleProcessExited;
	private readonly Action<ConnectionSession, JsonRpcDisconnectedEventArgs> _handleJsonRpcDisconnected;
	private readonly Action<ConnectionSession, ServerOutputLimitException> _handleServerOutputLimit;
	private readonly int? _maxFrameBytes;
	private readonly HangReportOptions _hangReport;

	private readonly Lazy<JsonSerializerOptions> _serializerOptions;

	/// <param name="context">
	/// The shared connection-collaborator context, which the created session targets also receive.
	/// </param>
	/// <param name="serverMessageRouter">Receives server messages for the created session targets.</param>
	/// <param name="settingsSnapshotCache">Answers the configuration requests of the created session targets.</param>
	/// <param name="standardErrorReader">Reads the standard error of the started sessions.</param>
	/// <param name="handleProcessExited">
	/// Handles the exit of the server process of a session with its JSON-RPC instance attached.
	/// </param>
	/// <param name="handleJsonRpcDisconnected">
	/// Handles the disconnection of the JSON-RPC instance of an attached session.
	/// </param>
	/// <param name="handleServerOutputLimit">
	/// Handles a server of a session that exceeds a bound while the standard-error reader reads it.
	/// </param>
	/// <param name="hangReport">
	/// Decides whether the handler of a session keeps its messages for a hang report, and how many.
	/// </param>
	internal ConnectionSessionFactory(
		ConnectionCollaboratorContext context,
		ServerMessageRouter serverMessageRouter,
		SettingsSnapshotCache settingsSnapshotCache,
		StandardErrorReader standardErrorReader,
		Action<ConnectionSession> handleProcessExited,
		Action<ConnectionSession, JsonRpcDisconnectedEventArgs> handleJsonRpcDisconnected,
		Action<ConnectionSession, ServerOutputLimitException> handleServerOutputLimit,
		HangReportOptions hangReport
	)
	{
		_hangReport = hangReport;
		_context = context;
		_connectionState = context.State;
		_serverMessageRouter = serverMessageRouter;
		_settingsSnapshotCache = settingsSnapshotCache;
		_standardErrorReader = standardErrorReader;
		_logger = context.Logger;
		_handleProcessExited = handleProcessExited;
		_handleJsonRpcDisconnected = handleJsonRpcDisconnected;
		_handleServerOutputLimit = handleServerOutputLimit;
		_maxFrameBytes = context.ServerOutput.MaxFrameBytes;
		_serializerOptions = new Lazy<JsonSerializerOptions>(() => LspSerialization.ForMessages(_logger));
	}

	/// <summary>Creates a connection session that owns an opened connection.</summary>
	/// <param name="connection">The open connection returned by the client's transport.</param>
	internal ConnectionSession Create(ILanguageServerConnection connection)
	{
		long generation = _connectionState.NextConnectionGeneration();

		return new ConnectionSession(
			connectionGeneration: generation,
			process: connection.Process,
			readStream: connection.ReadStream,
			writeStream: connection.WriteStream
		)
		{
			Connection = connection,
		};
	}

	/// <summary>
	/// Attaches the message handler, the RPC target, the JSON-RPC instance and the process-exit callback to a session
	/// before it becomes active.
	/// </summary>
	/// <param name="session">The session to attach them to.</param>
	internal void AttachJsonRpc(ConnectionSession session)
	{
		Process? process = session.Process;

		session.MessageHandler = CreateMessageHandler(
			writeStream: session.WriteStream,
			readStream: session.ReadStream,
			connectionGeneration: session.ConnectionGeneration,
			limitExceeded: session.RecordServerOutputFailure
		);

		session.RpcTarget = CreateRpcTarget(session.ConnectionGeneration, session.EndedToken);
		session.JsonRpc = CreateJsonRpc(session);
		session.RpcCompletionTask = session.JsonRpc.Completion;

		session.ProcessExitedHandler = (_, _) => _handleProcessExited(session);

		if (process is not null)
		{
			// The subscription must precede the raising-events flag: an exit between Start() and the subscription is
			// otherwise lost, and a grandchild holding stdout open would leave a dead server looking ready. An exit
			// that already happened is caught by ConnectionSession.HasProcessExited once the session becomes
			// active; the flag is also required for a custom transport whose Process does not set it.
			process.Exited += session.ProcessExitedHandler;
			process.EnableRaisingEvents = true;
		}
	}

	/// <summary>Creates the RPC target exposed to the language server for one connection generation.</summary>
	/// <param name="connectionGeneration">The connection generation that owns the RPC target.</param>
	/// <param name="sessionEnded">
	/// A token that is canceled when the session of the connection ends, which cancels the hooks the target waits on.
	/// </param>
	internal ClientRpcTarget CreateRpcTarget(long connectionGeneration, CancellationToken sessionEnded = default)
	{
		return new(
			context: _context,
			serverMessageRouter: _serverMessageRouter,
			settingsSnapshotCache: _settingsSnapshotCache,
			messageOptions: _serializerOptions.Value,
			connectionGeneration,
			sessionEnded
		);
	}

	/// <summary>
	/// Starts the JSON-RPC listener and the background standard-error loop of a session that has its JSON-RPC
	/// instance attached.
	/// </summary>
	/// <param name="session">The session to start listening on.</param>
	internal void StartListening(ConnectionSession session)
	{
		JsonRpc jsonRpc =
			session.JsonRpc ?? throw new InvalidOperationException("The language server connection session is missing a JSON-RPC instance.");

		jsonRpc.StartListening();
		session.StandardErrorLoopTask = _standardErrorReader.Start(session, limitExceeded: exception => _handleServerOutputLimit(session, exception));
	}

	/// <summary>Creates the JSON-RPC message handler for the connection streams.</summary>
	/// <param name="writeStream">The writable stream carrying host requests to the server.</param>
	/// <param name="readStream">The readable stream carrying server responses back to the host.</param>
	/// <param name="connectionGeneration">The connection generation that the handler's failure logs name.</param>
	/// <param name="limitExceeded">
	/// Receives the failure of a frame past the bound before the read
	/// fails with it, or <see langword="null"/> for none.
	/// </param>
	/// <remarks>
	/// A single undecodable server frame cannot fault the connection,
	/// and the handler leaves both streams open for the connection to release. The options are built
	/// once per client by <see cref="LspSerialization.ForMessages"/> and reused for every session.
	/// A frame past <see cref="LanguageServerOutputOptions.MaxFrameBytes"/> faults the connection before the handler
	/// buffers its content.
	/// </remarks>
	internal TolerantHeaderDelimitedMessageHandler CreateMessageHandler(
		Stream writeStream,
		Stream readStream,
		long connectionGeneration,
		Action<ServerOutputLimitException>? limitExceeded = null
	)
	{
		// The formatter sees the encoded form of every message, so it feeds the tracker of the hang report. It also reads the messages in the order the
		// server sent them, so it hands the partial results to their subscribers before the response that follows them.
		var formatter = new TolerantSystemTextJsonFormatter
		{
			JsonSerializerOptions = _serializerOptions.Value,

			PartialResultDelivery = (token, value) =>
				_context.CanAcceptServerMessagesForGeneration(connectionGeneration) && _serverMessageRouter.PartialResults.TryDeliver(token, value),

			WireTraffic =
				_hangReport.MaxRecentMessagesPerDirection > 0
					? new WireTrafficTracker(
						options: _hangReport,
						maxLoggedTextCharacters: _context.ServerOutput.MaxLoggedTextCharacters,
						connectionGeneration,
						timeProvider: _context.TimeProvider,
						logger: _logger
					)
					: null,
		};

		Stream boundedReadStream = _maxFrameBytes is { } maxFrameBytes ? new FrameBoundedReadStream(readStream, maxFrameBytes, limitExceeded) : readStream;

		// The tolerant handler keeps one undecodable server frame (for example a "params" string) from faulting the
		// whole connection; see its documentation for the exact recovery scope.
		return new TolerantHeaderDelimitedMessageHandler(
			writeStream,
			readStream: boundedReadStream,
			formatter,
			connectionGeneration,
			logger: _logger
		);
	}

	/// <summary>Creates the JSON-RPC instance bound to the supplied session.</summary>
	/// <param name="session">The connection session.</param>
	internal JsonRpc CreateJsonRpc(ConnectionSession session)
	{
		HeaderDelimitedMessageHandler messageHandler =
			session.MessageHandler
			?? throw new InvalidOperationException("The language server connection session is missing a JSON-RPC message handler.");

		ClientRpcTarget rpcTarget =
			session.RpcTarget ?? throw new InvalidOperationException("The language server connection session is missing a JSON-RPC target.");

		var jsonRpc = new JsonRpc(messageHandler, rpcTarget);

		HostServerMessageTarget.Register(
			jsonRpc,
			hooks: _context.Hooks,
			canAcceptServerMessagesForGeneration: _context.CanAcceptServerMessagesForGeneration,
			connectionGeneration: session.ConnectionGeneration,
			logger: _logger,
			lifetime: _context.Lifetime,
			sessionEnded: session.EndedToken
		);

		jsonRpc.Disconnected += (_, eventArgs) => _handleJsonRpcDisconnected(session, eventArgs);
		return jsonRpc;
	}
}
