using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Answers rename requests with the language server's <c>textDocument/rename</c> response.</summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">
/// The provider context: its options decide whether two edited URIs are one document, its logger records a workspace
/// edit the parser dropped, and its tracked documents map the version the server states to the host's version
/// of that text.
/// </param>
internal sealed class RenameProvider(IDocumentRequestPipeline pipeline, ProviderContext context) : IRenameProvider
{
	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// A server that advertises <c>prepareProvider</c> answers the question:
	/// a range is <see cref="RenamePreparationOutcome.Renameable"/>.
	/// </para>
	/// <para>
	/// A <see langword="null"/> or unusable answer is <see cref="RenamePreparationOutcome.NotRenameable"/>.
	/// </para>
	/// <para>
	/// A rejection is <see cref="RenamePreparationOutcome.NotRenameable"/> too, and the result carries the message
	/// of the server.
	/// </para>
	/// <para>
	/// A rejection that drops the request and a request that gets no answer
	/// are <see cref="RenamePreparationOutcome.Failed"/>.
	/// </para>
	/// <para>
	/// A server that supports rename without <c>prepareProvider</c> cannot be asked, so the preparation
	/// is the identifier at the offset.
	/// </para>
	/// <para>
	/// A server without rename and a document of an unserved scheme
	/// are <see cref="RenamePreparationOutcome.Unsupported"/>.
	/// </para>
	/// <para>
	/// A server that lacks the request is <see cref="RenamePreparationOutcome.Unsupported"/> too.
	/// </para>
	/// </remarks>
	public async Task<RenamePreparationResult> PrepareRenameAsync(RenamePreparationRequest request, CancellationToken cancellationToken = default)
	{
		if (!context.ServesScheme(request.DocumentUri))
			return RenamePreparationResult.Unsupported();

		// The pipeline reads a rejection as a request without an answer, so the send keeps the message of the server for the result.
		LanguageServerResponseErrorException? rejection = null;

		try
		{
			RenamePreparationResult result = await pipeline
				.SendAsync(
					documentUri: request.DocumentUri,
					documentText: request.DocumentText,

					request: new DocumentRequestDescriptor<PrepareRenameResponse?, RenamePreparationResult>(
						buildRequest: (textDocument, position, _) =>
							ServerRequest.Create(
								LspMethodNames.PrepareRename,
								new TextDocumentPositionParams(textDocument, position),

								(client, parameters, token) =>
									SendPrepareRenameAsync(client, parameters, reject: rejected => rejection = rejected, cancellationToken: token)
							),

						parseResponse: (response, document) => ParsePreparation(response, request, document),
						fallbackValue: RenamePreparationResult.Failed(),
						supportsRequest: static client => client.NegotiatedCapabilities.SupportsPrepareRename,
						offset: request.SymbolOffset,

						getUnsupportedValue: client =>
							client.NegotiatedCapabilities.SupportsRename ? PrepareWordAt(request) : RenamePreparationResult.Unsupported()
					),

					cancellationToken
				)
				.ConfigureAwait(false);

			return result.Outcome == RenamePreparationOutcome.Failed && rejection is not null ? ClassifyRejection(rejection) : result;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return RenamePreparationResult.Canceled();
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// An edit is <see cref="RenameOutcome.Edited"/>, and an answer of <see langword="null"/>, one without an edit
	/// and one that holds no usable edit are <see cref="RenameOutcome.NothingToChange"/>.
	/// </para>
	/// <para>
	/// A blank name is <see cref="RenameOutcome.Rejected"/> without a message, and so is a rejection of the server, which
	/// carries the message of the server.
	/// </para>
	/// <para>
	/// An edit with file operations is <see cref="RenameOutcome.FileOperationsWithheld"/> unless
	/// <see cref="LanguageServerFeatureProviderOptions.ApplyResourceOperations"/> is set.
	/// </para>
	/// <para>
	/// A rejection that drops the request and a request that gets no answer
	/// are <see cref="RenameOutcome.Failed"/>.
	/// </para>
	/// <para>
	/// A server without rename, a server that lacks the request and a document of an unserved scheme
	/// are <see cref="RenameOutcome.Unsupported"/>.
	/// </para>
	/// </remarks>
	public async Task<RenameResult> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(request.NewName))
			return RenameResult.Rejected();

		if (!context.ServesScheme(request.DocumentUri))
			return RenameResult.Unsupported();

		// The pipeline reads a rejection as a request without an answer, so the send keeps the message of the server for the result.
		LanguageServerResponseErrorException? rejection = null;

		try
		{
			RenameResult result = await pipeline
				.SendAsync(
					documentUri: request.DocumentUri,
					documentText: request.DocumentText,

					request: new DocumentRequestDescriptor<WorkspaceEditPayload?, RenameResult>(
						buildRequest: (textDocument, position, _) =>
							ServerRequest.Create(
								LspMethodNames.Rename,
								new RenameParams(textDocument, position, request.NewName),

								(client, parameters, token) =>
									SendRenameAsync(client, parameters, reject: rejected => rejection = rejected, cancellationToken: token)
							),

						parseResponse: (response, _) => ParseEdit(response, request),
						fallbackValue: RenameResult.Failed(),
						supportsRequest: static client => client.NegotiatedCapabilities.SupportsRename,
						offset: request.SymbolOffset,
						getUnsupportedValue: static _ => RenameResult.Unsupported()
					),

					cancellationToken
				)
				.ConfigureAwait(false);

			return result.Outcome == RenameOutcome.Failed && rejection is not null ? ClassifyRenameRejection(rejection) : result;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return RenameResult.Canceled();
		}
	}

	private RenameResult ParseEdit(WorkspaceEditPayload? response, RenameRequest request)
	{
		WorkspaceEdit? edit = RequestedDocumentUriReplacer.Replace(
			edit: WorkspaceEditParser.Parse(
				response,
				identityPolicy: context.Options.IdentityPolicy,
				logger: context.Logger,
				hostVersionOf: context.Documents.GetHostVersion,
				isTracked: context.Documents.IsTracked,
				authority: context.Options.FileUriAuthority,
				maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters,
				positions: context.PositionMapper,
				allowsResourceOperations: context.Options.ApplyResourceOperations
			),

			requestDocumentUri: request.DocumentUri,
			comparer: context.Options.IdentityPolicy.Comparer
		);

		if (edit is not null)
			return RenameResult.Edited(edit);

		// The parser fails closed on a file operation that the host did not ask for, and the host acts on that differently from an answer without edits.
		bool hasFileOperation = response?.DocumentChanges?.Any(static step => step.IsResourceOperation) == true;

		return hasFileOperation && !context.Options.ApplyResourceOperations ? RenameResult.FileOperationsWithheld() : RenameResult.NothingToChange();
	}

	// A null result of the request is its answer that nothing can be renamed there, which the pipeline would read as no answer at all, so an
	// empty response stands for it.
	private static async Task<PrepareRenameResponse?> SendPrepareRenameAsync(
		ILanguageServerClient client,
		TextDocumentPositionParams parameters,
		Action<LanguageServerResponseErrorException> reject,
		CancellationToken cancellationToken
	)
	{
		try
		{
			return await client.RequestPrepareRenameAsync(parameters, cancellationToken).ConfigureAwait(false) ?? new PrepareRenameResponse();
		}
		catch (LanguageServerResponseErrorException exception)
		{
			reject(exception);
			throw;
		}
	}

	// A null result of the request is the answer of a server that renames nothing, which the pipeline would read as no answer at all, so an
	// empty edit stands for it.
	private static async Task<WorkspaceEditPayload?> SendRenameAsync(
		ILanguageServerClient client,
		RenameParams parameters,
		Action<LanguageServerResponseErrorException> reject,
		CancellationToken cancellationToken
	)
	{
		try
		{
			return await client.RequestRenameAsync(parameters, cancellationToken).ConfigureAwait(false) ?? new WorkspaceEditPayload();
		}
		catch (LanguageServerResponseErrorException exception)
		{
			reject(exception);
			throw;
		}
	}

	private static RenameResult ClassifyRenameRejection(LanguageServerResponseErrorException rejection)
	{
		return rejection.ErrorCode switch
		{
			RequestAttemptRunner.MethodNotFoundErrorCode => RenameResult.Unsupported(),
			RequestAttemptRunner.ContentModifiedErrorCode or RequestAttemptRunner.RequestCancelledErrorCode => RenameResult.Failed(),
			_ => RenameResult.Rejected(rejection.Message),
		};
	}

	private static RenamePreparationResult ClassifyRejection(LanguageServerResponseErrorException rejection)
	{
		return rejection.ErrorCode switch
		{
			RequestAttemptRunner.MethodNotFoundErrorCode => RenamePreparationResult.Unsupported(),
			RequestAttemptRunner.ContentModifiedErrorCode or RequestAttemptRunner.RequestCancelledErrorCode => RenamePreparationResult.Failed(),
			_ => RenamePreparationResult.NotRenameable(rejection.Message),
		};
	}

	private static RenamePreparationResult PrepareWordAt(RenamePreparationRequest request)
	{
		return RenamePreparation.FromWordAt(request.DocumentText, request.SymbolOffset) is { } word
			? RenamePreparationResult.Renameable(word)
			: RenamePreparationResult.NotRenameable();
	}

	private static RenamePreparationResult ParsePreparation(
		PrepareRenameResponse? response,
		RenamePreparationRequest request,
		RequestedDocument document
	)
	{
		if (response is null)
			return RenamePreparationResult.NotRenameable();

		if (response.DefaultBehavior)
			return PrepareWordAt(request);

		if (
			!ProtocolRangeConversion.TryGetTextPositionRange(response.Range, out TextPositionRange range)
			|| !document.LineMap.TryGetOffsetRange(range, out TextRange offsetRange)
		)
		{
			return RenamePreparationResult.NotRenameable();
		}

		// The offsets above index the text the server holds, and the host counts its lines by its own rule, so the range is converted.
		TextPositionRange hostRange = document.Positions.Begin().ToHost(document.DocumentUri, range);

		return RenamePreparationResult.Renameable(
			new RenamePreparation(hostRange, response.Placeholder ?? request.DocumentText.Substring(offsetRange.Offset, offsetRange.Length))
		);
	}
}
