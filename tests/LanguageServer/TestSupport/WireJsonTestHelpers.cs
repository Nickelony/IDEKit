using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Lsp.Protocol;

namespace Nickelony.LanguageServer.Testing;

/// <summary>Reads and writes wire payloads with the message serializer options that a client reads server messages with.</summary>
internal static class WireJsonTestHelpers
{
	private static readonly JsonSerializerOptions s_messageOptions = LspSerialization.ForMessages(NullLogger.Instance);

	internal static T Deserialize<T>(string json) =>
		JsonSerializer.Deserialize<T>(json, s_messageOptions) ?? throw new InvalidOperationException("The test payload deserialized to null.");

	internal static string Serialize<T>(T value) => JsonSerializer.Serialize(value, s_messageOptions);
}
