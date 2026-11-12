using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;
using StreamJsonRpc;
using StreamJsonRpc.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>A System.Text.Json formatter that reads a message whose <c>params</c> member is <c>null</c> as a message without parameters.</summary>
/// <remarks>
/// The base formatter rejects a <c>null</c> <c>params</c>, which servers such as LuaLS
/// send for a parameterless request like <c>workspace/semanticTokens/refresh</c>. JSON-RPC allows the member to be omitted, so the frame is decoded
/// again without it and the request reaches its RPC method and gets a response. The interface members are implemented again because the base
/// implements them as non-virtual.
/// </remarks>
internal sealed class TolerantSystemTextJsonFormatter : SystemTextJsonFormatter, IJsonRpcMessageTextFormatter
{
	/// <summary>
	/// The tracker that receives the encoded form of every message the formatter reads and writes, or <see langword="null"/> for none.
	/// </summary>
	internal WireTrafficTracker? WireTraffic { get; init; }

	/// <summary>
	/// Receives the token and the value of every <c>$/progress</c> notification as the formatter reads it, and reports whether a subscriber
	/// took the value, or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// The formatter reads the messages in the order the server sent them, on the thread that reads the connection, so a subscriber has the value
	/// of a notification before the formatter reads the response that follows it.
	/// </remarks>
	internal Func<string, JsonElement, bool>? PartialResultDelivery { get; init; }

	/// <summary>Reads the token of a <c>$/progress</c> notification, which the protocol lets be a string or an integer.</summary>
	/// <param name="token">The <c>token</c> member of the notification.</param>
	/// <returns>The token spelled as a string, or <see langword="null"/> when the member is neither a string nor an integer.</returns>
	internal static string? ReadProgressToken(JsonElement token)
	{
		return token.ValueKind switch
		{
			JsonValueKind.String => token.GetString(),
			JsonValueKind.Number when token.TryGetInt64(out long number) => number.ToString(CultureInfo.InvariantCulture),
			_ => null,
		};
	}

	JsonRpcMessage IJsonRpcMessageFormatter.Deserialize(ReadOnlySequence<byte> contentBuffer) =>
		((IJsonRpcMessageTextFormatter)this).Deserialize(contentBuffer, Encoding);

	JsonRpcMessage IJsonRpcMessageTextFormatter.Deserialize(ReadOnlySequence<byte> contentBuffer, Encoding encoding)
	{
		JsonRpcMessage message = DeserializeTolerantly(contentBuffer, encoding);
		WireTraffic?.RecordReceived(message, contentBuffer, encoding);

		if (PartialResultDelivery is { } deliver && message is JsonRpcRequest { IsNotification: true, Method: LspMethodNames.Progress })
			DeliverPartialResult(contentBuffer, deliver);

		return message;
	}

	void IJsonRpcMessageFormatter.Serialize(IBufferWriter<byte> bufferWriter, JsonRpcMessage message)
	{
		if (WireTraffic is not { } wireTraffic)
		{
			Serialize(bufferWriter, message);
			return;
		}

		// The tracker reads the encoded form, so the message is encoded once into a buffer that the writer and the tracker then share.
		var encoded = new ArrayBufferWriter<byte>();
		Serialize(encoded, message);

		bufferWriter.Write(encoded.WrittenSpan);
		wireTraffic.RecordSent(message, new ReadOnlySequence<byte>(encoded.WrittenMemory), Encoding);
	}

	// Reads the token and the value of a progress notification from its encoded form, where the value keeps the shape the server sent.
	private static void DeliverPartialResult(ReadOnlySequence<byte> contentBuffer, Func<string, JsonElement, bool> deliver)
	{
		try
		{
			// The base formatter reads UTF-8 only, so a frame it accepted is UTF-8.
			using var document = JsonDocument.Parse(contentBuffer);

			if (
				JsonElementReader.TryGetProperty(document.RootElement, "params", out JsonElement parameters)
				&& JsonElementReader.TryGetProperty(parameters, "token", out JsonElement tokenElement)
				&& JsonElementReader.TryGetProperty(parameters, "value", out JsonElement value)
				&& ReadProgressToken(tokenElement) is { } token
			)
			{
				deliver(token, value);
			}
		}
		catch (JsonException)
		{
			// The base formatter accepted the frame, so a frame this reading rejects has no partial result to deliver.
		}
	}

	private JsonRpcMessage DeserializeTolerantly(ReadOnlySequence<byte> contentBuffer, Encoding encoding)
	{
		// The rewrite runs only for a frame the base formatter rejected, so a well-formed message costs nothing extra.
		try
		{
			return Deserialize(contentBuffer, encoding);
		}
		catch (Exception) when (TryRemoveNullParams(contentBuffer, encoding, out byte[]? rewritten))
		{
			return Deserialize(new ReadOnlySequence<byte>(rewritten), encoding);
		}
	}

	private static bool TryRemoveNullParams(ReadOnlySequence<byte> contentBuffer, Encoding encoding, [NotNullWhen(true)] out byte[]? rewritten)
	{
		rewritten = null;
		JsonNode? root;

		try
		{
			root = JsonNode.Parse(encoding.GetString(contentBuffer));
		}
		catch (JsonException)
		{
			return false;
		}

		// A present member whose value is null reads as a null node, which tells it apart from a missing member.
		if (root is not JsonObject message || !message.TryGetPropertyValue("params", out JsonNode? parameters) || parameters is not null)
			return false;

		message.Remove("params");
		rewritten = encoding.GetBytes(message.ToJsonString());

		return true;
	}
}
