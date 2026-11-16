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

/// <summary>
/// A System.Text.Json formatter that reads a message whose <c>params</c> member is <c>null</c> as a message
/// without parameters.
/// </summary>
/// <remarks>
/// The base formatter rejects a <c>null</c> <c>params</c>, which servers such as LuaLS send for a parameterless
/// request like <c>workspace/semanticTokens/refresh</c>. JSON-RPC allows the member to be omitted, so the frame
/// is decoded again without it and the request reaches its RPC method and gets a response. The interface members
/// are implemented again because the base implements them as non-virtual.
/// </remarks>
internal sealed class TolerantSystemTextJsonFormatter : SystemTextJsonFormatter, IJsonRpcMessageTextFormatter
{
	/// <summary>
	/// The tracker that receives the encoded form of every message the formatter reads and writes,
	/// or <see langword="null"/> for none.
	/// </summary>
	internal WireTrafficTracker? WireTraffic { get; init; }

	/// <summary>
	/// Receives the token and the value of every <c>$/progress</c> notification
	/// as the formatter reads it, and reports whether a subscriber took the value, or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// The formatter reads the messages in the order the server sent them, on the thread that reads the connection,
	/// so a subscriber has the value of a notification before the formatter reads the response that follows it.
	/// </remarks>
	internal Func<string, JsonElement, bool>? PartialResultDelivery { get; init; }

	/// <summary>
	/// Reads the token of a <c>$/progress</c> notification, which the protocol lets be a string or an integer.
	/// </summary>
	/// <param name="token">The <c>token</c> member of the notification.</param>
	/// <returns>
	/// The token spelled as a string, or <see langword="null"/> when the member is neither a string nor an integer.
	/// </returns>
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
			SerializeWithoutEmptyParameters(bufferWriter, message);
			return;
		}

		// The tracker renders only the head of the message, so the message is encoded straight into the pipe and the head is kept on the way,
		// which spares the second copy of a large message that a full buffer would cost on every send.
		var recording = new HeadRecordingBufferWriter(bufferWriter, wireTraffic.MaxRecordedBytes);

		SerializeWithoutEmptyParameters(recording, message);
		wireTraffic.RecordSent(message, head: recording.Head, totalBytes: recording.TotalBytes, Encoding);
	}

	// A request that carries no arguments is written without a params member, as the JSON-RPC specification allows. StreamJsonRpc writes the empty
	// by-position array instead, which a strict server rejects for a method such as shutdown or exit. An empty by-name object is a deliberate
	// value, such as the one of the initialized notification, and stays.
	private void SerializeWithoutEmptyParameters(IBufferWriter<byte> bufferWriter, JsonRpcMessage message)
	{
		if (message is not JsonRpcRequest { NamedArguments: null, ArgumentsList: { Count: 0 } emptyList } request)
		{
			Serialize(bufferWriter, message);
			return;
		}

		// The request is restored for the caller, which may read its arguments again, such as a log of the sent messages.
		request.ArgumentsList = null;

		try
		{
			Serialize(bufferWriter, message);
		}
		finally
		{
			request.ArgumentsList = emptyList;
		}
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
		// The rewrites run only for a frame the base formatter rejected, so a well-formed message costs nothing extra.
		try
		{
			return Deserialize(contentBuffer, encoding);
		}
		catch (JsonException) when (TryReadResultBeyondBaseDepth(contentBuffer, out JsonRpcResult? deepResult))
		{
			return deepResult;
		}
		catch (Exception) when (TryRemoveNullParams(contentBuffer, encoding, out byte[]? rewritten))
		{
			return Deserialize(new ReadOnlySequence<byte>(rewritten), encoding);
		}
	}

	// The base formatter parses a frame to a fixed depth of 64, which a selection range chain or a tree of document symbols passes. The depth of
	// the serializer options bounds this read, and the result keeps its own copy of the data, so the pipe can release the frame at once.
	private bool TryReadResultBeyondBaseDepth(ReadOnlySequence<byte> contentBuffer, [NotNullWhen(true)] out JsonRpcResult? result)
	{
		result = null;

		try
		{
			using var document = JsonDocument.Parse(contentBuffer, new JsonDocumentOptions { MaxDepth = JsonSerializerOptions.MaxDepth });

			if (
				document.RootElement.ValueKind != JsonValueKind.Object
				|| !document.RootElement.TryGetProperty("result", out JsonElement resultElement)
				|| document.RootElement.TryGetProperty("method", out _)
				|| !document.RootElement.TryGetProperty("id", out JsonElement idElement)
			)
			{
				return false;
			}

			RequestId requestId;

			switch (idElement.ValueKind)
			{
				case JsonValueKind.Number when idElement.TryGetInt64(out long number):
					requestId = new RequestId(number);
					break;

				case JsonValueKind.String:
					requestId = new RequestId(idElement.GetString());
					break;

				default:
					return false;
			}

			result = new DetachedJsonRpcResult(resultElement.Clone(), JsonSerializerOptions) { RequestId = requestId };
			return true;
		}
		catch (JsonException)
		{
			// A frame deeper than the options allow, or one that is not JSON at all, stays the failure the base formatter reported.
			return false;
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

	// A response whose result the formatter read from a copy of the frame, so it does not hold the buffer of the pipe.
	private sealed class DetachedJsonRpcResult(JsonElement result, JsonSerializerOptions serializerOptions) : JsonRpcResult
	{
		public override T GetResult<T>() => result.Deserialize<T>(serializerOptions)!;
	}
}
