using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the options of a <c>workspace/didChangeWatchedFiles</c> registration.</summary>
/// <param name="Watchers">
/// The watchers the server registers, or <see langword="null"/> when the server sent none.
/// </param>
public readonly record struct DidChangeWatchedFilesRegistrationOptionsPayload(
	[property: JsonPropertyName("watchers")] IReadOnlyList<FileSystemWatcherPayload>? Watchers
);
