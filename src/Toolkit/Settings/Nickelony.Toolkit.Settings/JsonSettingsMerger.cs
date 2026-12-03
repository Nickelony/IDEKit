using System.Text.Json.Nodes;

namespace Nickelony.Toolkit.Settings;

/// <summary>Merges the document a process saves with the file another process wrote, property by property.</summary>
/// <remarks>
/// <para>
/// The merge has three inputs: the file as it is now, the document as this process
/// last read or wrote it, and the document it saves now. A value that this process changed comes from the document,
/// and any other value stays as the file has it. A property that only the file holds stays unless this process removed
/// it from the document it had read.
/// </para>
/// <para>
/// The lists named as sets merge by what each side added and took away. Inside a nested object,
/// an entry that this process left unchanged and that the file dropped was removed by the other process,
/// and stays removed.
/// </para>
/// </remarks>
internal static class JsonSettingsMerger
{
	private static readonly HashSet<string> s_noSets = [];

	internal static JsonObject Merge(JsonObject file, JsonObject known, JsonObject saved, IReadOnlySet<string> sets) =>
		MergeObjects(file, known, saved, sets, nested: false);

	private static JsonObject MergeObjects(JsonObject file, JsonObject known, JsonObject saved, IReadOnlySet<string> sets, bool nested)
	{
		var merged = new JsonObject();

		foreach ((string name, JsonNode? inFile) in file)
		{
			if (saved.TryGetPropertyValue(name, out JsonNode? inSaved))
			{
				merged[name] =
					!known.TryGetPropertyValue(name, out JsonNode? inKnown) ? inSaved?.DeepClone()
					: !nested && sets.Contains(name) ? MergeSet(inFile, inKnown, inSaved)
					: MergeValues(inFile, inKnown, inSaved);
			}
			else if (!known.ContainsKey(name))
			{
				merged[name] = inFile?.DeepClone();
			}
		}

		foreach ((string name, JsonNode? inSaved) in saved)
		{
			if (file.ContainsKey(name))
				continue;

			bool removedByTheFile = nested && known.TryGetPropertyValue(name, out JsonNode? inKnown) && JsonNode.DeepEquals(inKnown, inSaved);

			if (!removedByTheFile)
				merged[name] = inSaved?.DeepClone();
		}

		return merged;
	}

	private static JsonNode? MergeValues(JsonNode? inFile, JsonNode? inKnown, JsonNode? inSaved)
	{
		if (inFile is JsonObject fileObject && inKnown is JsonObject knownObject && inSaved is JsonObject savedObject)
			return MergeObjects(file: fileObject, known: knownObject, saved: savedObject, sets: s_noSets, nested: true);

		return (JsonNode.DeepEquals(inKnown, inSaved) ? inFile : inSaved)?.DeepClone();
	}

	// The members of the file in its order, less those this process took away, then those it added.
	private static JsonNode? MergeSet(JsonNode? inFile, JsonNode? inKnown, JsonNode? inSaved)
	{
		if (inFile is not JsonArray fileList || inKnown is not JsonArray knownList || inSaved is not JsonArray savedList)
			return MergeValues(inFile, inKnown, inSaved);

		var merged = new JsonArray();

		foreach (JsonNode? member in fileList.Concat(savedList))
		{
			bool kept = Contains(fileList, member) ? !Contains(knownList, member) || Contains(savedList, member) : !Contains(knownList, member);

			if (kept && !Contains(merged, member))
				merged.Add(member?.DeepClone());
		}

		return merged;
	}

	private static bool Contains(JsonArray list, JsonNode? member) => list.Any(candidate => JsonNode.DeepEquals(candidate, member));
}
