using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Converts between LSP text edits and the text edits of the editor models.</summary>
/// <remarks>
/// A protocol edit stays nullable in its range and its text, so a response that omits one still deserializes.
/// A conversion that reads such an edit reports <see langword="false"/> for it instead of turning a malformed payload
/// into a real edit, as <see cref="ProtocolRangeConversion"/> does for a range.
/// </remarks>
public static class ProtocolEditConversion
{
	/// <summary>Converts a protocol edit into an edit that addresses lines and characters.</summary>
	/// <param name="edit">The protocol edit to convert.</param>
	/// <param name="textEdit">Receives the converted edit.</param>
	/// <returns>
	/// <see langword="true"/> when the edit has a valid range and replacement text; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool TryGetTextEdit(TextEditPayload edit, [NotNullWhen(true)] out TextEdit? textEdit)
	{
		textEdit = null;

		if (!ProtocolRangeConversion.TryGetTextPositionRange(edit.Range, out TextPositionRange range) || edit.NewText is null)
			return false;

		textEdit = new TextEdit(range, edit.NewText);
		return true;
	}

	/// <summary>
	/// Converts a protocol edit into an edit that addresses offsets of the document that a line map describes.
	/// </summary>
	/// <param name="edit">The protocol edit to convert.</param>
	/// <param name="lineMap">The line map of the document the edit was computed for.</param>
	/// <param name="incrementalEdit">Receives the converted edit.</param>
	/// <returns>
	/// <see langword="true"/> when the edit has a valid range, which the line map clamps to the document,
	/// and replacement text; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="lineMap"/> is <see langword="null"/>.</exception>
	public static bool TryGetIncrementalEdit(TextEditPayload edit, TextLineMap lineMap, out TextIncrementalEdit incrementalEdit)
	{
		ArgumentNullException.ThrowIfNull(lineMap);

		incrementalEdit = default;

		if (!ProtocolRangeConversion.TryGetOffsetRange(edit.Range, lineMap, out TextRange range) || edit.NewText is null)
			return false;

		incrementalEdit = new TextIncrementalEdit(range, edit.NewText);
		return true;
	}

	/// <summary>Converts an edit that addresses lines and characters into a protocol edit.</summary>
	/// <param name="edit">The edit to convert.</param>
	/// <returns>The protocol edit, whose negative coordinates are clamped to zero.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="edit"/> is <see langword="null"/>.</exception>
	public static TextEditPayload ToProtocolEdit(TextEdit edit)
	{
		ArgumentNullException.ThrowIfNull(edit);
		return new TextEditPayload(ProtocolRangeConversion.ToProtocolRange(edit.Range), edit.NewText);
	}

	/// <summary>Converts an edit that addresses offsets into a protocol edit.</summary>
	/// <param name="edit">The edit to convert.</param>
	/// <param name="lineMap">The line map of the document the edit addresses.</param>
	/// <returns>The protocol edit.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="lineMap"/> is <see langword="null"/>.</exception>
	public static TextEditPayload ToProtocolEdit(TextIncrementalEdit edit, TextLineMap lineMap)
	{
		ArgumentNullException.ThrowIfNull(lineMap);
		return new TextEditPayload(ProtocolRangeConversion.ToProtocolRange(edit.Range, lineMap), edit.NewText);
	}
}
