using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Tells the server that a document is about to be written and returns the edits it asks to apply first.
/// </summary>
/// <param name="pipeline">The pipeline that synchronizes the document and sends the unit.</param>
/// <param name="context">The options, clock and logger the provider shares.</param>
/// <remarks>
/// <para>
/// The notification and the request travel as one unit through the document pipeline: the pipeline synchronizes
/// the document and checks the capability gate, and the unit sends <c>textDocument/willSave</c> to a server that wants
/// it before it sends <c>textDocument/willSaveWaitUntil</c> to a server that answers it. A retry across a connection
/// boundary sends both again on the new connection.
/// </para>
/// <para>
/// The request is bounded by <see cref="LanguageServerFeatureProviderOptions.WillSaveWaitUntilTimeout"/>
/// on the provider's clock, apart from the ordinary request timeout, because a save waits for the answer.
/// An answer that arrives later is dropped.
/// </para>
/// </remarks>
internal sealed class WillSaveProvider(IDocumentRequestPipeline pipeline, ProviderContext context)
{
	/// <summary>Returns the edit the server asks to apply before the document is written.</summary>
	/// <param name="documentUri">The document that is about to be written.</param>
	/// <param name="documentText">The text that is about to be written.</param>
	/// <param name="kind">Why the host saves.</param>
	/// <param name="cancellationToken">A token that can cancel the wait.</param>
	/// <returns>
	/// The edit, or <see langword="null"/> when the server asked for none, wants no such call, or did not answer
	/// within the timeout.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	internal async Task<WorkspaceEdit?> GetWillSaveEditsAsync(
		DocumentUri documentUri,
		string documentText,
		DocumentSaveReason kind,
		CancellationToken cancellationToken = default
	)
	{
		using var timeout = new CancellationTokenSource(context.Options.WillSaveWaitUntilTimeout, context.TimeProvider);
		using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

		TextDocumentSaveReason reason = DocumentSaveReasonConversion.ToProtocol(kind);

		try
		{
			return await pipeline
				.SendAsync(
					documentUri,
					documentText,

					request: new DocumentRequestDescriptor<IReadOnlyList<TextEditPayload>?, WorkspaceEdit?>(
						buildRequest: (textDocument, _, _) =>
							new ServerRequest<IReadOnlyList<TextEditPayload>?>(
								LspMethodNames.WillSaveWaitUntil,
								(client, token) => SendUnitAsync(client, new WillSaveTextDocumentParams(textDocument, reason), token)
							),

						parseResponse: (response, document) =>
						{
							IReadOnlyList<TextEdit> textEdits = WorkspaceEditParser.ParseTextEdits(response, documentUri, document.Positions);
							return textEdits.Count == 0 ? null : new WorkspaceEdit([new TextDocumentEdit(documentUri, textEdits)]);
						},

						fallbackValue: null,

						supportsRequest: static client =>
							client.NegotiatedCapabilities is { SupportsWillSave: true } or { SupportsWillSaveWaitUntil: true }
					),

					cancellationToken: linked.Token
				)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			context.Logger.LogDebug(
				"The {DisplayName} server did not answer textDocument/willSaveWaitUntil for '{DocumentUri}' within {Timeout}; the document is saved without its edits.",
				context.ProviderDisplayName,
				documentUri,
				context.Options.WillSaveWaitUntilTimeout
			);

			return null;
		}
	}

	private static async Task<IReadOnlyList<TextEditPayload>?> SendUnitAsync(
		ILanguageServerClient client,
		WillSaveTextDocumentParams parameters,
		CancellationToken cancellationToken
	)
	{
		NegotiatedServerCapabilities negotiated = client.NegotiatedCapabilities;

		if (negotiated.SupportsWillSave)
			await client.SendNotificationAsync(LspMethodNames.WillSave, parameters, cancellationToken).ConfigureAwait(false);

		return negotiated.SupportsWillSaveWaitUntil
			? await client.RequestWillSaveWaitUntilAsync(parameters, cancellationToken).ConfigureAwait(false)
			: null;
	}
}
