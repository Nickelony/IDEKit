using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Completes a listed completion item through the language server's <c>completionItem/resolve</c> request.</summary>
/// <param name="context">The client, the tracked documents and the logger the resolve request needs.</param>
/// <param name="requestRunner">The runner that sends the resolve request.</param>
/// <remarks>
/// The data of an item means something only to the server that listed it, on the connection that listed it, so an item resolves on that connection
/// and no other. A failure other than the cancellation of the caller returns the unresolved item.
/// </remarks>
internal sealed class CompletionItemResolver(ProviderContext context, RequestRunner requestRunner)
{
	/// <summary>Creates the factory that gives each item of one completion answer its resolve callback.</summary>
	/// <param name="filePath">The document the completion request was made for.</param>
	/// <param name="content">The text the request captured, which the offsets of a resolved edit address.</param>
	/// <returns>The factory, or <see langword="null"/> when no client is configured or its server does not resolve completion items.</returns>
	internal CompletionResolveFactory? CreateFactory(string filePath, string content)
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
					filePath,
					content,
					cancellationToken: resolveCancellationToken
				);
	}

	private async Task<CompletionItem> ResolveAsync(
		ILanguageServerClient client,
		long connectionGeneration,
		CompletionItem unresolvedItem,
		CompletionItemPayload itemPayload,
		int priorityRank,
		string filePath,
		string content,
		CancellationToken cancellationToken
	)
	{
		// The callback captures the client instance that negotiated resolve support, and the instance never changes. A capability reset
		// or a restart since the capture ends the connection that listed the item, whose server minted the data of the payload.
		if (!client.NegotiatedCapabilities.SupportsCompletionResolve || client.ConnectionGeneration != connectionGeneration)
			return unresolvedItem;

		try
		{
			CompletionItemPayload? resolvedItem = await requestRunner
				.SendAsync<CompletionItemPayload?>(
					method: LspMethodNames.CompletionResolve,
					parameters: itemPayload,
					fallbackValue: null,
					cancellationToken
				)
				.ConfigureAwait(false);

			// A connection that changed while the server computed the answer, or that the request was retried on, never saw the data it was listed by.
			if (resolvedItem is not null && client.ConnectionGeneration == connectionGeneration)
			{
				// The resolved payload's text edits are offset-mapped against the content the completion request
				// captured. If the tracked document has moved on since, those offsets do not describe the current
				// text, so the edit fields are dropped before parsing and only the content fields are adopted, rather
				// than committing text at stale offsets.
				CompletionItemPayload payloadToParse = context.Documents.HoldsContent(filePath, content)
					? resolvedItem
					: resolvedItem with
					{
						TextEdit = null,
						AdditionalTextEdits = null,
					};

				CompletionItem? parsedItem = CompletionResponseParser.ParseItem(payloadToParse, priorityRank, content);

				if (parsedItem is not null)
					return unresolvedItem.WithResolvedContent(parsedItem);
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception exception)
		{
			context.Logger.LogWarning(
				exception,
				"Failed to resolve {DisplayName} completion item '{Label}'; falling back to the unresolved item.",
				context.ProviderDisplayName,
				context.CutServerText(unresolvedItem.Label)
			);
		}

		return unresolvedItem;
	}
}
