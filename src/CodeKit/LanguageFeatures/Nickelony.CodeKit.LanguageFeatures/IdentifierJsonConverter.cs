using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.CodeKit.LanguageFeatures;

/// <summary>The one JSON form of an open-vocabulary kind: its identifier, as a string.</summary>
/// <typeparam name="TKind">The open-vocabulary kind.</typeparam>
/// <remarks>
/// Reading accepts a string only and resolves it through <see cref="FromIdentifier(string)"/>,
/// so a well-known name in any casing reads as its member and every other name reads as a custom kind. A blank string,
/// a number or any other JSON kind is a <see cref="JsonException"/>.
/// </remarks>
internal abstract class IdentifierJsonConverter<TKind> : JsonConverter<TKind>
	where TKind : class
{
	/// <inheritdoc/>
	public override TKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.String)
			throw new JsonException($"The {typeToConvert.Name} must be a JSON string, and this is {reader.TokenType}.");

		string? identifier = reader.GetString();

		if (string.IsNullOrWhiteSpace(identifier))
			throw new JsonException($"The {typeToConvert.Name} must not be blank.");

		return FromIdentifier(identifier);
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, TKind value, JsonSerializerOptions options) => writer.WriteStringValue(GetIdentifier(value));

	/// <summary>Resolves a non-blank identifier to its kind.</summary>
	protected abstract TKind FromIdentifier(string identifier);

	/// <summary>Returns the identifier that the JSON form writes for a kind.</summary>
	protected abstract string GetIdentifier(TKind kind);
}
