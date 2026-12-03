using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers the type definition, declaration and implementation requests with the language server's responses,
/// which carry the parameters and the locations of <c>textDocument/definition</c>.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">
/// The provider context, whose options decide whether a location is in the requested document.
/// </param>
/// <remarks>
/// A request without a symbol offset has nothing to send, and a server that does not advertise the feature
/// is not asked, so both resolve to the documented fallback.
/// </remarks>
internal sealed class RelatedDefinitionProvider(IDocumentRequestPipeline pipeline, ProviderContext context)
	: ITypeDefinitionProvider,
		IDeclarationProvider,
		IImplementationProvider
{
	/// <inheritdoc/>
	public async Task<DefinitionLocation?> GetTypeDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<DefinitionLocation> locations = await SendAsync(
				request,
				method: LspMethodNames.TypeDefinition,
				sendAsync: LanguageServerClientExtensions.RequestTypeDefinitionAsync,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsTypeDefinition,
				cancellationToken
			)
			.ConfigureAwait(false);

		return locations.Count == 0 ? null : locations[0];
	}

	/// <inheritdoc/>
	public async Task<DefinitionLocation?> GetDeclarationAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<DefinitionLocation> locations = await SendAsync(
				request,
				method: LspMethodNames.Declaration,
				sendAsync: LanguageServerClientExtensions.RequestDeclarationAsync,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsDeclaration,
				cancellationToken
			)
			.ConfigureAwait(false);

		return locations.Count == 0 ? null : locations[0];
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<DefinitionLocation>> GetImplementationsAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		return SendAsync(
			request,
			method: LspMethodNames.Implementation,
			sendAsync: LanguageServerClientExtensions.RequestImplementationAsync,
			supportsRequest: static client => client.NegotiatedCapabilities.SupportsImplementation,
			cancellationToken
		);
	}

	private Task<IReadOnlyList<DefinitionLocation>> SendAsync(
		DefinitionRequest request,
		string method,
		Func<ILanguageServerClient, TextDocumentPositionParams, CancellationToken, Task<DefinitionResponse?>> sendAsync,
		Func<ILanguageServerClient, bool> supportsRequest,
		CancellationToken cancellationToken
	)
	{
		if (request.SymbolOffset is not { } symbolOffset)
			return Task.FromResult<IReadOnlyList<DefinitionLocation>>([]);

		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			request: new DocumentRequestDescriptor<DefinitionResponse?, IReadOnlyList<DefinitionLocation>>(
				buildRequest: (textDocument, position, _) =>
					ServerRequest.Create(method, new TextDocumentPositionParams(textDocument, position), sendAsync),

				parseResponse: (response, document) =>
					[
						.. DefinitionResponseParser
							.ParseAll(
								response,
								context.Options.FileUriAuthority,
								document.BeginLocationPositions(context.PositionMapper, context.Options.IdentityPolicy.Comparer)
							)
							.Select(location =>
								RequestedDocumentUriReplacer.Replace(location, document.DocumentUri, context.Options.IdentityPolicy.Comparer)
							)
							.OfType<DefinitionLocation>(),
					],

				fallbackValue: [],
				supportsRequest,
				offset: symbolOffset
			),

			cancellationToken
		);
	}
}
