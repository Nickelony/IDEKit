using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>
/// A state document that holds one number for each key, so a test can tell which updates reached the file.
/// </summary>
internal sealed class FakeEntriesDocument
{
	public Dictionary<string, int> Entries { get; init; } = [];

	/// <summary>
	/// Returns a copy of <paramref name="current"/> that holds one more entry, or the entry alone
	/// when there is no document yet.
	/// </summary>
	internal static FakeEntriesDocument With(FakeEntriesDocument? current, string key, int value)
	{
		Dictionary<string, int> entries = current is null ? [] : new Dictionary<string, int>(current.Entries);
		entries[key] = value;

		return new FakeEntriesDocument { Entries = entries };
	}
}

[JsonSerializable(typeof(FakeEntriesDocument))]
internal sealed partial class TestEntriesSerialization : JsonSerializerContext;
