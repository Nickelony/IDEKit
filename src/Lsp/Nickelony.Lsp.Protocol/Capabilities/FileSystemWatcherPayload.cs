using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents one file watcher that the server registers for <c>workspace/didChangeWatchedFiles</c>.</summary>
/// <param name="Pattern">
/// The glob pattern, whether the server sent it as a string or as the pattern of a relative pattern.
/// </param>
/// <param name="BaseUri">
/// The URI that a relative pattern is relative to, or <see langword="null"/> for a pattern the server sent
/// as a plain string.
/// </param>
/// <param name="Kind">The file events the watcher wants.</param>
/// <remarks>
/// A watcher whose glob pattern is missing or malformed reads with an empty <paramref name="Pattern"/>, so the consumer
/// skips it without losing the watchers that follow it.
/// </remarks>
[JsonConverter(typeof(FileSystemWatcherPayloadJsonConverter))]
public readonly record struct FileSystemWatcherPayload(string Pattern, string? BaseUri, WatchKinds Kind);
