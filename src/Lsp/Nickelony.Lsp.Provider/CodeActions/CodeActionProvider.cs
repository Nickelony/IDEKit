using System.Text.Json;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers code-action requests with the language server's <c>textDocument/codeAction</c> response, resolves a chosen
/// action through <c>codeAction/resolve</c>, and runs its command through <c>workspace/executeCommand</c>.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">
/// The client, the tracked documents, the document identity and the logger the requests need.
/// </param>
/// <param name="requestRunner">
/// The runner that sends the resolve and command requests, which are not scoped to a document.
/// </param>
/// <param name="clientCodeActionsFactory">
/// Builds the actions to offer in place of an action whose command only the client can run,
/// or is <see langword="null"/> to omit such an action.
/// </param>
internal sealed class CodeActionProvider(
	IDocumentRequestPipeline pipeline,
	ProviderContext context,
	RequestRunner requestRunner,
	Func<ClientCodeCommand, IReadOnlyList<ClientCodeAction>?>? clientCodeActionsFactory = null
) : ICodeActionProvider, ICodeActionResolver, ICodeActionCommandRunner
{
	// Host-built command arguments reach the server with the wire casing the client uses for every payload it serializes itself.
	private static readonly JsonSerializerOptions s_argumentOptions = LspSerialization.ForPayloads();

	/// <inheritdoc/>
	public Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(CodeActionRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			request: new DocumentRequestDescriptor<CodeActionResponse?, IReadOnlyList<CodeAction>>(
				buildRequest: (textDocument, _, document) =>
				{
					TextLineMap lineMap = document.LineMap;

					TextPositionRange range = lineMap.GetPositionRange(request.Range);

					(IReadOnlyList<DiagnosticEntry> diagnostics, string? sourceContent) = context.Documents.GetDiagnosticsWithSourceContent(
						document.DocumentUri
					);

					return ServerRequest.Create(
						LspMethodNames.CodeAction,

						new CodeActionParams(
							textDocument,
							ProtocolRangeConversion.ToProtocolRange(range),
							// The protocol context carries the diagnostics currently reported for the requested
							// range, because a server derives its quick-fix family from them, so an empty context
							// would suppress it. The build runs inside the request factory, after the request gates.
							CodeActionContextConversion.ToProtocol(request, lineMap, diagnostics, sourceContent)
						),

						LanguageServerClientExtensions.RequestCodeActionAsync
					);
				},

				parseResponse: (response, document) =>
					RequestedDocumentUriReplacer.Replace(
						actions: CodeActionResponseParser.Parse(
							response,
							request,
							// The connection that is active as the pipeline hands over the response answered it, and the data of each action means something only to it.
							connectionGeneration: context.Client?.ConnectionGeneration ?? 0,
							capabilities: context.Client?.NegotiatedCapabilities ?? NegotiatedServerCapabilities.None,
							documentIdentity: context.Options.DocumentIdentity,
							logger: context.Logger,
							authority: context.Options.FileUriAuthority,
							maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters,

							targets: new EditTargetPolicy(
								IsTracked: context.Documents.IsTracked,
								Positions: context.PositionMapper,
								HostVersionOf: context.Documents.GetHostVersion,
								AllowsResourceOperations: context.Options.ApplyResourceOperations
							),

							clientCodeActions: clientCodeActionsFactory
						),

						requestDocumentUri: request.DocumentUri,
						comparer: context.Options.DocumentIdentity.Comparer
					),

				fallbackValue: [],
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsCodeActions
			),

			cancellationToken
		);
	}

	/// <inheritdoc/>
	public async Task<CodeAction> ResolveAsync(CodeAction action, CancellationToken cancellationToken = default)
	{
		if (action.Data is not CodeActionOffer offer || context.Client is not { } client || !client.NegotiatedCapabilities.SupportsCodeActionResolve)
			return action;

		// The server resolves the action against the text it holds, so an action offered for other text is refused instead of resolved against it.
		if (!DocumentHolds(offer))
		{
			context.Logger.LogDebug(
				"Not resolving code action '{Title}' because '{DocumentUri}' changed since the action was offered.",
				context.CutServerText(action.Title),
				offer.DocumentUri
			);

			return action;
		}

		// The data of an action means something to the server that offered it, on the connection that offered it, and to no other.
		if (offer.ConnectionGeneration != client.ConnectionGeneration)
		{
			context.Logger.LogDebug(
				"Not resolving code action '{Title}' because the connection that offered it ended.",
				context.CutServerText(action.Title)
			);

			return action;
		}

		// An action that a profile built from a client command names the request that resolves it, and every other action resolves as the server sent it.
		ServerRequest<CodeActionPayload?> resolveRequest = offer.Resolution is { } resolution
			? new ServerRequest<CodeActionPayload?>(
				resolution.Method,
				(resolvingClient, token) => resolvingClient.SendRequestAsync<CodeActionPayload?>(resolution.Method, resolution.Parameters, token)
			)
			: ServerRequest.Create(LspMethodNames.CodeActionResolve, offer.Payload, LanguageServerClientExtensions.ResolveCodeActionAsync);

		return await ResolveRunner
			.RunAsync<CodeActionPayload, CodeAction>(
				requestRunner,
				request: resolveRequest,
				unresolvedItem: action,
				isListingConnectionActive: () => offer.ConnectionGeneration == client.ConnectionGeneration,
				adopt: resolved => ParseResolved(resolved, offer, client, action),

				logFailure: exception =>
					context.Logger.LogWarning(
						exception,
						"Failed to resolve {DisplayName} code action '{Title}'; falling back to the unresolved action.",
						context.ProviderDisplayName,
						context.CutServerText(action.Title)
					),

				cancellationToken,

				logConnectionChanged: () =>
					context.Logger.LogDebug(
						"Discarding the resolution of code action '{Title}' because the connection changed while the server computed it.",
						context.CutServerText(action.Title)
					)
			)
			.ConfigureAwait(false);
	}

	private CodeAction? ParseResolved(CodeActionPayload resolved, CodeActionOffer offer, ILanguageServerClient client, CodeAction action)
	{
		// The edit of the answer addresses the offered text, and the document can change while the server computes it.
		if (!DocumentHolds(offer))
		{
			context.Logger.LogDebug(
				"Discarding the resolution of code action '{Title}' because '{DocumentUri}' changed while the server computed it.",
				context.CutServerText(action.Title),
				offer.DocumentUri
			);

			return null;
		}

		CodeAction? resolvedAction = CodeActionResponseParser.ParseResolved(
			resolved,
			offer,
			capabilities: client.NegotiatedCapabilities,
			documentIdentity: context.Options.DocumentIdentity,
			logger: context.Logger,
			authority: context.Options.FileUriAuthority,
			maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters,

			targets: new EditTargetPolicy(
				IsTracked: context.Documents.IsTracked,
				Positions: context.PositionMapper,
				HostVersionOf: context.Documents.GetHostVersion,
				AllowsResourceOperations: context.Options.ApplyResourceOperations
			)
		);

		if (resolvedAction is null)
			return null;

		return RequestedDocumentUriReplacer.Replace(
			actions: [resolvedAction],
			requestDocumentUri: offer.DocumentUri,
			comparer: context.Options.DocumentIdentity.Comparer
		)[0];
	}

	/// <inheritdoc/>
	public async Task<bool> TryRunAsync(CodeActionCommand command, CancellationToken cancellationToken = default)
	{
		if (context.Client is not { } client || !client.NegotiatedCapabilities.ExecuteCommands.Contains(command.Name, StringComparer.Ordinal))
		{
			context.Logger.LogDebug(
				"Not running command '{Command}' because the {DisplayName} server does not execute it.",
				context.CutServerText(command.Name),
				context.ProviderDisplayName
			);

			return false;
		}

		// The command can change state on the server, so the runner sends it once: no timeout, no restart count and no retry across a connection boundary.
		(bool succeeded, _) = await requestRunner
			.SendOnceAsync(
				ServerRequest.Create(
					LspMethodNames.ExecuteCommand,
					new ExecuteCommandParams(command.Name, ToElements(command.Arguments)),
					LanguageServerClientExtensions.RequestExecuteCommandAsync
				),

				cancellationToken
			)
			.ConfigureAwait(false);

		return succeeded;
	}

	// The server resolves against the text it holds, and the action addresses the text it was offered for.
	private bool DocumentHolds(CodeActionOffer offer) => context.Documents.HoldsContent(offer.DocumentUri, offer.DocumentText);

	// The arguments of an action this provider parsed are the server's own elements; an argument that a host built is serialized with the protocol options.
	private static List<JsonElement>? ToElements(IReadOnlyList<object?> arguments)
	{
		return arguments.Count == 0
			? null
			:
			[
				.. arguments.Select(static argument =>
					argument is JsonElement element ? element : JsonSerializer.SerializeToElement(argument, s_argumentOptions)
				),
			];
	}
}
