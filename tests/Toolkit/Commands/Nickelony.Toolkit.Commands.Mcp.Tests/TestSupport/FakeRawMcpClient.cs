using System.IO.Pipes;
using System.Text;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Speaks the JSON-RPC lines of MCP over a pipe with no SDK client, as a client written against an older revision of the protocol does.
/// </summary>
/// <remarks>
/// The SDK client sends no cancellation notification when the token of a call is canceled, and agents do when a person interrupts a tool call.
/// </remarks>
internal sealed class FakeRawMcpClient : IAsyncDisposable
{
	/// <summary>The method of the notification that cancels a request, which the protocol spells with two l.</summary>
	public const string CancelMethod = "notifications/cancel" + "led";

	private readonly NamedPipeClientStream _pipe;
	private readonly StreamReader _reader;

	private FakeRawMcpClient(NamedPipeClientStream pipe)
	{
		_pipe = pipe;
		_reader = new StreamReader(pipe, new UTF8Encoding(false));
	}

	/// <summary>Connects to the pipe of a host and completes the initialization handshake of protocol revision 2025-06-18.</summary>
	public static async Task<FakeRawMcpClient> ConnectAsync(McpTestHost host)
	{
		NamedPipeClientStream pipe = McpTestHost.ConnectPipe(host.Name);
		await pipe.ConnectAsync(5000);

		var session = new FakeRawMcpClient(pipe);

		await session.SendAsync(
			"""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"raw","version":"1"}}}"""
		);

		await session.ReadLineAsync();
		await session.SendAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");

		return session;
	}

	public async Task SendAsync(string json)
	{
		await _pipe.WriteAsync(Encoding.UTF8.GetBytes(json + "\n"));
		await _pipe.FlushAsync();
	}

	public async Task<string> ReadLineAsync() =>
		await _reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)) ?? throw new EndOfStreamException("The server closed the pipe.");

	public async ValueTask DisposeAsync()
	{
		_reader.Dispose();
		await _pipe.DisposeAsync();
	}
}
