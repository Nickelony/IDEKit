using System.IO.Pipes;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>Starts a server on a pipe of its own and connects stock MCP clients to it through the real pipe, as an agent does through the relay.</summary>
internal sealed class McpTestHost : IAsyncDisposable
{
	private readonly List<RanEventArgs> _ran = [];
	private readonly List<(McpClient Client, NamedPipeClientStream Pipe)> _clients = [];

	private McpTestHost(string name, CommandRunner runner, CommandMcpServer server)
	{
		Name = name;
		Runner = runner;
		Server = server;
		runner.Ran += (_, e) =>
		{
			lock (_ran)
				_ran.Add(e);
		};
	}

	public string Name { get; }

	public CommandRunner Runner { get; }

	public CommandMcpServer Server { get; }

	/// <summary>The runs the runner reported, in order, which is the audit trail of the agents.</summary>
	public IReadOnlyList<RanEventArgs> Ran
	{
		get
		{
			lock (_ran)
				return [.. _ran];
		}
	}

	/// <summary>Creates a name no other test uses, so tests that run in parallel never share a pipe.</summary>
	public static string UniqueName() => $"t{Guid.NewGuid():N}"[..20];

	/// <param name="commands">The commands of the catalog.</param>
	/// <param name="options">The options of the runner, such as a dispatcher.</param>
	/// <param name="bridgeCatalog">The catalog the bridge serves when it differs from the runner's, or <see langword="null"/> for the same.</param>
	public static McpTestHost Start(
		IReadOnlyList<CommandDescriptor> commands,
		CommandRunnerOptions? options = null,
		ICommandCatalog? bridgeCatalog = null,
		string? instructions = null,
		ILogger? logger = null,
		string? name = null
	)
	{
		name ??= UniqueName();

		var catalog = new CommandCatalog(commands);
		var runner = new CommandRunner(catalog, options);
		CommandMcpServer server = CommandMcpServer.Start(name, runner, bridgeCatalog ?? catalog, instructions, logger);

		return new McpTestHost(name, runner, server);
	}

	/// <summary>Connects a client to the pipe and completes the MCP handshake.</summary>
	public async Task<McpClient> ConnectAsync()
	{
		NamedPipeClientStream pipe = ConnectPipe(Name);
		await pipe.ConnectAsync(5000);

		McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe));

		lock (_clients)
			_clients.Add((client, pipe));

		return client;
	}

	/// <summary>Closes the connection of a client, as an agent does when it exits: the client, and then its end of the pipe.</summary>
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
	public static NamedPipeClientStream ConnectPipe(string name) =>
		new(".", CommandMcpPipe.PipeName(name), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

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
	public static async Task<CallToolResult> CallAsync(this McpClient client, string tool, string argumentsJson = "{}", CancellationToken cancellationToken = default)
	{
		using JsonDocument document = JsonDocument.Parse(argumentsJson);

		var arguments = document.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.Clone());

		return await client.CallToolAsync(new CallToolRequestParams { Name = tool, Arguments = arguments }, cancellationToken);
	}

	/// <summary>The text of the first content block of a result.</summary>
	public static string Text(this CallToolResult result) => ((TextContentBlock)result.Content[0]).Text;
}
