using System.IO.Pipes;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Starts a server on a pipe of its own and connects stock MCP clients to it through the real pipe, as an agent
/// does through the relay.
/// </summary>
internal sealed class McpTestHost : IAsyncDisposable
{
	private readonly List<CommandRunCompletedEventArgs> _ran = [];
	private readonly List<(McpClient Client, NamedPipeClientStream Pipe)> _clients = [];

	private McpTestHost(string name, CommandRunner runner, CommandMcpServer server)
	{
		Name = name;
		Runner = runner;
		Server = server;

		runner.CommandRunCompleted += (_, e) =>
		{
			lock (_ran)
				_ran.Add(e);
		};
	}

	public string Name { get; }

	public CommandRunner Runner { get; }

	public CommandMcpServer Server { get; }

	/// <summary>The runs the runner reported, in order, which is the audit trail of the agents.</summary>
	public IReadOnlyList<CommandRunCompletedEventArgs> Ran
	{
		get
		{
			lock (_ran)
				return [.. _ran];
		}
	}

	/// <summary>Creates a name no other test uses, so tests that run in parallel never share a pipe.</summary>
	public static string UniqueName() => $"t{Guid.NewGuid():N}"[..20];

	/// <param name="commands">The commands of the catalog of the runner.</param>
	/// <param name="options">The options of the runner, such as a dispatcher.</param>
	/// <param name="isExposed">
	/// The rule that picks the commands an agent reaches, or <see langword="null"/> to expose every command.
	/// </param>
	/// <param name="instructions">The text of the host for the agent, or <see langword="null"/> for none.</param>
	/// <param name="logger">The logger of the server, or <see langword="null"/> for none.</param>
	/// <param name="name">The name of the bridge, or <see langword="null"/> for a name no other test uses.</param>
	/// <param name="catalog">
	/// A catalog of its own for the runner in place of one over <paramref name="commands"/>, such as one that changes
	/// while the server runs.
	/// </param>
	/// <param name="serverOptions">
	/// The options of the server in place of ones that carry <paramref name="instructions"/>.
	/// </param>
	public static McpTestHost Start(
		IReadOnlyList<CommandDescriptor> commands,
		CommandRunnerOptions? options = null,
		Func<CommandDescriptor, bool>? isExposed = null,
		string? instructions = null,
		ILogger? logger = null,
		string? name = null,
		ICommandCatalog? catalog = null,
		CommandMcpServerOptions? serverOptions = null
	)
	{
		name ??= UniqueName();

		var runner = new CommandRunner(catalog ?? new CommandCatalog(commands), options);

		CommandMcpServerOptions serverOptionsToUse = serverOptions ?? new CommandMcpServerOptions { Instructions = instructions };

		// The server refuses options that set no way to approve a run, so a test that asks no question approves every run.
		if (serverOptionsToUse.ApproveAsync is null && !serverOptionsToUse.ApproveEveryRun)
			serverOptionsToUse = serverOptionsToUse with { ApproveEveryRun = true };

		var server = CommandMcpServer.Start(
			name,
			runner,
			isExposed: isExposed ?? (_ => true),
			options: serverOptionsToUse,
			logger
		);

		return new McpTestHost(name, runner, server);
	}

	/// <summary>Connects a client to the pipe and completes the MCP handshake.</summary>
	/// <param name="clientName">The name the client gives itself, or <see langword="null"/> for the default of the library.</param>
	public async Task<McpClient> ConnectAsync(string? clientName = null)
	{
		NamedPipeClientStream pipe = ConnectPipe(Name);
		await pipe.ConnectAsync(5000);

		McpClientOptions? options = clientName is null ? null : new McpClientOptions { ClientInfo = new Implementation { Name = clientName, Version = "1" } };
		McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe), options);

		lock (_clients)
			_clients.Add((client, pipe));

		return client;
	}

	/// <summary>
	/// Closes the connection of a client, as an agent does when it exits: the client, and then its end of the pipe.
	/// </summary>
	public async Task DisconnectAsync(McpClient client)
	{
		NamedPipeClientStream? pipe;

		lock (_clients)
		{
			pipe = _clients.Find(entry => entry.Client == client).Pipe;
			_clients.RemoveAll(entry => entry.Client == client);
		}

		await client.DisposeAsync();

		if (pipe is not null)
			await pipe.DisposeAsync();
	}

	/// <summary>Opens a raw client end of the pipe of a name, which a test reads or closes itself.</summary>
	public static NamedPipeClientStream ConnectPipe(string name)
	{
		return new(
			serverName: ".",
			pipeName: CommandMcpPipe.PipeName(name),
			direction: PipeDirection.InOut,
			options: PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
		);
	}

	public async ValueTask DisposeAsync()
	{
		(McpClient Client, NamedPipeClientStream Pipe)[] clients;

		lock (_clients)
			clients = [.. _clients];

		foreach ((McpClient client, NamedPipeClientStream pipe) in clients)
		{
			await client.DisposeAsync();
			await pipe.DisposeAsync();
		}

		await Server.DisposeAsync();
	}
}

/// <summary>Calls the tools of the bridge from a test.</summary>
internal static class McpTestExtensions
{
	public static async Task<CallToolResult> CallAsync(
		this McpClient client,
		string tool,
		string argumentsJson = "{}",
		CancellationToken cancellationToken = default
	)
	{
		using var document = JsonDocument.Parse(argumentsJson);

		var arguments = document.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.Clone());

		return await client.CallToolAsync(new CallToolRequestParams { Name = tool, Arguments = arguments }, cancellationToken);
	}

	/// <summary>The text of the first content block of a result.</summary>
	public static string Text(this CallToolResult result) => ((TextContentBlock)result.Content[0]).Text;
}
