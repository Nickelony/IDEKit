using System.Text.Json.Serialization;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>
/// The generated serialization metadata of <see cref="BookmarkStateFile"/>, so the store reads and writes its file
/// without reflection.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(BookmarkStateFile))]
internal sealed partial class BookmarkStateSerialization : JsonSerializerContext;
