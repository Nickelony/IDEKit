using System.Text.Json;

namespace Nickelony.Toolkit.Localization;

/// <summary>Flattens the JSON of a localization file into a dictionary of dotted keys to strings.</summary>
/// <remarks>
/// <para>
/// A nested object adds one segment to the key, a string is a value, and an object whose members are all plural
/// forms (<c>one</c>, <c>few</c> and so on) is kept as one entry per form, with the form as the last segment.
/// Comments and trailing commas are allowed. The escapes <c>\n</c>, <c>\t</c> and <c>\r</c> that a value spells
/// with a second backslash become the characters. A value that is neither a string nor an object is skipped.
/// </para>
/// <para>
/// A member whose name starts with <c>$</c> is a reserved marker and never becomes a key. <c>$comment</c>, and
/// <c>$schema</c> at the root, are ignored. <c>$plural</c> with the value <c>cardinal</c> is the same as no marker.
/// An object that carries <c>$plural</c> with any other value, or <c>$select</c>, holds forms that this reader
/// cannot select, so the whole object is skipped. Any other marker is ignored. Each skipped object and each
/// ignored marker is reported.
/// </para>
/// </remarks>
internal static class LocalizationTableReader
{
	private const char MarkerPrefix = '$';
	private const string PluralMarker = "$plural";
	private const string SelectMarker = "$select";
	private const string CommentMarker = "$comment";
	private const string SchemaMarker = "$schema";
	private const string CardinalValue = "cardinal";
	private const string OrdinalValue = "ordinal";

	private static readonly JsonDocumentOptions s_options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

	/// <summary>Reads one file.</summary>
	/// <param name="json">The file text.</param>
	/// <param name="reportMarker">
	/// Receives the key inside the file of an object that holds a marker this reader does not read, or an empty
	/// string for the root, and a sentence that says what became of it; <see langword="null"/> drops the reports.
	/// </param>
	/// <returns>The flattened strings, keyed by the key inside the file.</returns>
	/// <exception cref="JsonException">The text is not valid JSON, or its root is not an object.</exception>
	internal static Dictionary<string, string> Read(string json, Action<string, string>? reportMarker = null)
	{
		using var document = JsonDocument.Parse(json, s_options);

		if (document.RootElement.ValueKind != JsonValueKind.Object)
			throw new JsonException("A localization file holds one JSON object.");

		var table = new Dictionary<string, string>(StringComparer.Ordinal);

		Flatten(document.RootElement, prefix: string.Empty, table, reportMarker ?? (static (_, _) => { }));

		return table;
	}

	private static bool IsMarker(string name) => name.Length > 0 && name[0] == MarkerPrefix;

	private static void Flatten(JsonElement element, string prefix, Dictionary<string, string> table, Action<string, string> reportMarker)
	{
		if (!CanSelectForms(element, prefix, reportMarker))
			return;

		foreach (JsonProperty property in element.EnumerateObject())
		{
			if (IsMarker(property.Name))
				continue;

			string key = prefix.Length == 0 ? property.Name : prefix + "." + property.Name;

			switch (property.Value.ValueKind)
			{
				case JsonValueKind.String:
					table[key] = Unescape(property.Value.GetString() ?? string.Empty);
					break;

				case JsonValueKind.Object:
					Flatten(property.Value, key, table, reportMarker);
					break;
			}
		}
	}

	// Reports every marker of the object that this reader does not read, and tells whether the strings of the object may
	// be stored: ordinal or select forms stored as cardinal ones would answer a plural lookup with a wrong text.
	private static bool CanSelectForms(JsonElement element, string prefix, Action<string, string> reportMarker)
	{
		bool canSelect = true;
		string where = prefix.Length == 0 ? "the root of the file" : $"'{prefix}'";

		foreach (JsonProperty property in element.EnumerateObject())
		{
			string name = property.Name;

			if (!IsMarker(name))
				continue;

			bool isCardinal = property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() == CardinalValue;
			bool isOrdinal = property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() == OrdinalValue;

			bool isIgnored = name == CommentMarker || (name == SchemaMarker && prefix.Length == 0) || (name == PluralMarker && isCardinal);

			if (isIgnored)
				continue;

			if (name == PluralMarker)
			{
				canSelect = false;

				reportMarker(
					prefix,
					isOrdinal
						? $"The object {where} holds ordinal plural forms, which this version does not select, so its strings are skipped."
						: $"The marker '{PluralMarker}' of {where} has a value that this version does not know, so its strings are skipped."
				);
			}
			else if (name == SelectMarker)
			{
				canSelect = false;
				reportMarker(prefix, $"The object {where} holds select forms, which this version does not select, so its strings are skipped.");
			}
			else
			{
				reportMarker(prefix, $"The marker '{name}' of {where} is not known, so it is ignored.");
			}
		}

		return canSelect;
	}

	private static string Unescape(string value) => value.Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\r", "\r");
}
