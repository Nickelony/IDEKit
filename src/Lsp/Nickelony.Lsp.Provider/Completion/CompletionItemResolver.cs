using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Completes a listed completion item through the language server's <c>completionItem/resolve</c> request.
/// </summary>
/// <param name="context">The client, the tracked documents and the logger the resolve request needs.</param>
/// <param name="requestRunner">The runner that sends the resolve request.</param>
/// <param name="clientEditFactory">
/// Turns the command of an item that only the client can run into an edit, or is <see langword="null"/> for none.
/// </param>
/// <remarks>
/// The data of an item means something only to the server that listed it, on the connection that listed it, so an item
/// resolves on that connection and no other. A failure other than the cancellation of the caller
/// returns the unresolved item. A server can send the command of an item with the resolved item only, and a client edit
/// that the profile builds from it takes the place of the edit the item was listed with.
/// </remarks>
internal sealed class CompletionItemResolver(
	ProviderContext context,
	RequestRunner requestRunner,
	Func<ClientCompletionCommand, ClientCompletionEdit?>? clientEditFactory = null
)
{
	/// <summary>Creates the reader of the commands that the items of an answer carry.</summary>
	/// <returns>
	/// A reader that asks the negotiated capabilities of the client when it reads, so it follows a restart.
	/// </returns>
	internal CompletionCommandReader CreateCommandReader() => new(context, clientEditFactory);

	/// <summary>Creates the factory that gives each item of one completion answer its resolve callback.</summary>
	/// <param name="documentUri">The document the completion request was made for.</param>
	/// <param name="content">The text the request captured, which the offsets of a resolved edit address.</param>
	/// <param name="lineMap">
	/// The line map of <paramref name="content"/>, which each resolve reuses to map the edits of its answer.
	/// </param>
	/// <returns>
	/// The factory, or <see langword="null"/> when no client is configured or its server does not resolve
	/// completion items.
	/// </returns>
	internal CompletionResolveFactory? CreateFactory(DocumentUri documentUri, string content, TextLineMap lineMap)
	{
		if (context.Client is not { } client)
			return null;

		// The connection that is active as the pipeline hands over the response answered it, and the data of each item means something only to it.
		long connectionGeneration = client.ConnectionGeneration;

		if (!client.NegotiatedCapabilities.SupportsCompletionResolve)
			return null;

		return (unresolvedItem, itemPayload, priorityRank) =>
			resolveCancellationToken =>
				ResolveAsync(
					client,
					connectionGeneration,
					unresolvedItem,
					itemPayload,
					priorityRank,
					documentUri,
					content,
					lineMap,
					cancellationToken: resolveCancellationToken
				);
	}

	private async Task<CompletionItem> ResolveAsync(
		ILanguageServerClient client,
		long connectionGeneration,
		CompletionItem unresolvedItem,
		CompletionItemPayload itemPayload,
		int priorityRank,
		DocumentUri documentUri,
		string content,
		TextLineMap lineMap,
		CancellationToken cancellationToken
	)
	{
		// The callback captures the client instance that negotiated resolve support, and the instance never changes. A capability reset
		// or a restart since the capture ends the connection that listed the item, whose server minted the data of the payload.
		if (!client.NegotiatedCapabilities.SupportsCompletionResolve || client.ConnectionGeneration != connectionGeneration)
			return unresolvedItem;

		return await ResolveRunner
			.RunAsync<CompletionItemPayload, CompletionItem>(
				requestRunner,

				request: ServerRequest.Create(
					LspMethodNames.CompletionResolve,
					itemPayload,
					LanguageServerClientExtensions.ResolveCompletionItemAsync
				),

				unresolvedItem,
				isListingConnectionActive: () => client.ConnectionGeneration == connectionGeneration,

				adopt: resolvedItem =>
				{
					// The resolved payload's text edits are offset-mapped against the content the completion request
					// captured. If the tracked document has moved on since, those offsets do not describe the current
					// text, so the edit fields are dropped before parsing and only the content fields are adopted, rather
					// than committing text at stale offsets.
					CompletionItemPayload payloadToParse = context.Documents.HoldsContent(documentUri, content)
						? resolvedItem
						: resolvedItem with
						{
							TextEdit = null,
							AdditionalTextEdits = null,
							Command = null,
						};

					CompletionCommandResult command = CreateCommandReader().Read(payloadToParse, lineMap);

					if (
						CompletionResponseParser.ParseItem(
							itemPayload: payloadToParse,
							priorityRank,
							lineMap,
							command: command,
							omittedInsertTextFormat: unresolvedItem.InsertTextFormat
						)
						is not { } parsedItem
					)
					{
						return null;
					}

					// The client edit stands for the whole change, so it replaces the edit the item was listed with, which covers only the word.
					return (command.Edit is null ? unresolvedItem : unresolvedItem.WithoutTextEdit()).WithResolvedContent(parsedItem);
				},

				logFailure: exception =>
					context.Logger.LogWarning(
						exception,
						"Failed to resolve {DisplayName} completion item '{Label}'; falling back to the unresolved item.",
						context.ProviderDisplayName,
						context.CutServerText(unresolvedItem.Label)
					),

				cancellationToken
			)
			.ConfigureAwait(false);
	}
}
