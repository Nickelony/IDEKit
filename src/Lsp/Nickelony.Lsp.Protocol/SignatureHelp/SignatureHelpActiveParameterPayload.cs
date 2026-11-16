using System.Text.Json;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents the <c>activeParameter</c> of a signature-help response or of one of its signatures: absent,
/// an explicit <see langword="null"/>, or an index.
/// </summary>
/// <remarks>
/// <para>
/// The protocol's <c>uinteger | null</c> value has three observable states, and a consumer needs
/// all of them. <see cref="Absent"/> (the <see langword="default"/> value) means the property was not sent, so the next
/// level of the protocol's fallback applies. <see cref="Null"/> means the server reported no active parameter.
/// <see cref="FromIndex(int)"/> carries the index as sent, which includes the negative index that servers of earlier
/// protocol versions used for no active parameter, so a consumer interprets it.
/// </para>
/// <para>
/// A value that is neither <see langword="null"/> nor an integer that fits <see cref="int"/>
/// reads as <see cref="Absent"/>. The signature-help payload converters read and write this value: an absent value
/// is not written.
/// </para>
/// </remarks>
public readonly record struct SignatureHelpActiveParameterPayload
{
	private const string PropertyName = "activeParameter";

	private const byte NullState = 1;
	private const byte IndexState = 2;

	private readonly int _index;
	private readonly byte _state;

	private SignatureHelpActiveParameterPayload(byte state, int index)
	{
		_state = state;
		_index = index;
	}

	/// <summary>The value of a property that was not sent; the default value of the type.</summary>
	public static SignatureHelpActiveParameterPayload Absent => default;

	/// <summary>
	/// The value of a property that the server sent as a JSON <see langword="null"/>: no parameter is active.
	/// </summary>
	public static SignatureHelpActiveParameterPayload Null { get; } = new(NullState, 0);

	/// <summary>Whether the property was not sent, which is the default value of the type.</summary>
	public bool IsAbsent => _state == 0;

	/// <summary>Whether the server sent the property as a JSON <see langword="null"/>.</summary>
	public bool IsNull => _state == NullState;

	/// <summary>
	/// The index as sent, or <see langword="null"/> when the value is <see cref="Absent"/> or <see cref="Null"/>.
	/// </summary>
	public int? Index => _state == IndexState ? _index : null;

	/// <summary>Creates the value of an index, which is kept as given.</summary>
	/// <param name="index">The index the server sent.</param>
	/// <returns>The value that carries the index.</returns>
	public static SignatureHelpActiveParameterPayload FromIndex(int index) => new(IndexState, index);

	/// <summary>Reads the <c>activeParameter</c> member of a payload object.</summary>
	/// <remarks>
	/// A value of any other shape reads as <see cref="Absent"/> and logs a warning, so a malformed member cannot fail
	/// the payload that holds it.
	/// </remarks>
	internal static SignatureHelpActiveParameterPayload ReadFrom(JsonElement owner, ILogger logger)
	{
		if (!JsonElementReader.TryGetProperty(owner, PropertyName, out JsonElement element))
			return Absent;

		if (element.ValueKind == JsonValueKind.Null)
			return Null;

		if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out int index))
			return FromIndex(index);

		logger.LogWarning("Ignoring malformed signature-help 'activeParameter' property with JSON kind {Kind}.", element.ValueKind);
		return Absent;
	}

	/// <summary>Writes the <c>activeParameter</c> member, or nothing when the value is <see cref="Absent"/>.</summary>
	internal void WriteTo(Utf8JsonWriter writer)
	{
		if (IsAbsent)
			return;

		writer.WritePropertyName(PropertyName);

		if (Index is int index)
			writer.WriteNumberValue(index);
		else
			writer.WriteNullValue();
	}
}
