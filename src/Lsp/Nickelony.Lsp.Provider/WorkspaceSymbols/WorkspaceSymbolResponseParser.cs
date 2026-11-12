using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class WorkspaceSymbolResponseParser
{
	/// <summary>Parses workspace symbols from an LSP workspace-symbol response into the shared model.</summary>
	/// <remarks>
	/// A symbol whose URI no document can have, such as a <c>file</c> URI that names another machine under the default authority policy,
	/// is dropped individually. A symbol in a document that is no file, such as a metadata document of the server, keeps its URI,
	/// whose <see cref="DocumentUri.LocalPath"/> is <see langword="null"/>, and the host decides how to open it. A symbol whose range is missing
	/// or malformed keeps no range, so a host resolves it before it opens the symbol. When <paramref name="positions"/> is set, the range of a symbol
	/// in a document whose text the provider holds is converted to the host's line numbering.
	/// </remarks>
	internal static IReadOnlyList<WorkspaceSymbol> Parse(
		WorkspaceSymbolResponse? response,
		object owner,
		long connectionGeneration,
		ILogger logger,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null,
		ServerLineMapCache? positions = null
	)
	{
		if (response is null || response.Symbols.Count == 0)
			return [];

		var result = new List<WorkspaceSymbol>(response.Symbols.Count);

		foreach (WorkspaceSymbolPayload payload in response.Symbols)
		{
			if (Create(payload, owner, connectionGeneration, logger, authority, maxLoggedTextCharacters, positions) is { } symbol)
				result.Add(symbol);
		}

		return result;
	}

	/// <summary>Parses the symbol that a <c>workspaceSymbol/resolve</c> request answered.</summary>
	/// <param name="resolved">The resolved symbol payload.</param>
	/// <param name="offer">The offer of the symbol that was resolved, whose owner and generation the answer inherits.</param>
	/// <param name="logger">The logger that records a symbol the parser had to drop.</param>
	/// <param name="authority">What a symbol URI with a remote authority becomes.</param>
	/// <param name="maxLoggedTextCharacters">The most characters of server text one log line carries, or <see langword="null"/> for no cut.</param>
	/// <param name="positions">
	/// Converts the range of the symbol to the host's line numbering, or <see langword="null"/> to keep the server's positions.
	/// </param>
	/// <returns>The resolved symbol, or <see langword="null"/> when the payload is not usable.</returns>
	internal static WorkspaceSymbol? ParseResolved(
		WorkspaceSymbolPayload resolved,
		WorkspaceSymbolOffer offer,
		ILogger logger,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		int? maxLoggedTextCharacters = null,
		ServerLineMapCache? positions = null
	)
	{
		return Create(
			payload: resolved,
			owner: offer.Owner,
			connectionGeneration: offer.ConnectionGeneration,
			logger,
			authority,
			maxLoggedTextCharacters,
			positions
		);
	}

	private static WorkspaceSymbol? Create(
		WorkspaceSymbolPayload payload,
		object owner,
		long connectionGeneration,
		ILogger logger,
		FileUriAuthorityPolicy authority,
		int? maxLoggedTextCharacters,
		ServerLineMapCache? positions
	)
	{
		if (string.IsNullOrWhiteSpace(payload.Name) || payload.Location is not WorkspaceSymbolLocationPayload location)
			return null;

		if (!DocumentUri.TryParse(location.Uri, authority, out DocumentUri? documentUri))
		{
			logger.LogDebug(
				"Dropping workspace symbol '{Name}' because its URI '{Uri}' names no document.",
				TextTruncator.Truncate(payload.Name, maxLoggedTextCharacters),
				TextTruncator.Truncate(location.Uri, maxLoggedTextCharacters)
			);

			return null;
		}

		// The protocol defines no default symbol kind, so a kind that a newer server sends maps to File, as the document symbols map it.
		DocumentSymbolKind kind = DocumentSymbolKindConversion.TryFromProtocol(payload.Kind, out DocumentSymbolKind mapped)
			? mapped
			: DocumentSymbolKind.File;

		TextPositionRange? range = ProtocolRangeConversion.TryGetTextPositionRange(location.Range, out TextPositionRange converted)
			? positions?.ToHost(documentUri, converted) ?? converted
			: null;

		return new WorkspaceSymbol(payload.Name, kind, new WorkspaceSymbolLocation(documentUri, range))
		{
			ContainerName = payload.ContainerName,
			// A server that predates the tags sends the deprecated flag of SymbolInformation instead.
			IsDeprecated = payload.Tags?.Contains(SymbolTag.Deprecated) == true || payload.Deprecated == true,
			Data = new WorkspaceSymbolOffer(payload, owner, connectionGeneration),
		};
	}
}
