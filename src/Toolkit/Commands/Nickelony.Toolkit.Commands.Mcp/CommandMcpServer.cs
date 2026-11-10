using System.Collections.Concurrent;
using System.IO.Pipes;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>Serves the commands of a catalog to local AI agents as an MCP server, over a pipe that the current user can open.</summary>
/// <remarks>
/// Nothing listens until a host calls <see cref="Start"/>. Each agent gets a session of its own, and a session
/// that ends leaves the others running. The commands an agent reaches are those of the catalog of the runner that the host's rule exposes,
/// and the server refuses interactive commands and presets even then. The server runs one command that changes state at a time across all sessions.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#the-agent-bridge">commands guide</see> owns the threat model
/// and shows how <see cref="CommandMcpRelay"/> connects an agent's process to the pipe.
/// </remarks>
public sealed class CommandMcpServer : IAsyncDisposable
{
	private static readonly TimeSpan s_shutdownGrace = TimeSpan.FromSeconds(5);

	private readonly string _name;
	private readonly string _pipeName;
	private readonly string _instructions;

	private readonly CommandMcpServerOptions _options;

	private readonly CommandMcpToolSet _tools;
	private readonly ILogger _logger;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly CancellationToken _lifetimeToken;

	// Each pipe instance holds a slot, the one that listens and each one that serves an agent, so the instances never pass MaxInstances.
	private readonly SemaphoreSlim _slots = new(CommandMcpPipe.MaxInstances, CommandMcpPipe.MaxInstances);
	private readonly ConcurrentDictionary<long, Session> _sessions = new();

	private Task _acceptLoop = Task.CompletedTask;
	private long _lastSessionId;
	private int _isDisposed;

	private CommandMcpServer(
		string name,
		CommandRunner runner,
		Func<CommandDescriptor, bool> isExposed,
		CommandMcpServerOptions options,
		ILogger? logger
	)
	{
		_lifetimeToken = _lifetime.Token;
		_name = name;
		_pipeName = CommandMcpPipe.PipeName(name);
		_logger = logger ?? NullLogger.Instance;
		_tools = new CommandMcpToolSet(runner, isExposed, options, logger: _logger);

		_options = options;

		string policy = options.ApproveAsync is null
			? CommandMcpToolSet.Instructions
			: $"{CommandMcpToolSet.Instructions}\n\n{CommandMcpToolSet.ApprovalInstructions(options.ApprovalTimeout)}";

		_instructions = string.IsNullOrWhiteSpace(options.Instructions) ? policy : $"{policy}\n\n{options.Instructions}";
	}

	/// <summary>
	/// Starts serving the commands of a runner that a rule exposes and returns at once, while a background loop accepts the agents.
	/// </summary>
	/// <param name="name">
	/// The name of the bridge: a short run of letters, digits, <c>.</c>, <c>-</c> or <c>_</c>. An agent sees it as the server name,
	/// and <see cref="CommandMcpRelay.RunAsync(string, CancellationToken)"/> takes the same name to find the pipe.
	/// </param>
	/// <param name="runner">
	/// The runner of the host, so its dispatcher and undo step apply
	/// to an agent's run and its <see cref="CommandRunner.Ran"/> reports it. An agent reaches the <see cref="CommandRunner.Catalog"/> of the runner,
	/// narrowed by <paramref name="isExposed"/>.
	/// </param>
	/// <param name="isExposed">
	/// Decides whether an agent reaches a command. It has no default, so reaching every command is a visible <c>_ =&gt; true</c>
	/// in host code. A command it rejects is <c>NotFound</c> to an agent in the list, in a description and in a run, and the server logs a warning
	/// when an agent asks for one by id. It runs on a bridge thread, once per listed command and once per description or run, so it reads no UI state
	/// and stays cheap. A delegate that throws ends that call as <c>Failed</c> and exposes nothing.
	/// </param>
	/// <param name="options">The choices of the server, or <see langword="null"/> for <see cref="CommandMcpServerOptions.Default"/>.</param>
	/// <param name="logger">The logger that records connections and refusals, or <see langword="null"/> for none.</param>
	/// <returns>The running server, which the host disposes to stop it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="runner"/> or <paramref name="isExposed"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, too long or holds another character.</exception>
	/// <exception cref="IOException">Another process of the same user serves the name.</exception>
	public static CommandMcpServer Start(
		string name,
		CommandRunner runner,
		Func<CommandDescriptor, bool> isExposed,
		CommandMcpServerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(isExposed);

		CommandMcpPipe.ValidateName(name, nameof(name));

		var server = new CommandMcpServer(name, runner, isExposed, options: options ?? CommandMcpServerOptions.Default, logger);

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

	/// <summary>Stops accepting agents, ends the sessions that are open and waits a few seconds for their handlers to finish.</summary>
	/// <remarks>
	/// A command whose handler ignores its token keeps running after the wait, and the bridge does not reach it. Disposing again does nothing.
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
			return;

		await _lifetime.CancelAsync().ConfigureAwait(false);

		// The accept loop starts every session, so the sessions are final once it has ended and none can start after the snapshot below.
		await Task.WhenAny(_acceptLoop, Task.Delay(s_shutdownGrace)).ConfigureAwait(false);

		foreach (Session session in _sessions.Values)
			session.Pipe.Dispose();

		Task[] running = [_acceptLoop, .. _sessions.Values.Select(session => session.Task)];
		var finished = Task.WhenAll(running);

		if (await Task.WhenAny(finished, Task.Delay(s_shutdownGrace)).ConfigureAwait(false) != finished)
		{
			_logger.LogWarning("The agent bridge '{Name}' stopped while a session was still running a command.", _name);
			return;
		}

		_tools.Dispose();
		_lifetime.Dispose();
	}

	private void Listen()
	{
		if (CommandMcpPipe.IsServed(_pipeName))
			throw InUse(null);

		NamedPipeServerStream first;

		try
		{
			_slots.Wait();
			first = CommandMcpPipe.CreateServer(_pipeName, isFirstInstance: true);
		}
		catch (UnauthorizedAccessException exception)
		{
			throw InUse(exception);
		}

		_acceptLoop = Task.Run(() => AcceptAsync(first));
		_logger.LogInformation("The agent bridge '{Name}' is listening.", _name);
	}

	private IOException InUse(Exception? inner)
	{
		return new(
			$"The agent bridge name '{_name}' is already served, or its pipe belongs to another user. Give each running instance of the application its own name.",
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
				if (await WaitForAgentAsync(current, _lifetimeToken).ConfigureAwait(false))
				{
					StartSession(current);
				}
				else
				{
					await current.DisposeAsync().ConfigureAwait(false);
					_slots.Release();
				}

				current = null;

				await _slots.WaitAsync(_lifetimeToken).ConfigureAwait(false);

				try
				{
					current = CommandMcpPipe.CreateServer(_pipeName, isFirstInstance: false);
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
			_logger.LogError(exception, "The agent bridge '{Name}' stopped accepting agents.", _name);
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
			_logger.LogWarning(exception, "The agent bridge '{Name}' refused a connection.", _name);
			return false;
		}
	}

	private void StartSession(NamedPipeServerStream pipe)
	{
		long id = Interlocked.Increment(ref _lastSessionId);

		// The session starts only after the publish below, so its finally block cannot remove an entry that is not there yet.
		var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var task = Task.Run(async () =>
		{
			await started.Task.ConfigureAwait(false);
			await RunSessionAsync(id, pipe).ConfigureAwait(false);
		});

		_sessions[id] = new Session(pipe, task);
		started.SetResult();
	}

	private async Task RunSessionAsync(long id, NamedPipeServerStream pipe)
	{
		_logger.LogInformation("An agent connected to the agent bridge '{Name}'.", _name);

		try
		{
			await new CommandMcpSession(pipe, name: _name, instructions: _instructions, tools: _tools, options: _options, logger: _logger).RunAsync(
				_lifetimeToken
			).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The host disposed the server, or the agent went away while the session waited.
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "A session of the agent bridge '{Name}' ended with an error.", _name);
		}
		finally
		{
			await pipe.DisposeAsync().ConfigureAwait(false);
			_sessions.TryRemove(id, out _);
			_slots.Release();
			_logger.LogInformation("An agent disconnected from the agent bridge '{Name}'.", _name);
		}
	}

	private sealed record Session(NamedPipeServerStream Pipe, Task Task);
}
