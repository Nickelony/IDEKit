using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Converts a document of a state file to and from its JSON bytes through the metadata that the caller supplies.</summary>
internal static class StateDocumentCodec
{
	private static ReadOnlySpan<byte> Utf8ByteOrderMark => [0xEF, 0xBB, 0xBF];

	/// <summary>Decodes the bytes of a read to a document.</summary>
	/// <param name="read">The result of reading the file.</param>
	/// <param name="typeInfo">The serialization metadata of the document.</param>
	/// <returns>
	/// The result of the read with the document as its value, or a failed result when the content is not valid JSON for the document
	/// or is the literal <c>null</c>; a read that did not reach the content passes through.
	/// </returns>
	/// <remarks>
	/// A UTF-8 byte-order mark in front of the JSON is skipped, because RFC 8259 lets a reader accept
	/// it and some editors write one. A write never emits one.
	/// </remarks>
	internal static WorkspaceStateReadResult<T> Decode<T>(WorkspaceStateReadResult<ReadOnlyMemory<byte>> read, JsonTypeInfo<T> typeInfo)
		where T : class
	{
		if (read.Outcome is not WorkspaceStateReadOutcome.Read)
			return new WorkspaceStateReadResult<T>(read.Outcome, null, read.Exception);

		try
		{
			ReadOnlySpan<byte> json = read.Value.Span;

			if (json.StartsWith(Utf8ByteOrderMark))
				json = json[Utf8ByteOrderMark.Length..];

			return JsonSerializer.Deserialize(json, typeInfo) is { } document
				? new WorkspaceStateReadResult<T>(WorkspaceStateReadOutcome.Read, document)
				: new WorkspaceStateReadResult<T>(
					WorkspaceStateReadOutcome.Failed,
					null,
					new JsonException("The file holds the JSON value null, not a document.")
				);
		}
		catch (JsonException exception)
		{
			return new WorkspaceStateReadResult<T>(WorkspaceStateReadOutcome.Failed, null, exception);
		}
	}

	/// <summary>Encodes a document to the bytes of a file.</summary>
	/// <param name="document">The document to encode.</param>
	/// <param name="typeInfo">The serialization metadata of the document.</param>
	internal static byte[] Encode<T>(T document, JsonTypeInfo<T> typeInfo)
		where T : class => JsonSerializer.SerializeToUtf8Bytes(document, typeInfo);
}
