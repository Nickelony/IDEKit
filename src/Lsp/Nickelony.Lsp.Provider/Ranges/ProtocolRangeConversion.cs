using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Converts between LSP protocol ranges and the zero-based text-position ranges used by shared editor payloads.
/// </summary>
/// <remarks>
/// LSP positions are zero-based line and character coordinates, so the conversion validates the protocol values
/// and copies them without changing their basis.
/// </remarks>
public static class ProtocolRangeConversion
{
	/// <summary>Converts a protocol range payload into a zero-based text-position range.</summary>
	/// <param name="rangePayload">The protocol range payload to convert.</param>
	/// <param name="range">Receives the converted range.</param>
	/// <returns>
	/// <see langword="true"/> when the range payload contained non-negative start and end positions and the end
	/// is not positioned before the start; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool TryGetTextPositionRange(RangePayload? rangePayload, out TextPositionRange range)
	{
		range = default;

		if (
			rangePayload is not { } payload
			|| !ProtocolPositionConversion.TryGetTextPosition(payload.Start, out TextPosition start)
			|| !ProtocolPositionConversion.TryGetTextPosition(payload.End, out TextPosition end)
		)
		{
			return false;
		}

		var converted = new TextPositionRange(start, end);

		// An inverted range identifies no content; converting it would turn a malformed payload into a real edit.
		if (converted.IsReversed)
			return false;

		range = converted;
		return true;
	}

	/// <summary>
	/// Converts a protocol range payload into a zero-based offset range against the document that a line map describes.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the range has non-negative coordinates and its end does not precede its start,
	/// both on the raw coordinates and after the line map clamps them; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="lineMap"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This is the rule of a range that only selects or highlights text, such as a hover range or an outline range.
	/// A malformed range is rejected on its raw coordinates, and a stale one is clamped to the document,
	/// a line past the last line to the last line and a character past the end of a line to the line end.
	/// A character is one UTF-16 code unit, as a .NET string index is, so no encoding conversion applies.
	/// </para>
	/// <para>
	/// A completion edit and a diagnostic follow other rules on purpose,
	/// which the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderRequestsInternals.md#response-mapping">response mapping</see>
	/// section of the request internals guide describes.
	/// </para>
	/// </remarks>
	public static bool TryGetOffsetRange(RangePayload? rangePayload, TextLineMap lineMap, out TextRange offsetRange)
	{
		ArgumentNullException.ThrowIfNull(lineMap);

		offsetRange = default;
		return TryGetTextPositionRange(rangePayload, out TextPositionRange positionRange) && lineMap.TryGetOffsetRange(positionRange, out offsetRange);
	}

	/// <summary>Converts a text-position range into a protocol range, clamping negative coordinates to zero.</summary>
	/// <param name="range">The text-position range to convert.</param>
	/// <returns>The protocol range with non-negative coordinates.</returns>
	public static RangePayload ToProtocolRange(TextPositionRange range) =>
		new(ProtocolPositionConversion.ToProtocolPosition(range.Start), ProtocolPositionConversion.ToProtocolPosition(range.End));

	/// <summary>Converts an offset range of the document that a line map describes into a protocol range.</summary>
	/// <param name="range">The offset range to convert, which the line map clamps to the document.</param>
	/// <param name="lineMap">
	/// The line map of the document, which numbers lines as the protocol side of the conversion does.
	/// </param>
	/// <returns>The protocol range.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="lineMap"/> is <see langword="null"/>.</exception>
	public static RangePayload ToProtocolRange(TextRange range, TextLineMap lineMap)
	{
		ArgumentNullException.ThrowIfNull(lineMap);
		return ToProtocolRange(lineMap.GetPositionRange(range));
	}
}
