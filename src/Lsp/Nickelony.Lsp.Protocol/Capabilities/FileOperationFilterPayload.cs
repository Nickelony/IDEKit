using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents one filter of a file operation: the files whose operation the server wants to hear about.
/// </summary>
/// <param name="Scheme">The URI scheme the file must have, or <see langword="null"/> for any scheme.</param>
/// <param name="Pattern">The pattern the path of the file must match.</param>
public readonly record struct FileOperationFilterPayload(
	[property: JsonPropertyName("scheme")] string? Scheme,
	[property: JsonPropertyName("pattern")] FileOperationPatternPayload Pattern
);

/// <summary>Represents the pattern of a file operation filter.</summary>
/// <param name="Glob">
/// The glob pattern in the specification's glob syntax, which has the wildcards <c>*</c>, <c>?</c> and <c>**</c>,
/// groups in <c>{a,b}</c> and ranges in <c>[]</c>.
/// </param>
/// <param name="Matches">
/// Whether the pattern selects files, folders, or both when it is <see langword="null"/>; a string that the protocol
/// does not define reads as <see langword="null"/>.
/// </param>
/// <param name="Options">The matching options, or <see langword="null"/> when the server stated none.</param>
public readonly record struct FileOperationPatternPayload(
	[property: JsonPropertyName("glob")] string Glob,
	[property: JsonPropertyName("matches")] [property: JsonConverter(typeof(FileOperationPatternKindJsonConverter))] FileOperationPatternKind? Matches,
	[property: JsonPropertyName("options")] FileOperationPatternOptionsPayload? Options
);

/// <summary>Represents the matching options of a file operation pattern.</summary>
/// <param name="IgnoreCase">
/// Whether the server asks to match the pattern ignoring case; <see langword="false"/> or an absent
/// <see cref="FileOperationPatternPayload.Options"/> asks nothing, and the consumer applies its own file case rule.
/// </param>
public readonly record struct FileOperationPatternOptionsPayload([property: JsonPropertyName("ignoreCase")] bool IgnoreCase);
