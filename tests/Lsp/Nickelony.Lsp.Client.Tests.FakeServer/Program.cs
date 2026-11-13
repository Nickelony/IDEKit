using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// Minimal LSP fake server for the real-process client tests. It speaks over stdio, or over one TCP connection on the loopback
// port after --tcp-port. Supports --exit-immediately (crash before the handshake) and --capabilities <json> (script the
// advertised capabilities).

Console.Error.WriteLine("fake-server stderr marker");

if (args.Contains("--exit-immediately", StringComparer.Ordinal))
{
	Console.Error.WriteLine("fake-server exiting immediately by request");
	Environment.Exit(3);
}

// The capability payload the server advertises in its initialize result. A host passes a JSON object after
// --capabilities so a real-process handshake can satisfy the client's default synchronization requirement
// without a test-only client option; the empty object keeps the no-synchronization and crash-path tests
// unchanged.
string capabilitiesJson = "{}";
int capabilitiesArgumentIndex = Array.IndexOf(args, "--capabilities");

if (capabilitiesArgumentIndex >= 0 && capabilitiesArgumentIndex + 1 < args.Length)
	capabilitiesJson = args[capabilitiesArgumentIndex + 1];

// --hang-after-initialize answers the initialize request and nothing after it, as a hung server does, so it also ignores shutdown and exit.
// --answer-ping keeps a hung server answering example/ping, so a responsiveness probe can tell it from a dead one.
// --cancel-ping answers example/ping with the RequestCancelled error instead of a result.
// --log-file <path> appends the method of every message the server reads, one per line.
bool hangAfterInitialize = args.Contains("--hang-after-initialize", StringComparer.Ordinal);
bool cancelPing = args.Contains("--cancel-ping", StringComparer.Ordinal);
bool answerPing = args.Contains("--answer-ping", StringComparer.Ordinal) || cancelPing;

string? logFile = null;
int logFileArgumentIndex = Array.IndexOf(args, "--log-file");

if (logFileArgumentIndex >= 0 && logFileArgumentIndex + 1 < args.Length)
	logFile = args[logFileArgumentIndex + 1];

// --tcp-port <port> listens on the loopback port and speaks the protocol over the first connection instead of stdio, after the delay
// that --listen-delay-ms <milliseconds> names. A server that already listens is the case where a client attaches.
// --request-after-initialized <method> <paramsJson> sends that request to the client once it sent initialized, and the log file
// receives the client's answer as a line that starts with "response ".
int? tcpPort = null;
int tcpPortArgumentIndex = Array.IndexOf(args, "--tcp-port");

if (tcpPortArgumentIndex >= 0 && tcpPortArgumentIndex + 1 < args.Length)
	tcpPort = int.Parse(args[tcpPortArgumentIndex + 1], CultureInfo.InvariantCulture);

int listenDelayMilliseconds = 0;
int listenDelayArgumentIndex = Array.IndexOf(args, "--listen-delay-ms");

if (listenDelayArgumentIndex >= 0 && listenDelayArgumentIndex + 1 < args.Length)
	listenDelayMilliseconds = int.Parse(args[listenDelayArgumentIndex + 1], CultureInfo.InvariantCulture);

string? requestMethod = null;
string requestParametersJson = "null";
int requestArgumentIndex = Array.IndexOf(args, "--request-after-initialized");

if (requestArgumentIndex >= 0 && requestArgumentIndex + 2 < args.Length)
{
	requestMethod = args[requestArgumentIndex + 1];
	requestParametersJson = args[requestArgumentIndex + 2];
}

bool initialized = false;

Stream stdin;
Stream stdout;

TcpListener? listener = null;
TcpClient? tcpClient = null;

if (tcpPort is int port)
{
	if (listenDelayMilliseconds > 0)
		await Task.Delay(listenDelayMilliseconds);

	listener = new TcpListener(IPAddress.Loopback, port);
	listener.Start();
	Console.Error.WriteLine("fake-server listening");

	tcpClient = await listener.AcceptTcpClientAsync();
	stdin = stdout = tcpClient.GetStream();
}
else
{
	stdin = Console.OpenStandardInput();
	stdout = Console.OpenStandardOutput();
}

while (true)
{
	string? message = await ReadMessageAsync(stdin);

	if (message is null)
		break;

	string? method;
	int? id;
	JsonNode? parameters = null;

	try
	{
		var node = JsonNode.Parse(message);

		method = node?["method"]?.GetValue<string>();
		id = node?["id"]?.GetValue<int>();
		parameters = node?["params"];
	}
	catch (JsonException)
	{
		continue;
	}
	catch (InvalidOperationException)
	{
		continue;
	}

	if (logFile is not null && method is not null)
		File.AppendAllText(logFile, method + "\n");

	if (logFile is not null && method is null && message.Contains("\"id\":9001", StringComparison.Ordinal))
		File.AppendAllText(logFile, "response " + message + "\n");

	// A response to a request of the server needs no answer.
	if (method is null)
		continue;

	if (hangAfterInitialize && initialized)
	{
		if (answerPing && method == "example/ping" && id is int pingId)
		{
			string answer = cancelPing
				? "\"error\":{\"code\":-32800,\"message\":\"Request canceled\"}"
				: "\"result\":null";

			await WriteMessageAsync(stdout, $"{{\"jsonrpc\":\"2.0\",\"id\":{pingId},{answer}}}");
		}

		continue;
	}

	switch (method)
	{
		case "initialize":
			initialized = true;

			if (id is int initializeId)
				await WriteMessageAsync(stdout, $"{{\"jsonrpc\":\"2.0\",\"id\":{initializeId},\"result\":{{\"capabilities\":{capabilitiesJson}}}}}");

			break;

		case "initialized":
			if (requestMethod is not null)
			{
				await WriteMessageAsync(
					stdout,
					$"{{\"jsonrpc\":\"2.0\",\"id\":9001,\"method\":\"{requestMethod}\",\"params\":{requestParametersJson}}}"
				);
			}

			break;

		case "shutdown":
			if (id is int shutdownId)
				await WriteMessageAsync(stdout, $"{{\"jsonrpc\":\"2.0\",\"id\":{shutdownId},\"result\":null}}");

			break;

		case "exit":
			return;

		case "example/echo":
			// Echoes the request parameters back so a real-process test can prove a request/response round trip
			// beyond the initialize handshake carries the caller payload over the stdio pipes.
			if (id is int echoId)
			{
				await WriteMessageAsync(
					stdout,
					$"{{\"jsonrpc\":\"2.0\",\"id\":{echoId},\"result\":{{\"echoed\":{parameters?.ToJsonString() ?? "null"}}}}}"
				);
			}

			break;

		default:
			// Requests that no case above handles are answered with a method-not-found error so a caller fails fast
			// instead of waiting for a response that never arrives; notifications (no id) stay ignored.
			if (id is int unknownMethodId)
			{
				await WriteMessageAsync(
					stdout,
					$"{{\"jsonrpc\":\"2.0\",\"id\":{unknownMethodId},\"error\":{{\"code\":-32601,\"message\":\"Method not found\"}}}}"
				);
			}

			break;
	}
}

static async Task<string?> ReadMessageAsync(Stream stream)
{
	int contentLength = -1;
	var header = new StringBuilder();

	while (true)
	{
		int value = stream.ReadByte();

		if (value < 0)
			return null;

		header.Append((char)value);

		if (header.Length >= 4 && header[^4] == '\r' && header[^3] == '\n' && header[^2] == '\r' && header[^1] == '\n')
			break;
	}

	foreach (string line in header.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
	{
		if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
			contentLength = int.Parse(line["Content-Length:".Length..].Trim(), CultureInfo.InvariantCulture);
	}

	if (contentLength < 0)
		return null;

	byte[] buffer = new byte[contentLength];
	int offset = 0;

	while (offset < contentLength)
	{
		int read = await stream.ReadAsync(buffer.AsMemory(offset, contentLength - offset));

		if (read <= 0)
			return null;

		offset += read;
	}

	return Encoding.UTF8.GetString(buffer);
}

static async Task WriteMessageAsync(Stream stream, string json)
{
	byte[] payload = Encoding.UTF8.GetBytes(json);
	byte[] header = Encoding.ASCII.GetBytes($"Content-Length: {payload.Length}\r\n\r\n");

	await stream.WriteAsync(header);
	await stream.WriteAsync(payload);

	await stream.FlushAsync();
}
