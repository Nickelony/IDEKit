using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class DocumentLinkResponseParser
{
	/// <summary>Parses the links of a <c>textDocument/documentLink</c> response into the shared model.</summary>
	/// <remarks>
	/// A link without a usable range, or whose target is text that names no document, is dropped individually. A link without a target is kept,
	/// because the server resolves it when the user chooses it.
	/// </remarks>
	internal static IReadOnlyList<DocumentLink> Parse(
		IReadOnlyList<DocumentLinkPayload>? response,
		RequestedDocument document,
		object owner,
		long connectionGeneration,
		ILogger logger,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null
	)
	{
		if (response is null || response.Count == 0)
			return [];

		var links = new List<DocumentLink>(response.Count);

		foreach (DocumentLinkPayload payload in response)
		{
			if (
				payload is null
				|| !ProtocolRangeConversion.TryGetOffsetRange(payload.Range, document.LineMap, out TextRange range)
				|| range.IsEmpty
			)
			{
				continue;
			}

			if (!TryGetTarget(payload, logger, authority, maxLoggedTextCharacters, out DocumentUri? target))
				continue;

			links.Add(
				new DocumentLink(range, target)
				{
					Tooltip = payload.Tooltip,
					Data = new DocumentLinkOffer(payload, owner, connectionGeneration),
				}
			);
		}

		return links;
	}

	/// <summary>Parses the link that a <c>documentLink/resolve</c> request answered.</summary>
	/// <param name="resolved">The resolved link payload.</param>
	/// <param name="link">The link that was resolved, whose range the answer keeps.</param>
	/// <param name="offer">The offer of the link that was resolved, whose owner and generation the answer inherits.</param>
	/// <param name="logger">The logger that records a link the parser had to drop.</param>
	/// <param name="authority">What a link target with a remote authority becomes.</param>
	/// <param name="maxLoggedTextCharacters">The most characters of server text one log line carries, or <see langword="null"/> for no cut.</param>
	/// <returns>The resolved link, or <see langword="null"/> when the answer names no usable target.</returns>
	internal static DocumentLink? ParseResolved(
		DocumentLinkPayload resolved,
		DocumentLink link,
		DocumentLinkOffer offer,
		ILogger logger,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null
	)
	{
		// The document can change while the server computes the target, so the resolved link keeps the range it was listed with.
		return TryGetTarget(payload: resolved, logger, authority, maxLoggedTextCharacters, out DocumentUri? target) && target is not null
			? new DocumentLink(link.Range, target)
			{
				Tooltip = resolved.Tooltip ?? link.Tooltip,
				Data = offer with { Payload = resolved },
			}
			: null;
	}

	// A link may leave its target to the resolve request, so a missing target succeeds with none, and text that names no document fails.
	private static bool TryGetTarget(
		DocumentLinkPayload payload,
		ILogger logger,
		FileUriAuthorityPolicy authority,
		int? maxLoggedTextCharacters,
		out DocumentUri? target
	)
	{
		target = null;

		if (string.IsNullOrWhiteSpace(payload.Target))
			return true;

		if (DocumentUri.TryParse(payload.Target, authority, out target))
			return true;

		logger.LogDebug("Dropping a document link because its target '{Target}' names no document.", TextTruncator.Truncate(payload.Target, maxLoggedTextCharacters));
		return false;
	}
}
