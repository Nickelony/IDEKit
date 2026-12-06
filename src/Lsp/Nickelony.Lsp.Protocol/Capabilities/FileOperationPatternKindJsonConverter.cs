using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Reads and writes an optional <see cref="FileOperationPatternKind"/> as the protocol's <c>file</c> and <c>folder</c> strings.
/// </summary>
/// <remarks>
/// A string other than <c>file</c> and <c>folder</c> reads as <see langword="null"/>, which the protocol's default for an
/// absent kind (both) shares. A value that is no string and no <c>null</c> is malformed, so the pattern that carries
/// it fails as it does for any other member of the wrong type.
/// </remarks>
internal sealed class FileOperationPatternKindJsonConverter : JsonConverter<FileOperationPatternKind?>
{
	/// <summary>Maps a protocol <c>matches</c> string to a pattern kind.</summary>
	/// <param name="wireName">The protocol value, or <see langword="null"/> when none was sent.</param>
	/// <returns>
	/// <see cref="FileOperationPatternKind.File"/> for <c>file</c> and <see cref="FileOperationPatternKind.Folder"/> for <c>folder</c>;
	/// otherwise, <see langword="null"/>.
	/// </returns>
	internal static FileOperationPatternKind? FromWireName(string? wireName) =>
		wireName switch
		{
			"file" => FileOperationPatternKind.File,
			"folder" => FileOperationPatternKind.Folder,
			_ => null,
		};

	/// <summary>Maps a pattern kind to its protocol <c>matches</c> string.</summary>
	/// <param name="kind">The pattern kind to map.</param>
	/// <returns><c>file</c> for <see cref="FileOperationPatternKind.File"/>; <c>folder</c> for <see cref="FileOperationPatternKind.Folder"/>.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined member.</exception>
	internal static string ToWireName(FileOperationPatternKind kind) =>
		kind switch
		{
			FileOperationPatternKind.File => "file",
			FileOperationPatternKind.Folder => "folder",
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The pattern kind is not defined."),
		};

	/// <inheritdoc/>
	/// <exception cref="JsonException">The value is neither a string nor <c>null</c>.</exception>
	public override FileOperationPatternKind? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		return reader.TokenType == JsonTokenType.String
			? FromWireName(reader.GetString())
			: throw new JsonException($"The pattern kind must be a string, not {reader.TokenType}.");
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, FileOperationPatternKind? value, JsonSerializerOptions options)
	{
		if (value is { } kind)
			writer.WriteStringValue(ToWireName(kind));
		else
			writer.WriteNullValue();
	}
}
