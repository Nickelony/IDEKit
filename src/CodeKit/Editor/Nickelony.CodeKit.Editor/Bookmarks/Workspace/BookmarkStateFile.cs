using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>
/// The document of the state file that <see cref="BookmarkWorkspaceStore"/> keeps: the line numbers
/// of every bookmarked document.
/// </summary>
/// <remarks>
/// The file is JSON with a <c>version</c> and a <c>documents</c> object that maps a document key of the workspace
/// to its ascending one-based line numbers. A missing version, and any version other than the current one, mark a file
/// that another version of the host wrote in a form this one does not know, and the store reads and writes
/// nothing in it. The deserialized dictionary compares keys ordinally, so every operation copies it into a dictionary
/// with the comparison of the workspace first.
/// </remarks>
internal sealed class BookmarkStateFile
{
	internal const int CurrentVersion = 1;

	[JsonPropertyName("version")]
	public int Version { get; init; }

	[JsonPropertyName("documents")]
	public Dictionary<string, int[]> Documents { get; init; } = [];

	/// <summary>
	/// The properties of the file that this version does not know, which a save writes back as they were.
	/// </summary>
	[JsonExtensionData]
	public Dictionary<string, JsonElement>? ExtensionData { get; set; }

	/// <summary>
	/// Copies the entries of a document into a dictionary that compares keys with <paramref name="comparer"/>.
	/// </summary>
	/// <param name="state">The deserialized document, or <see langword="null"/> when no file exists.</param>
	/// <param name="comparer">The comparison of the workspace; the last of two entries that it equates wins.</param>
	/// <remarks>
	/// An entry whose value a hand edit made <see langword="null"/> is dropped.
	/// </remarks>
	internal static Dictionary<string, int[]> CopyEntries(BookmarkStateFile? state, StringComparer comparer)
	{
		var entries = new Dictionary<string, int[]>(comparer);

		if (state?.Documents is { } documents)
		{
			foreach ((string key, int[]? lineNumbers) in documents)
			{
				if (lineNumbers is not null)
					entries[key] = lineNumbers;
			}
		}

		return entries;
	}

	/// <summary>Builds the document that holds the entries, in key order so that equal sets give equal files.</summary>
	/// <param name="entries">The entries to hold.</param>
	/// <param name="state">
	/// The document the entries came from, whose unknown properties the new document keeps; or <see langword="null"/>.
	/// </param>
	internal static BookmarkStateFile FromEntries(Dictionary<string, int[]> entries, BookmarkStateFile? state)
	{
		var ordered = new Dictionary<string, int[]>(entries.Count);

		foreach (KeyValuePair<string, int[]> entry in entries.OrderBy(entry => entry.Key, StringComparer.Ordinal))
			ordered.Add(entry.Key, entry.Value);

		return new BookmarkStateFile
		{
			Version = CurrentVersion,
			Documents = ordered,
			ExtensionData = state?.ExtensionData,
		};
	}
}
