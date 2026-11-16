using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Parses the items and the calls of the hierarchy requests into the shared model.</summary>
/// <remarks>
/// An entry without a name, a usable URI or usable ranges is dropped individually,
/// so a malformed entry under-reports the list instead of failing it. A kind that the protocol does not define
/// reads as <see cref="DocumentSymbolKind.Generic"/>, and the entry stays. An item in a document that is no file
/// keeps its URI, whose <see cref="DocumentUri.LocalPath"/> is <see langword="null"/>. A range of a call
/// that cannot be converted is left out of its call, and the call stays. When <c>positions</c> is set,
/// each range is converted to the host's line numbering over the document it lies in, and a range in a document
/// without a known text keeps the server's positions.
/// </remarks>
internal sealed class HierarchyResponseParser(
	object owner,
	long connectionGeneration,
	FileUriAuthorityPolicy authority,
	DocumentUri? requestDocumentUri = null,
	DocumentUriComparer? comparer = null,
	ServerLineMapCache? positions = null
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
	/// <remarks>
	/// The ranges of a call lie in the document of its caller, which is the item that the call names.
	/// </remarks>
	internal IReadOnlyList<HierarchyCall> ParseIncoming(IReadOnlyList<CallHierarchyIncomingCallPayload>? response)
	{
		if (response is not { Count: > 0 })
			return [];

		return [.. response.Select(call => ParseCall(call?.From, call?.FromRanges, callerDocumentUri: null)).OfType<HierarchyCall>()];
	}

	/// <summary>Parses the callees that <c>callHierarchy/outgoingCalls</c> answered.</summary>
	/// <param name="response">The callees the server listed, or <see langword="null"/> for none.</param>
	/// <param name="callerDocumentUri">
	/// The document of the item whose callees were requested, in which the ranges of every call lie.
	/// </param>
	internal IReadOnlyList<HierarchyCall> ParseOutgoing(IReadOnlyList<CallHierarchyOutgoingCallPayload>? response, DocumentUri callerDocumentUri)
	{
		if (response is not { Count: > 0 })
			return [];

		return [.. response.Select(call => ParseCall(call?.To, call?.FromRanges, callerDocumentUri)).OfType<HierarchyCall>()];
	}

	private HierarchyCall? ParseCall(HierarchyItemPayload? payload, IReadOnlyList<RangePayload>? fromRanges, DocumentUri? callerDocumentUri)
	{
		if (ParseItem(payload) is not { } item)
			return null;

		// An incoming call names its caller as the item, and an outgoing call names the callee, so the ranges lie in the document of the item
		// only for an incoming call.
		DocumentUri rangesDocumentUri = callerDocumentUri ?? item.DocumentUri;

		List<TextPositionRange> ranges = [];

		foreach (RangePayload range in fromRanges ?? [])
		{
			if (ProtocolRangeConversion.TryGetTextPositionRange(range, out TextPositionRange converted))
				ranges.Add(positions?.ToHost(rangesDocumentUri, converted) ?? converted);
		}

		return new HierarchyCall(item, ranges);
	}

	private HierarchyItem? ParseItem(HierarchyItemPayload? payload)
	{
		if (
			payload is not { Name: { } name }
			|| string.IsNullOrWhiteSpace(name)
			|| !DocumentUri.TryParse(payload.Uri, authority, out DocumentUri? documentUri)
			|| !ProtocolRangeConversion.TryGetTextPositionRange(payload.Range, out TextPositionRange range)
			|| !ProtocolRangeConversion.TryGetTextPositionRange(payload.SelectionRange, out TextPositionRange selectionRange)
		)
		{
			return null;
		}

		DocumentSymbolKind kind = DocumentSymbolKindConversion.FromProtocol(payload.Kind);

		// A server names the requested document by a URI whose text can differ from the request's, so the item names it the way the request did.
		if (requestDocumentUri is not null && comparer is not null && comparer.Equals(documentUri, requestDocumentUri))
			documentUri = requestDocumentUri;

		if (positions is not null)
		{
			range = positions.ToHost(documentUri, range);
			selectionRange = positions.ToHost(documentUri, selectionRange);
		}

		return new HierarchyItem(name, kind, documentUri, range, selectionRange)
		{
			Detail = payload.Detail,
			IsDeprecated = payload.Tags?.Contains(SymbolTag.Deprecated) == true,
			Data = new HierarchyOffer(payload, owner, connectionGeneration),
		};
	}
}
