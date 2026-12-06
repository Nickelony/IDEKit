using System.IO.Pipes;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Nickelony.Toolkit.Commands.Mcp;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// Serves the commands of a test host through the agent bridge on a pipe of its own and connects a stock MCP
/// client to it, as an agent connects through the relay.
/// </summary>
internal sealed class EditorMcpTestHost : IAsyncDisposable
{
	// The prefix that CommandMcpPipe gives the pipe of the bridge, which that package keeps internal.
	private const string PipePrefix = "nmcp";

	private readonly CommandMcpServer _server;
	private readonly string _name;
	private readonly List<(McpClient Client, NamedPipeClientStream Pipe)> _clients = [];

	private EditorMcpTestHost(CommandMcpServer server, string name)
	{
		_server = server;
		_name = name;
	}

	/// <summary>
	/// Starts the bridge over the runner of a host, exposing every command, on a name no other test uses.
	/// </summary>
	internal static EditorMcpTestHost Start(EditorCommandTestHost host)
	{
		string name = $"t{Guid.NewGuid():N}"[..20];

		return new EditorMcpTestHost(
			CommandMcpServer.Start(name, runner: host.Runner, isExposed: _ => true, options: new CommandMcpServerOptions { ApproveEveryRun = true }, logger: null),
			name
		);
	}

	/// <summary>Connects a client to the pipe and completes the MCP handshake.</summary>
	internal async Task<McpClient> ConnectAsync()
	{
		NamedPipeClientStream pipe = UserPipeOperations.CreateClient(UserPipeOperations.PipeName(PipePrefix, _name));

		await pipe.ConnectAsync(5000);

		McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe));

		_clients.Add((client, pipe));

		return client;
	}

	/// <summary>Calls a tool of the bridge with arguments written as JSON.</summary>
	internal static async Task<CallToolResult> CallAsync(McpClient client, string tool, string argumentsJson = "{}")
	{
		using var document = JsonDocument.Parse(argumentsJson);

		var arguments = document.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.Clone());

		return await client.CallToolAsync(new CallToolRequestParams { Name = tool, Arguments = arguments });
	}

	/// <summary>The text of the first content block of a result.</summary>
	internal static string TextOf(CallToolResult result) => ((TextContentBlock)result.Content[0]).Text;

	public async ValueTask DisposeAsync()
	{
		foreach ((McpClient client, NamedPipeClientStream pipe) in _clients)
		{
			await client.DisposeAsync();
			await pipe.DisposeAsync();
		}

		await _server.DisposeAsync();
	}
}
