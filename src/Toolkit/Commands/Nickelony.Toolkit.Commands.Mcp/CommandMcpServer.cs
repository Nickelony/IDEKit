using System.IO.Pipes;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Serves the commands of a catalog to local AI agents as an MCP server, over a pipe that the current user can open.
/// </summary>
/// <remarks>
/// Nothing listens until a host calls <see cref="Start"/>.
/// Each agent gets a session of its own, and a session that ends leaves the others running. The commands an agent
/// reaches are those of the catalog of the runner that the host's rule exposes, and the server refuses interactive
/// commands and presets even then. The server runs one command that changes state at a time across all sessions. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsAgentBridgeGuide.md#the-agent-bridge">agent bridge guide</see>
/// owns the threat model and shows how <see cref="CommandMcpRelay"/> connects an agent's process to the pipe.
/// </remarks>
public sealed class CommandMcpServer : IAsyncDisposable
{
	private readonly string _pipeName;
	private readonly string _instructions;

	private readonly CommandMcpServerOptions _options;

	// The pipe is created through a function so a test can make the accept loop fail.
	private readonly Func<string, bool, NamedPipeServerStream> _createPipe;

	private readonly CommandMcpToolSet _tools;
	private readonly ILogger _logger;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly CancellationToken _lifetimeToken;

	// Each pipe instance holds a slot, the one that listens and each one that serves an agent, so the instances never pass MaxInstances.
	private readonly SemaphoreSlim _slots = new(UserPipeOperations.MaxInstances, UserPipeOperations.MaxInstances);

	// A session stays in the dictionary until its last line has run, and the gate closes when the disposal lists the sessions, so the list is complete.
	private readonly object _sessionsGate = new();
	private readonly Dictionary<long, Session> _sessions = [];

	private Task _acceptLoop = Task.CompletedTask;
	private long _lastSessionId;
	private bool _sessionsClosed;
	private int _isDisposed;

	private CommandMcpServer(
		string name,
		CommandRunner runner,
		Func<CommandDescriptor, bool> isExposed,
		CommandMcpServerOptions options,
		ILogger? logger,
		Func<string, bool, NamedPipeServerStream> createPipe
	)
	{
		_createPipe = createPipe;
		_lifetimeToken = _lifetime.Token;

		Name = name;

		_pipeName = CommandMcpPipe.PipeName(name);
		_logger = logger ?? NullLogger.Instance;
		_tools = new CommandMcpToolSet(runner, isExposed, options, logger: _logger);

		_options = options;

		string tools = runner.SupportsBatches ? $"{CommandMcpToolSet.Instructions}\n\n{CommandMcpToolSet.BatchInstructions}" : CommandMcpToolSet.Instructions;

		string policy = options.ApproveAsync is null
			? tools
			: $"{tools}\n\n{CommandMcpToolSet.ApprovalInstructions(options.ApprovalTimeout, options.RefusalCooldown)}";

		_instructions = string.IsNullOrWhiteSpace(options.Instructions) ? policy : $"{policy}\n\n{options.Instructions}";
	}

	/// <summary>
	/// The name the bridge was started with, which an agent sees as the server name and the relay of the application
	/// connects by.
	/// </summary>
	public string Name { get; }

	/// <summary>
	/// Starts serving the commands of a runner that a rule exposes and returns at once, while a background loop accepts
	/// the agents.
	/// </summary>
	/// <param name="name">
	/// The name of the bridge: a short run of letters, digits, <c>.</c>, <c>-</c> or <c>_</c>. An agent sees
	/// it as the server name, and <see cref="CommandMcpRelay.RunAsync(string, CancellationToken)"/> takes the same name
	/// to find the pipe.
	/// </param>
	/// <param name="runner">
	/// The runner of the host, so its dispatcher and undo step apply to an agent's
	/// run and its <see cref="CommandRunner.CommandRunCompleted"/> reports it. An agent reaches the
	/// <see cref="CommandRunner.Catalog"/> of the runner, narrowed by <paramref name="isExposed"/>.
	/// </param>
	/// <param name="isExposed">
	/// Decides whether an agent reaches a command. It has no default, so reaching every command is a visible
	/// <c>_ =&gt; true</c> in host code. A delegate that throws ends that call as <c>Failed</c> and exposes nothing.
	/// </param>
	/// <param name="options">
	/// The choices of the server, which set <see cref="CommandMcpServerOptions.ApproveAsync"/> or
	/// <see cref="CommandMcpServerOptions.ApproveEveryRun"/>. There is no default: <see cref="CommandMcpServerOptions.Default"/>
	/// sets neither, so it throws like any options that set neither.
	/// </param>
	/// <param name="logger">
	/// The logger that records connections and refusals, or <see langword="null"/> for none.
	/// </param>
	/// <returns>The running server, which the host disposes to stop it.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="runner"/>, <paramref name="isExposed"/> or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> is <see langword="null"/>, empty, too long or holds another character, or
	/// <paramref name="options"/> sets neither <see cref="CommandMcpServerOptions.ApproveAsync"/> nor
	/// <see cref="CommandMcpServerOptions.ApproveEveryRun"/>.
	/// </exception>
	/// <exception cref="IOException">Another process serves the name, or its pipe belongs to another user.</exception>
	/// <remarks>
	/// The call raises no <see cref="UnauthorizedAccessException"/>: a pipe of the name that another user owns is refused as
	/// the <see cref="IOException"/> above, so a host catches that one exception to tell that the name is taken.
	/// A command that the rule rejects is <c>NotFound</c> to an agent in the list, in a description
	/// and in a run, and the server logs a warning when an agent asks for one by id. The rule runs on a bridge thread,
	/// once per listed command and once per description or run, so it reads no UI state and stays cheap.
	/// </remarks>
	public static CommandMcpServer Start(
		string name,
		CommandRunner runner,
		Func<CommandDescriptor, bool> isExposed,
		CommandMcpServerOptions options,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(isExposed);
		ArgumentNullException.ThrowIfNull(options);

		UserPipeOperations.ValidateName(name, nameof(name));

		return StartCore(name, runner, isExposed, options, logger, createPipe: UserPipeOperations.CreateServer);
	}

	/// <summary>Starts a server whose pipes come from a function, so a test makes the accept loop fail.</summary>
	internal static CommandMcpServer StartCore(
		string name,
		CommandRunner runner,
		Func<CommandDescriptor, bool> isExposed,
		CommandMcpServerOptions options,
		ILogger? logger,
		Func<string, bool, NamedPipeServerStream> createPipe
	)
	{
		if (options.ApproveAsync is null && !options.ApproveEveryRun)
		{
			throw new ArgumentException(
				"The options set no way to approve a run. Set ApproveAsync to ask the user, or ApproveEveryRun to run every exposed command without a question.",
				nameof(options)
			);
		}

		var server = new CommandMcpServer(name, runner, isExposed, options, logger, createPipe);

		try
		{
			server.Listen();
		}
		catch
		{
			server._tools.Dispose();
			server._lifetime.Dispose();

			throw;
		}

		return server;
	}

	/// <summary>Raised when an agent connects and its session opens, before the agent finishes its handshake.</summary>
	/// <remarks>
	/// The event runs on a thread-pool thread, the one that serves the session, so a handler that shows
	/// anything marshals to its UI thread first. A handler that throws is logged and the session goes on.
	/// </remarks>
	public event EventHandler<AgentConnectedEventArgs>? AgentConnected;

	/// <summary>Raised after the session of an agent ended, whether the agent left or the server stopped it.</summary>
	/// <remarks>
	/// The event runs on the thread-pool thread that served the session, after its pipe is closed, and is raised
	/// once for each <see cref="AgentConnected"/>. A server that is disposed raises it for the sessions it ends,
	/// and <see cref="DisposeAsync"/> waits for the handler, so a handler must not wait for the disposal of its server.
	/// A handler that throws is logged.
	/// </remarks>
	public event EventHandler<AgentDisconnectedEventArgs>? AgentDisconnected;

	/// <summary>
	/// Raised when the accept loop stopped after an unexpected error and the server was not disposed.
	/// </summary>
	/// <remarks>
	/// No agent can connect after that, although the server object
	/// is still disposable and the pipe name stays served until it is disposed. A host that wants agents again disposes
	/// the server and starts another. The event runs once, on the thread-pool thread of the loop, and the sessions
	/// that are open go on. A handler that throws is logged. The handler runs inside the accept loop that
	/// <see cref="DisposeAsync"/> waits for, so it starts the disposal without waiting for it, for example through
	/// <c>Task.Run</c>, as <see cref="AgentDisconnected"/> says for its own case.
	/// </remarks>
	public event EventHandler<AcceptLoopStoppedEventArgs>? AcceptLoopStopped;

	/// <summary>
	/// Stops accepting agents, ends the sessions that are open and waits for the accept loop and the sessions,
	/// up to <see cref="CommandMcpServerOptions.ShutdownTimeout"/> in all.
	/// </summary>
	/// <remarks>
	/// A session counts as running until its pipe is closed, its <see cref="AgentDisconnected"/> handler returned
	/// and it logged its last line, so when this method returns within the timeout, no session runs, none can start
	/// and nothing is logged afterwards. A command whose handler ignores its token keeps running after the wait,
	/// and the bridge does not reach it. Disposing again does nothing.
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
			return;

		await _lifetime.CancelAsync().ConfigureAwait(false);

		Session[] sessions;

		// A connection that the loop accepts from here on starts no session, so the list below holds every session that can outlast the wait.
		lock (_sessionsGate)
		{
			_sessionsClosed = true;
			sessions = [.. _sessions.Values];
		}

		foreach (Session session in sessions)
			session.Pipe.Dispose();

		var finished = Task.WhenAll([_acceptLoop, .. sessions.Select(session => session.Task)]);

		if (await Task.WhenAny(finished, Task.Delay(_options.ShutdownTimeout)).ConfigureAwait(false) != finished)
		{
			_logger.LogWarning("The agent bridge '{Name}' stopped while a session was still running a command.", Name);
			return;
		}

		_tools.Dispose();
		_lifetime.Dispose();
	}

	private void Listen()
	{
		if (UserPipeOperations.IsServed(_pipeName))
			throw InUse(null);

		NamedPipeServerStream first;

		try
		{
			_slots.Wait();
			first = _createPipe(_pipeName, true);
		}
		catch (UnauthorizedAccessException exception)
		{
			throw InUse(exception);
		}

		_acceptLoop = Task.Run(() => AcceptAsync(first));
		_logger.LogInformation("The agent bridge '{Name}' is listening.", Name);
	}

	private IOException InUse(Exception? inner)
	{
		return new(
			$"The agent bridge name '{Name}' is already served, or its pipe belongs to another user. Give each running instance of the application its own name.",
			inner
		);
	}

	private async Task AcceptAsync(NamedPipeServerStream listening)
	{
		NamedPipeServerStream? current = listening;

		try
		{
			while (true)
			{
				if (!await WaitForAgentAsync(current, _lifetimeToken).ConfigureAwait(false) || !TryStartSession(current))
				{
					await current.DisposeAsync().ConfigureAwait(false);
					_slots.Release();
				}

				current = null;

				await _slots.WaitAsync(_lifetimeToken).ConfigureAwait(false);

				try
				{
					current = _createPipe(_pipeName, false);
				}
				catch
				{
					_slots.Release();
					throw;
				}
			}
		}
		catch (OperationCanceledException)
		{
			// The host disposed the server, which is how the loop ends.
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "The agent bridge '{Name}' stopped accepting agents.", Name);

			if (!_lifetimeToken.IsCancellationRequested)
				Raise(AcceptLoopStopped, new AcceptLoopStoppedEventArgs(exception));
		}
		finally
		{
			if (current is not null)
			{
				await current.DisposeAsync().ConfigureAwait(false);
				_slots.Release();
			}
		}
	}

	// A handler of the host runs on a thread of the server, so a failure of it must not end the session or the loop.
	private void Raise<TEventArgs>(EventHandler<TEventArgs>? handler, TEventArgs e)
	{
		try
		{
			handler?.Invoke(this, e);
		}
		catch (Exception exception)
		{
			_logger.LogWarning(exception, "A handler of an event of the agent bridge '{Name}' threw.", Name);
		}
	}

	// A connection that the pipe refuses, because its peer is another user, ends that attempt and not the loop.
	private async Task<bool> WaitForAgentAsync(NamedPipeServerStream listening, CancellationToken cancellationToken)
	{
		try
		{
			await listening.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (Exception exception) when (exception is UnauthorizedAccessException or IOException && !cancellationToken.IsCancellationRequested)
		{
			_logger.LogWarning(exception, "The agent bridge '{Name}' refused a connection.", Name);
			return false;
		}
	}

	/// <summary>
	/// Starts the session of an agent that connected, unless the disposal listed the sessions already.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the session runs
	/// and owns <paramref name="pipe"/>; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool TryStartSession(NamedPipeServerStream pipe)
	{
		lock (_sessionsGate)
		{
			if (_sessionsClosed)
				return false;

			long id = Interlocked.Increment(ref _lastSessionId);

			// The session removes itself under the same lock, so it cannot do that before the dictionary holds it.
			_sessions[id] = new Session(pipe, Task.Run(() => RunSessionAsync(id, pipe)));

			return true;
		}
	}

	private async Task RunSessionAsync(long id, NamedPipeServerStream pipe)
	{
		_logger.LogInformation("An agent connected to the agent bridge '{Name}'.", Name);
		Raise(AgentConnected, new AgentConnectedEventArgs(id));

		try
		{
			await new CommandMcpSession(pipe, Name, instructions: _instructions, tools: _tools, options: _options, logger: _logger)
				.RunAsync(_lifetimeToken)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The host disposed the server, or the agent went away while the session waited.
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "A session of the agent bridge '{Name}' ended with an error.", Name);
		}
		finally
		{
			try
			{
				await pipe.DisposeAsync().ConfigureAwait(false);
				_slots.Release();
				_logger.LogInformation("An agent disconnected from the agent bridge '{Name}'.", Name);
				Raise(AgentDisconnected, new AgentDisconnectedEventArgs(id));
			}
			finally
			{
				lock (_sessionsGate)
					_ = _sessions.Remove(id);
			}
		}
	}

	private sealed record Session(NamedPipeServerStream Pipe, Task Task);
}
