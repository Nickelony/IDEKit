using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Parses the items and the calls of the hierarchy requests into the shared model.</summary>
/// <remarks>
/// An entry without a name, a usable URI, a defined kind or usable ranges is dropped individually, so a malformed entry under-reports the list
/// instead of failing it. An item in a document that is no file keeps its URI, whose <see cref="DocumentUri.LocalPath"/> is <see langword="null"/>.
/// A range of a call that cannot be converted is left out of its call, and the call stays.
/// </remarks>
internal sealed class HierarchyResponseParser(
	object owner,
	long connectionGeneration,
	FileUriAuthorityPolicy authority,
	DocumentUri? requestDocumentUri = null,
	DocumentUriComparer? comparer = null
)
{
	/// <summary>Parses the items that a prepare, supertypes or subtypes request answered.</summary>
	internal IReadOnlyList<HierarchyItem> ParseItems(IReadOnlyList<HierarchyItemPayload>? response)
	{
		if (response is not { Count: > 0 })
			return [];

		return [.. response.Select(ParseItem).OfType<HierarchyItem>()];
	}

	/// <summary>Parses the callers that <c>callHierarchy/incomingCalls</c> answered.</summary>
	internal IReadOnlyList<HierarchyCall> ParseIncoming(IReadOnlyList<CallHierarchyIncomingCallPayload>? response)
	{
		if (response is not { Count: > 0 })
			return [];

		return [.. response.Select(call => ParseCall(call?.From, call?.FromRanges)).OfType<HierarchyCall>()];
	}

	/// <summary>Parses the callees that <c>callHierarchy/outgoingCalls</c> answered.</summary>
	internal IReadOnlyList<HierarchyCall> ParseOutgoing(IReadOnlyList<CallHierarchyOutgoingCallPayload>? response)
	{
		if (response is not { Count: > 0 })
			return [];

		return [.. response.Select(call => ParseCall(call?.To, call?.FromRanges)).OfType<HierarchyCall>()];
	}

	private HierarchyCall? ParseCall(HierarchyItemPayload? payload, IReadOnlyList<RangePayload>? fromRanges)
	{
		if (ParseItem(payload) is not { } item)
			return null;

		List<TextPositionRange> ranges = [];

		foreach (RangePayload range in fromRanges ?? [])
		{
			if (ProtocolRangeConversion.TryGetTextPositionRange(range, out TextPositionRange converted))
				ranges.Add(converted);
		}

		return new HierarchyCall(item, ranges);
	}

	private HierarchyItem? ParseItem(HierarchyItemPayload? payload)
	{
		if (
			payload is not { Name: { } name }
			|| string.IsNullOrWhiteSpace(name)
			|| !DocumentSymbolKindConversion.TryFromProtocol(payload.Kind, out DocumentSymbolKind kind)
			|| !DocumentUri.TryParse(payload.Uri, authority, out DocumentUri? documentUri)
			|| !ProtocolRangeConversion.TryGetTextPositionRange(payload.Range, out TextPositionRange range)
			|| !ProtocolRangeConversion.TryGetTextPositionRange(payload.SelectionRange, out TextPositionRange selectionRange)
		)
		{
			return null;
		}

		// A server names the requested document by a URI whose text can differ from the request's, so the item names it the way the request did.
		if (requestDocumentUri is not null && comparer is not null && comparer.Equals(documentUri, requestDocumentUri))
			documentUri = requestDocumentUri;

		return new HierarchyItem(name, kind, documentUri, range, selectionRange)
		{
			Detail = payload.Detail,
			IsDeprecated = payload.Tags?.Contains(SymbolTag.Deprecated) == true,
			Data = new HierarchyOffer(payload, owner, connectionGeneration),
		};
	}
}
