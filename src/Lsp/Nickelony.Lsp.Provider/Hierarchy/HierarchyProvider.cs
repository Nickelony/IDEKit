using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers the call-hierarchy and type-hierarchy requests with the language server's prepare responses,
/// and expands a listed item through the requests that name the item.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped prepare requests.</param>
/// <param name="context">The client, the options and the logger the requests need.</param>
/// <param name="requestRunner">
/// The runner that sends the expansion requests, which are not scoped to a document.
/// </param>
internal sealed class HierarchyProvider(IDocumentRequestPipeline pipeline, ProviderContext context, RequestRunner requestRunner)
	: ICallHierarchyProvider,
		ITypeHierarchyProvider
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<HierarchyItem>> PrepareCallHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default)
	{
		return PrepareAsync(
			request,
			method: LspMethodNames.PrepareCallHierarchy,
			sendAsync: LanguageServerClientExtensions.RequestPrepareCallHierarchyAsync,
			supportsRequest: static client => client.NegotiatedCapabilities.SupportsCallHierarchy,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<HierarchyItem>> PrepareTypeHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default)
	{
		return PrepareAsync(
			request,
			method: LspMethodNames.PrepareTypeHierarchy,
			sendAsync: LanguageServerClientExtensions.RequestPrepareTypeHierarchyAsync,
			supportsRequest: static client => client.NegotiatedCapabilities.SupportsTypeHierarchy,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<HierarchyCall>?> GetIncomingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		return ExpandAsync(
			item,
			method: LspMethodNames.CallHierarchyIncomingCalls,
			sendAsync: LanguageServerClientExtensions.RequestCallHierarchyIncomingCallsAsync,
			supportsRequest: static client => client.NegotiatedCapabilities.SupportsCallHierarchy,
			parse: static (parser, _, response) => parser.ParseIncoming(response),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<HierarchyCall>?> GetOutgoingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		return ExpandAsync(
			item,
			method: LspMethodNames.CallHierarchyOutgoingCalls,
			sendAsync: LanguageServerClientExtensions.RequestCallHierarchyOutgoingCallsAsync,
			supportsRequest: static client => client.NegotiatedCapabilities.SupportsCallHierarchy,
			parse: static (parser, item, response) => parser.ParseOutgoing(response, item.DocumentUri),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<HierarchyItem>?> GetSupertypesAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		return await ExpandAsync(
				item,
				method: LspMethodNames.TypeHierarchySupertypes,
				sendAsync: LanguageServerClientExtensions.RequestTypeHierarchySupertypesAsync,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsTypeHierarchy,
				parse: static (parser, _, response) => parser.ParseItems(response),
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<HierarchyItem>?> GetSubtypesAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		return await ExpandAsync(
				item,
				method: LspMethodNames.TypeHierarchySubtypes,
				sendAsync: LanguageServerClientExtensions.RequestTypeHierarchySubtypesAsync,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsTypeHierarchy,
				parse: static (parser, _, response) => parser.ParseItems(response),
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private Task<IReadOnlyList<HierarchyItem>> PrepareAsync(
		HierarchyRequest request,
		string method,
		Func<ILanguageServerClient, TextDocumentPositionParams, CancellationToken, Task<IReadOnlyList<HierarchyItemPayload>?>> sendAsync,
		Func<ILanguageServerClient, bool> supportsRequest,
		CancellationToken cancellationToken
	)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			request: new DocumentRequestDescriptor<IReadOnlyList<HierarchyItemPayload>?, IReadOnlyList<HierarchyItem>>(
				buildRequest: (textDocument, position, _) =>
					ServerRequest.Create(method, new TextDocumentPositionParams(textDocument, position), sendAsync),

				parseResponse: (response, document) =>
					CreateParser(
							request.DocumentUri,
							document.BeginLocationPositions(context.PositionMapper, context.Options.IdentityPolicy.Comparer)
						)
						.ParseItems(response),

				fallbackValue: [],
				supportsRequest,
				offset: request.SymbolOffset
			),

			cancellationToken
		);
	}

	// The data of an item means something to the server that listed it, on the connection that listed it, and to no other, so any other item
	// gets no answer and sends no request.
	private async Task<IReadOnlyList<TResult>?> ExpandAsync<TPayload, TResult>(
		HierarchyItem item,
		string method,
		Func<ILanguageServerClient, HierarchyItemParams, CancellationToken, Task<IReadOnlyList<TPayload>?>> sendAsync,
		Func<ILanguageServerClient, bool> supportsRequest,
		Func<HierarchyResponseParser, HierarchyItem, IReadOnlyList<TPayload>?, IReadOnlyList<TResult>> parse,
		CancellationToken cancellationToken
	)
	{
		if (
			item.Data is not HierarchyOffer offer
			|| !ReferenceEquals(offer.Owner, this)
			|| context.Client is not { } client
			|| !supportsRequest(client)
			|| offer.ConnectionGeneration != client.ConnectionGeneration
		)
		{
			return null;
		}

		try
		{
			(bool succeeded, IReadOnlyList<TPayload>? response) = await requestRunner
				.SendOutcomeAsync(ServerRequest.Create(method, new HierarchyItemParams(offer.Payload), sendAsync), cancellationToken)
				.ConfigureAwait(false);

			// A connection that changed while the server computed the answer, or that the request was retried on, never saw the data of the item.
			if (!succeeded || offer.ConnectionGeneration != client.ConnectionGeneration)
				return null;

			// The answer of the server can be JSON null, which means it knows no entry, and the provider reads it like an empty list.
			return parse(CreateParser(requestDocumentUri: null, context.PositionMapper.Begin()), item, response);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception exception)
		{
			context.Logger.LogWarning(
				exception,
				"Failed to expand a {DisplayName} hierarchy item with '{Method}'.",
				context.ProviderDisplayName,
				method
			);

			return null;
		}
	}

	private HierarchyResponseParser CreateParser(DocumentUri? requestDocumentUri, ServerLineMapCache positions)
	{
		return new HierarchyResponseParser(
			owner: this,
			// The connection that is active as the response arrives answered it, and the data of each item means something only to it.
			connectionGeneration: context.Client?.ConnectionGeneration ?? 0,
			authority: context.Options.FileUriAuthority,
			requestDocumentUri,
			comparer: context.Options.IdentityPolicy.Comparer,
			positions
		);
	}
}
