using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Speaks the JSON-RPC lines of MCP over a pipe with no SDK client, as a client written against an older revision
/// of the protocol does.
/// </summary>
/// <remarks>
/// The SDK client sends no cancellation notification when the token of a call is canceled, and agents do when the user
/// interrupts a tool call. The SDK client also handles each incoming message on a task of its own and drops a progress
/// notification that its handler reaches after the answer completed the call, so a test of the order or the arrival
/// of progress reads the lines here.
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

	/// <summary>
	/// Connects to the pipe of a host and completes the initialization handshake of protocol revision 2025-06-18.
	/// </summary>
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

	/// <summary>Sends a call of a command tool that asks for progress.</summary>
	/// <param name="requestId">The id of the request, which the answer repeats.</param>
	/// <param name="tool">The name of the tool.</param>
	/// <param name="commandId">The id of the command to call.</param>
	public async Task SendCallWithProgressAsync(int requestId, string tool, string commandId)
	{
		await SendAsync(
			$$$$"""{"jsonrpc":"2.0","id":{{{{requestId}}}},"method":"tools/call","params":{"name":"{{{{tool}}}}","arguments":{"id":"{{{{commandId}}}}"},"_meta":{"progressToken":"progress-{{{{requestId}}}}"}}}"""
		);
	}

	/// <summary>
	/// Reads the next message and returns it as a progress notification, failing when it is anything else.
	/// </summary>
	public async Task<ProgressMessage> ReadProgressAsync()
	{
		string line = await ReadLineAsync();

		using var document = JsonDocument.Parse(line);

		JsonElement root = document.RootElement;

		Assert.IsTrue(
			root.TryGetProperty("method", out JsonElement method) && method.GetString() == "notifications/progress",
			$"Expected a progress notification, read: {line}"
		);

		JsonElement parameters = root.GetProperty("params");

		return new ProgressMessage(
			Progress: parameters.GetProperty("progress").GetSingle(),
			Total: parameters.TryGetProperty("total", out JsonElement total) && total.ValueKind is JsonValueKind.Number ? total.GetSingle() : null,
			Message: parameters.TryGetProperty("message", out JsonElement message) ? message.GetString() : null
		);
	}

	/// <summary>
	/// Reads the next message and returns it as the answer to a request, failing when it is anything else.
	/// </summary>
	/// <param name="requestId">The id of the request.</param>
	/// <returns>The text of the first content block of the answer, and whether the tool reported an error.</returns>
	public async Task<AnswerMessage> ReadAnswerAsync(int requestId)
	{
		string line = await ReadLineAsync();

		using var document = JsonDocument.Parse(line);

		Assert.IsTrue(
			document.RootElement.TryGetProperty("id", out JsonElement id) && id.ValueKind is JsonValueKind.Number && id.GetInt32() == requestId,
			$"Expected the answer to request {requestId}, read: {line}"
		);

		JsonElement result = document.RootElement.GetProperty("result");

		return new AnswerMessage(
			Text: result.GetProperty("content")[0].GetProperty("text").GetString()!,
			IsError: result.TryGetProperty("isError", out JsonElement isError) && isError.GetBoolean()
		);
	}

	/// <summary>The answer to a tool call as it left the server.</summary>
	public sealed record AnswerMessage(string Text, bool IsError);

	/// <summary>The content of a progress notification as it left the server.</summary>
	public sealed record ProgressMessage(float Progress, float? Total, string? Message);

	public async ValueTask DisposeAsync()
	{
		_reader.Dispose();
		await _pipe.DisposeAsync();
	}
}
