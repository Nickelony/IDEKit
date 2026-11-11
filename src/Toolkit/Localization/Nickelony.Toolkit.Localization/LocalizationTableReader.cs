using System.Text.Json;

namespace Nickelony.Toolkit.Localization;

/// <summary>Flattens the JSON of a localization file into a dictionary of dotted keys to strings.</summary>
/// <remarks>
/// A nested object adds one segment to the key, a string is a value, and an object whose members are all plural forms (<c>one</c>,
/// <c>few</c> and so on) is kept as one entry per form, with the form as the last segment. Comments and trailing commas are allowed.
/// The escapes <c>\n</c>, <c>\t</c> and <c>\r</c> that a value spells with a second backslash become the characters. A value that is neither a string
/// nor an object is skipped.
/// </remarks>
internal static class LocalizationTableReader
{
	private static readonly JsonDocumentOptions s_options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

	/// <summary>Reads one file.</summary>
	/// <param name="json">The file text.</param>
	/// <returns>The flattened strings, keyed by the key inside the file.</returns>
	/// <exception cref="JsonException">The text is not valid JSON, or its root is not an object.</exception>
	internal static Dictionary<string, string> Read(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json, s_options);

		if (document.RootElement.ValueKind != JsonValueKind.Object)
			throw new JsonException("A localization file holds one JSON object.");

		var table = new Dictionary<string, string>(StringComparer.Ordinal);

		Flatten(document.RootElement, prefix: string.Empty, table);

		return table;
	}

	private static void Flatten(JsonElement element, string prefix, Dictionary<string, string> table)
	{
		foreach (JsonProperty property in element.EnumerateObject())
		{
			string key = prefix.Length == 0 ? property.Name : prefix + "." + property.Name;

			switch (property.Value.ValueKind)
			{
				case JsonValueKind.String:
					table[key] = Unescape(property.Value.GetString() ?? string.Empty);
					break;

				case JsonValueKind.Object:
					Flatten(property.Value, key, table);
					break;
			}
		}
	}

	private static string Unescape(string value) => value.Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\r", "\r");
}
