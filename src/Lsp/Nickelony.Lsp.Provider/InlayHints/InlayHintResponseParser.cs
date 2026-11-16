using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class InlayHintResponseParser
{
	private const int TypeKind = 1;
	private const int ParameterKind = 2;

	/// <summary>Parses the hints of a <c>textDocument/inlayHint</c> response into the shared model.</summary>
	/// <remarks>
	/// A hint without a position or without label text is dropped individually, and a hint whose position lies
	/// beyond the text is placed at the end of the text, as every position conversion does.
	/// </remarks>
	internal static IReadOnlyList<InlayHint> Parse(
		IReadOnlyList<InlayHintPayload>? response,
		RequestedDocument document,
		object owner,
		long connectionGeneration
	)
	{
		if (response is null || response.Count == 0)
			return [];

		var hints = new List<InlayHint>(response.Count);

		foreach (InlayHintPayload payload in response)
		{
			if (
				payload is not { Position: { } position, Label: { } label }
				|| !ProtocolPositionConversion.TryGetTextPosition(position, out TextPosition textPosition)
				|| label.Text is not { Length: > 0 } text
			)
			{
				continue;
			}

			hints.Add(
				new InlayHint(document.LineMap.GetOffset(textPosition), text, ToKind(payload.Kind))
				{
					PaddingLeft = payload.PaddingLeft == true,
					PaddingRight = payload.PaddingRight == true,
					Tooltip = ToTooltip(payload),
					Data = new InlayHintOffer(payload, owner, connectionGeneration),
				}
			);
		}

		return hints;
	}

	/// <summary>Parses the hint that an <c>inlayHint/resolve</c> request answered.</summary>
	/// <param name="resolved">The resolved hint payload.</param>
	/// <param name="hint">The hint that was resolved, whose offset and label the answer keeps.</param>
	/// <param name="offer">
	/// The offer of the hint that was resolved, whose owner and generation the answer inherits.
	/// </param>
	/// <returns>The resolved hint, or <see langword="null"/> when the answer adds no tooltip.</returns>
	internal static InlayHint? ParseResolved(InlayHintPayload resolved, InlayHint hint, InlayHintOffer offer)
	{
		// The document can change while the server computes the details, so the resolved hint keeps the place and the text it was listed with.
		return ToTooltip(resolved) is { } tooltip
			? new InlayHint(hint.Offset, hint.Label, hint.Kind)
			{
				PaddingLeft = hint.PaddingLeft,
				PaddingRight = hint.PaddingRight,
				Tooltip = tooltip,
				Data = offer with { Payload = resolved },
			}
			: null;
	}

	private static InlayHintKind ToKind(int? kind)
	{
		return kind switch
		{
			TypeKind => InlayHintKind.Type,
			ParameterKind => InlayHintKind.Parameter,
			_ => InlayHintKind.Other,
		};
	}

	// The tooltip of the hint wins, and the tooltips of the label parts stand in for it, one paragraph per part, when the server gives parts only.
	private static MarkupContent? ToTooltip(InlayHintPayload payload)
	{
		if (MarkupContentParser.Parse(payload.Tooltip) is { IsBlank: false } tooltip)
			return tooltip;

		InlayHintLabelPayload? label = payload.Label;
		List<string> partTooltips = [];

		foreach (InlayHintLabelPartPayload part in label?.Parts ?? [])
		{
			if (MarkupContentParser.Parse(part.Tooltip) is { IsBlank: false } partTooltip)
				partTooltips.Add(partTooltip.Value);
		}

		return partTooltips.Count == 0 ? null : MarkupContent.FromPlainText(string.Join("\n\n", partTooltips));
	}
}
