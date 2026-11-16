using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.Text.Validation;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider;

/// <summary>Holds the markup rules that the per-feature response parsers share.</summary>
internal static class MarkupContentParser
{
	/// <summary>
	/// Applies the parser's shared markup policy to a markup payload: Markdown is line-ending normalized,
	/// plain text is trimmed, and a blank result means the content is absent.
	/// </summary>
	/// <returns>The normalized content, or <see langword="default"/> when the payload carries no usable text.</returns>
	/// <remarks>
	/// Completion documentation, hover content, and signature-help documentation all read
	/// a payload through this method, so they agree on how the text is normalized and on what "no content" means,
	/// and each forwards the result as-is.
	/// </remarks>
	internal static MarkupContent? Parse(Protocol.MarkupContentPayload? payload)
	{
		if (payload is null)
			return null;

		MarkupKind kind = MarkupKindConversion.FromProtocol(payload.Kind);

		// Markdown keeps its surrounding whitespace because it carries indented code blocks and hard
		// line breaks; only its line endings are normalized. Plain text is trimmed. Either way a blank
		// result means the payload carried no usable content.
		string? text = kind == MarkupKind.Markdown ? NormalizeLineTerminators(payload.Value) : OptionalTextNormalizer.Normalize(payload.Value);

		return string.IsNullOrWhiteSpace(text) ? null : new MarkupContent(text, kind);
	}

	private static string? NormalizeLineTerminators(string? text) => text is null ? null : LineTerminatorNormalizer.NormalizeToLineFeeds(text);
}
