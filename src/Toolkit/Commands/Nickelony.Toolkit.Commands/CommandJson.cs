using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Nickelony.Toolkit.Commands;

/// <summary>
/// The one set of JSON rules of the package: it binds arguments, serializes answers and generates parameter schemas,
/// so the schema an agent reads describes exactly what binding accepts.
/// </summary>
/// <remarks>
/// Names are camelCase and matched without regard to case. Numbers must be JSON numbers, enums are strings,
/// a member the record lacks is an error, and a non-nullable member rejects <c>null</c>, so a misspelled optional name
/// fails instead of falling back to its default.
/// </remarks>
internal static class CommandJson
{
	private static readonly JsonSerializerOptions s_options = CreateOptions();

	private static readonly JsonSchemaExporterOptions s_schemaOptions = new()
	{
		TreatNullObliviousAsNonNullable = true,
		TransformSchemaNode = AddDescription,
	};

	private static readonly JsonElement s_emptyObject = JsonDocument.Parse("{}").RootElement.Clone();

	internal static JsonElement ToElement<TValue>(TValue value) => JsonSerializer.SerializeToElement(value, s_options);

	/// <summary>Serializes an answer with the type information of a source-generated context.</summary>
	internal static JsonElement ToElement(object? value, JsonTypeInfo typeInfo) => JsonSerializer.SerializeToElement(value, typeInfo);

	internal static JsonElement CreateSchema(Type argumentsType) =>
		JsonSerializer.SerializeToElement(s_options.GetJsonSchemaAsNode(argumentsType, s_schemaOptions));

	/// <summary>
	/// Generates a schema from the type information of a source-generated context, with the rules
	/// of <see cref="CreateSchema(Type)"/>.
	/// </summary>
	internal static JsonElement CreateSchema(JsonTypeInfo typeInfo) =>
		JsonSerializer.SerializeToElement(JsonSchemaExporter.GetJsonSchemaAsNode(typeInfo, s_schemaOptions));

	/// <summary>Reads an answer into a type with the rules that wrote it.</summary>
	internal static TValue? Read<TValue>(JsonElement element) => element.Deserialize<TValue>(s_options);

	/// <summary>
	/// Whether a type serializes as a JSON object, which is the only shape a request can bind arguments to.
	/// </summary>
	internal static bool IsObject(Type argumentsType) => s_options.GetTypeInfo(argumentsType).Kind == JsonTypeInfoKind.Object;

	/// <summary>Whether type information serializes as a JSON object.</summary>
	internal static bool IsObject(JsonTypeInfo typeInfo) => typeInfo.Kind == JsonTypeInfoKind.Object;

	/// <summary>Binds a JSON object to the arguments record; a failure names the field at fault.</summary>
	internal static bool TryBind<TArguments>(JsonElement? json, out TArguments? arguments, out string? error) =>
		TryBind(json, typeInfo: (JsonTypeInfo<TArguments>)s_options.GetTypeInfo(typeof(TArguments)), out arguments, out error);

	/// <summary>
	/// Binds a JSON object to the arguments record with the type information of a source-generated context.
	/// </summary>
	internal static bool TryBind<TArguments>(JsonElement? json, JsonTypeInfo<TArguments> typeInfo, out TArguments? arguments, out string? error)
	{
		arguments = default;
		error = null;

		JsonElement element = json is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } given ? given : s_emptyObject;

		if (element.ValueKind != JsonValueKind.Object)
		{
			error = $"Invalid arguments: the arguments must be a JSON object, and this is {DescribeKind(element.ValueKind)}.";
			return false;
		}

		try
		{
			arguments = element.Deserialize(typeInfo);
			return true;
		}
		catch (JsonException exception)
		{
			error = DescribeBindingFailure(exception);
			return false;
		}
		catch (ArgumentException exception)
		{
			// A record whose constructor checks its own range throws this, and the caller can fix the value.
			error = $"Invalid arguments: {exception.Message}";
			return false;
		}
	}

	private static JsonSerializerOptions CreateOptions()
	{
		var options = new JsonSerializerOptions
		{
			PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
			PropertyNameCaseInsensitive = true,
			NumberHandling = JsonNumberHandling.Strict,
			UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
			RespectNullableAnnotations = true,
			RespectRequiredConstructorParameters = true,
			TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
			Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
		};

		options.MakeReadOnly();

		return options;
	}

	// A description on a member describes the property node, and one on a type describes the root or a nested object. A positional record
	// parameter carries an attribute without a target on the constructor parameter and not on the property, so both are read.
	private static JsonNode AddDescription(JsonSchemaExporterContext context, JsonNode schema)
	{
		DescriptionAttribute? description = context.PropertyInfo is { } property
			? ReadDescription(property.AttributeProvider) ?? ReadDescription(property.AssociatedParameter?.AttributeProvider)
			: context.TypeInfo.Type.GetCustomAttribute<DescriptionAttribute>(inherit: false);

		if (description is null)
			return schema;

		// A member with a converter of its own reads as the boolean schema true, which holds no description, so the description becomes the schema.
		JsonObject node = schema as JsonObject ?? [];

		node["description"] = description.Description;

		return node;
	}

	private static DescriptionAttribute? ReadDescription(ICustomAttributeProvider? provider) =>
		provider?.GetCustomAttributes(typeof(DescriptionAttribute), inherit: false).OfType<DescriptionAttribute>().FirstOrDefault();

	/// <summary>
	/// The message of a serializer failure without the position it ends in, which names a path and a byte offset.
	/// </summary>
	internal static string WithoutPosition(string message)
	{
		int path = message.IndexOf(" Path: ", StringComparison.Ordinal);
		int line = message.IndexOf(" LineNumber: ", StringComparison.Ordinal);
		int position = path >= 0 && line >= 0 ? Math.Min(path, line) : Math.Max(path, line);

		return position >= 0 ? message[..position] : message;
	}

	// The message of the serializer ends in the position of the failure, which names a byte offset and no field, so it is cut and the path is used.
	private static string DescribeBindingFailure(JsonException exception)
	{
		string message = WithoutPosition(exception.Message);

		string? field = exception.Path is { Length: > 2 } path && path.StartsWith("$.", StringComparison.Ordinal) ? path[2..] : null;

		return field is null ? $"Invalid arguments: {message}" : $"Invalid argument '{field}': {message}";
	}

	private static string DescribeKind(JsonValueKind kind)
	{
		return kind switch
		{
			JsonValueKind.Array => "an array",
			JsonValueKind.String => "a string",
			JsonValueKind.Number => "a number",
			_ => "a boolean",
		};
	}
}
