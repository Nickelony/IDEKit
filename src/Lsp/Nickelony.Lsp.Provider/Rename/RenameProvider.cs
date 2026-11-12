using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Answers rename requests with the language server's <c>textDocument/rename</c> response.</summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">
/// The provider context: its options decide whether two edited URIs are one document, its logger records a workspace edit the parser had to drop,
/// and its tracked documents map the version the server states for a document to the host's version of that text.
/// </param>
internal sealed class RenameProvider(IDocumentRequestPipeline pipeline, ProviderContext context) : IRenameProvider
{
	/// <inheritdoc/>
	/// <remarks>
	/// A server that advertises <c>prepareProvider</c> answers the question, and a <see langword="null"/> answer, a rejection or an unusable answer
	/// reads as a symbol that cannot be renamed. A server that supports rename without <c>prepareProvider</c> cannot be asked, so the preparation
	/// is the identifier at the offset, which is the default behavior that the specification gives a client. A server that supports no rename
	/// prepares nothing.
	/// </remarks>
	public async Task<RenamePreparation?> PrepareRenameAsync(RenamePreparationRequest request, CancellationToken cancellationToken = default)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<PrepareRenameResponse?, RenamePreparation?>(
					buildRequest: static (textDocument, position, _) =>
						ServerRequest.Create(
							LspMethodNames.PrepareRename,
							new TextDocumentPositionParams(textDocument, position),
							LanguageServerClientExtensions.RequestPrepareRenameAsync
						),

					parseResponse: (response, document) => ParsePreparation(response, request, document),
					fallbackValue: null,
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsPrepareRename,
					offset: request.SymbolOffset,

					unsupportedValue: client =>
						client.NegotiatedCapabilities.SupportsRename ? RenamePreparation.FromWordAt(request.DocumentText, request.SymbolOffset) : null
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkspaceEdit?> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(request.NewName))
			return null;

		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<WorkspaceEditPayload?, WorkspaceEdit?>(
					buildRequest: (textDocument, position, _) =>
						ServerRequest.Create(
							LspMethodNames.Rename,
							new RenameParams(textDocument, position, request.NewName),
							LanguageServerClientExtensions.RequestRenameAsync
						),

					parseResponse: (response, document) =>
						RequestedDocumentUriReplacer.Replace(
							edit: WorkspaceEditParser.Parse(
								response,
								documentIdentity: context.Options.DocumentIdentity,
								logger: context.Logger,
								hostVersionOf: context.Documents.GetHostVersion,
								isTracked: context.Documents.IsTracked,
								authority: context.Options.FileUriAuthority,
								maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters,
								positions: context.PositionMapper,
								allowsResourceOperations: context.Options.ApplyResourceOperations
							),

							requestDocumentUri: request.DocumentUri,
							comparer: context.Options.DocumentIdentity.Comparer
						),

					fallbackValue: null,
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsRename,
					offset: request.SymbolOffset
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private static RenamePreparation? ParsePreparation(PrepareRenameResponse? response, RenamePreparationRequest request, RequestedDocument document)
	{
		if (response is null)
			return null;

		if (response.DefaultBehavior)
			return RenamePreparation.FromWordAt(request.DocumentText, request.SymbolOffset);

		if (
			!ProtocolRangeConversion.TryGetTextPositionRange(response.Range, out TextPositionRange range)
			|| !document.LineMap.TryGetOffsets(range, out TextRange offsetRange)
		)
		{
			return null;
		}

		// The offsets above index the text the server holds, and the host counts its lines by its own rule, so the range is converted.
		TextPositionRange hostRange = document.Positions.Begin().ToHost(document.DocumentUri, range);

		return new RenamePreparation(hostRange, response.Placeholder ?? request.DocumentText.Substring(offsetRange.Offset, offsetRange.Length));
	}
}
