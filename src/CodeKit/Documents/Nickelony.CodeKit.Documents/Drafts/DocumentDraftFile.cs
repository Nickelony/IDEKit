using System.Text.Json.Serialization;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Drafts;

// The JSON document of one draft. The members are plain values so the file reads without reflection and survives a change of the draft record.
internal sealed class DocumentDraftFile
{
	[JsonPropertyName("version")]
	public int Version { get; init; } = 1;

	[JsonPropertyName("uri")]
	public string Uri { get; init; } = string.Empty;

	[JsonPropertyName("displayName")]
	public string DisplayName { get; init; } = string.Empty;

	[JsonPropertyName("content")]
	public string Content { get; init; } = string.Empty;

	[JsonPropertyName("codePage")]
	public int CodePage { get; init; }

	[JsonPropertyName("hasBom")]
	public bool HasBom { get; init; }

	[JsonConverter(typeof(JsonStringEnumConverter<LineTerminatorStyle>))]
	[JsonPropertyName("lineTerminatorStyle")]
	public LineTerminatorStyle LineTerminatorStyle { get; init; }

	[JsonPropertyName("baseExists")]
	public bool BaseExists { get; init; }

	[JsonPropertyName("baseLength")]
	public long? BaseLength { get; init; }

	[JsonPropertyName("baseLastWriteTimeUtc")]
	public DateTime? BaseLastWriteTimeUtc { get; init; }

	[JsonPropertyName("baseContentHash")]
	public string? BaseContentHash { get; init; }

	[JsonPropertyName("savedAt")]
	public DateTimeOffset WrittenAt { get; init; }
}

[JsonSerializable(typeof(DocumentDraftFile))]
internal sealed partial class DocumentDraftSerialization : JsonSerializerContext;
