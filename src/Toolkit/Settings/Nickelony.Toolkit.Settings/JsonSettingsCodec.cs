using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Nickelony.Toolkit.Settings;

/// <summary>
/// Turns the bytes of a settings file into a document and back, with the version, the upgrade steps and the passing
/// over of a property that the options ask for.
/// </summary>
/// <remarks>
/// A store whose options ask for none of them still goes through the object form, so the text of a rejection
/// does not depend on the options.
/// </remarks>
internal sealed class JsonSettingsCodec<T>
	where T : class
{
	private readonly JsonTypeInfo<T> _typeInfo;
	private readonly JsonSettingsStoreOptions _options;
	private readonly JsonNodeOptions _nodeOptions;
	private readonly JsonDocumentOptions _documentOptions;
	private readonly JsonWriterOptions _writerOptions;

	internal JsonSettingsCodec(JsonTypeInfo<T> typeInfo, JsonSettingsStoreOptions options)
	{
		_typeInfo = typeInfo;
		_options = options;

		JsonSerializerOptions serializer = typeInfo.Options;

		_nodeOptions = new JsonNodeOptions { PropertyNameCaseInsensitive = serializer.PropertyNameCaseInsensitive };

		_documentOptions = new JsonDocumentOptions
		{
			AllowTrailingCommas = serializer.AllowTrailingCommas,

			CommentHandling =
				serializer.ReadCommentHandling is JsonCommentHandling.Disallow ? JsonCommentHandling.Disallow : JsonCommentHandling.Skip,

			MaxDepth = serializer.MaxDepth,
		};

		_writerOptions = new JsonWriterOptions { Indented = serializer.WriteIndented, Encoder = serializer.Encoder };
	}

	// The version the store writes, which is the number of upgrade steps.
	internal int Version => _options.Upgrades.Count;

	private bool IsVersioned => _options.Upgrades.Count > 0;

	// A save that merges or writes a version composes the file from the object form of the document.
	internal bool UsesObjectForm => IsVersioned || _options.ConflictPolicy is JsonSettingsConflictPolicy.Merge;

	internal JsonSettingsParseResult Parse(byte[] bytes)
	{
		JsonNode? node;

		// The node parser takes the byte order mark of a UTF-8 file for part of the text, which an editor on Windows may have written.
		ReadOnlySpan<byte> text = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? bytes.AsSpan(Encoding.UTF8.Preamble.Length) : bytes;

		try
		{
			node = JsonNode.Parse(text, _nodeOptions, _documentOptions);
		}
		catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
		{
			return JsonSettingsParseResult.Rejected(exception.Message, exception);
		}

		if (node is null)
			return JsonSettingsParseResult.Rejected("The file holds the JSON value null, not a settings document.", exception: null);

		JsonSettingsParseResult parsed = !IsVersioned || node is not JsonObject body
			? new JsonSettingsParseResult(node, FileVersion: 0, RejectionReason: null, Exception: null)
			: Upgrade(body);

		return _options.ReadSteps.Count > 0 && parsed.Node is JsonObject upgraded ? Reshape(parsed, upgraded) : parsed;
	}

	internal JsonSettingsDecodeResult<T> Decode(JsonNode node)
	{
		try
		{
			return node.Deserialize(_typeInfo) is { } document
				? new JsonSettingsDecodeResult<T>(document, Issues: [], RejectionReason: null, Exception: null)
				: JsonSettingsDecodeResult<T>.Rejected("The file holds the JSON value null, not a settings document.", exception: null);
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException)
		{
			if (_options.MismatchPolicy is JsonSettingsMismatchPolicy.UseDefault && node is JsonObject body && PassOver(body) is { } passedOver)
				return passedOver;

			return JsonSettingsDecodeResult<T>.Rejected(exception.Message, exception);
		}
	}

	internal JsonObject ToObject(T document)
	{
		return JsonSerializer.SerializeToNode(document, _typeInfo) as JsonObject
			?? throw new InvalidOperationException("A document that carries a version or merges on a conflict serializes to a JSON object.");
	}

	// A copy that goes through the serializer, so it holds what a save would write and shares nothing with the document.
	internal T Clone(T document) => CloneFrom(JsonSerializer.SerializeToUtf8Bytes(document, _typeInfo));

	// The same copy from bytes that Encode wrote for a store of the plain form, which spares the second serialization of a save.
	internal T CloneFrom(byte[] plainBytes) =>
		JsonSerializer.Deserialize(plainBytes, _typeInfo) ?? throw new InvalidOperationException("A document serialized to the JSON value null.");

	internal byte[] Encode(T document) =>
		UsesObjectForm ? Encode(ToObject(document), Version) : JsonSerializer.SerializeToUtf8Bytes(document, _typeInfo);

	// The body holds the properties of the document and never the version, which this method writes first.
	internal byte[] Encode(JsonObject body, int version)
	{
		using var stream = new MemoryStream();

		using (var writer = new Utf8JsonWriter(stream, _writerOptions))
		{
			writer.WriteStartObject();

			if (IsVersioned)
				writer.WriteNumber(_options.VersionPropertyName, version);

			foreach ((string name, JsonNode? value) in body)
			{
				writer.WritePropertyName(name);

				if (value is null)
					writer.WriteNullValue();
				else
					value.WriteTo(writer);
			}

			writer.WriteEndObject();
		}

		return stream.ToArray();
	}

	private JsonSettingsParseResult Upgrade(JsonObject body)
	{
		int version = 0;

		if (body.TryGetPropertyValue(_options.VersionPropertyName, out JsonNode? stored))
		{
			body.Remove(_options.VersionPropertyName);

			if (stored is not JsonValue value || !value.TryGetValue(out version) || version < 0)
			{
				return JsonSettingsParseResult.Rejected(
					$"The version of the document in '{_options.VersionPropertyName}' is not a whole number.",
					exception: null
				);
			}
		}

		if (version > Version && _options.ConflictPolicy is JsonSettingsConflictPolicy.Refuse)
		{
			return JsonSettingsParseResult.Rejected(
				$"The file was written by a newer version of the application (document version {version}; this one reads up to {Version}).",
				exception: null
			);
		}

		for (int step = version; step < Version; step++)
		{
			try
			{
				_options.Upgrades[step](body);
			}
			catch (Exception exception) when (IsStepFailure(exception))
			{
				return JsonSettingsParseResult.Rejected($"Upgrading the document from version {step} failed: {exception.Message}", exception);
			}
		}

		return new JsonSettingsParseResult(Node: body, FileVersion: version, RejectionReason: null, Exception: null);
	}

	// The read steps see the object once the upgrades ran, so a step reshapes the current form of the file.
	private JsonSettingsParseResult Reshape(JsonSettingsParseResult parsed, JsonObject body)
	{
		for (int step = 0; step < _options.ReadSteps.Count; step++)
		{
			try
			{
				_options.ReadSteps[step](body);
			}
			catch (Exception exception) when (IsStepFailure(exception))
			{
				return JsonSettingsParseResult.Rejected($"Reading the document failed in read step {step}: {exception.Message}", exception);
			}
		}

		return parsed;
	}

	private static bool IsStepFailure(Exception exception) =>
		exception is JsonException or InvalidOperationException or ArgumentException or FormatException or InvalidCastException or NotSupportedException;

	// A property that reads alone is kept and one that does not takes its default; the document is rejected when nothing reads or what is
	// left still does not.
	private JsonSettingsDecodeResult<T>? PassOver(JsonObject body)
	{
		var kept = new JsonObject(_nodeOptions);
		List<JsonSettingsPropertyIssue> issues = [];

		foreach ((string name, JsonNode? value) in body)
		{
			var alone = new JsonObject(_nodeOptions) { [name] = value?.DeepClone() };

			try
			{
				_ = alone.Deserialize(_typeInfo);
				kept[name] = value?.DeepClone();
			}
			catch (Exception exception) when (exception is JsonException or NotSupportedException)
			{
				issues.Add(new JsonSettingsPropertyIssue(name, exception.Message));
			}
		}

		if (issues.Count == 0)
			return null;

		try
		{
			return kept.Deserialize(_typeInfo) is { } document
				? new JsonSettingsDecodeResult<T>(document, issues, RejectionReason: null, Exception: null)
				: null;
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException)
		{
			return null;
		}
	}
}
