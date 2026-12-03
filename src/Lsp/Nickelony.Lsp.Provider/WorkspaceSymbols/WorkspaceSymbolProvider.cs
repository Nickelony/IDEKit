using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers workspace-symbol requests with the language server's <c>workspace/symbol</c> response,
/// and resolves the range of a listed symbol through <c>workspaceSymbol/resolve</c>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A search starts a stopped server, as a request for a document does, and answers once the server has initialized.
/// The start does not take the token of the search, because the next keystroke cancels that token and a server
/// that needs seconds to start would never finish; the searches that arrive meanwhile share the one start.
/// </description>
/// </item>
/// <item>
/// <description>
/// The wait is bounded by the request timeout, and a search that ends on the bound answers an empty list
/// while the start goes on.
/// </description>
/// </item>
/// <item>
/// <description>
/// A search that reports its batches sends a partial-result token, so a server that streams answers the symbols
/// in <c>$/progress</c> notifications and the request with an empty list, while a search that does not report
/// sends no token, so the server answers the whole list in its response.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class WorkspaceSymbolProvider(ProviderContext context, RequestRunner requestRunner, ProviderLifecycleCoordinator lifecycle)
	: IWorkspaceSymbolStreamingProvider,
		IWorkspaceSymbolResolver
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return SearchAsync(request, progress: null, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkspaceSymbol>> StreamWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		IProgress<IReadOnlyList<WorkspaceSymbol>> progress,
		CancellationToken cancellationToken
	)
	{
		return SearchAsync(request, progress, cancellationToken);
	}

	private async Task<IReadOnlyList<WorkspaceSymbol>> SearchAsync(
		WorkspaceSymbolRequest request,
		IProgress<IReadOnlyList<WorkspaceSymbol>>? progress,
		CancellationToken cancellationToken
	)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (context.Client is not { } client)
		{
			lifecycle.ReportClientUnavailableFailure();
			return [];
		}

		if (!await EnsureStartedAsync(cancellationToken).ConfigureAwait(false) || !client.NegotiatedCapabilities.SupportsWorkspaceSymbols)
			return [];

		// The generation that is active when the request goes out minted the data of the answer, even if the request is retried on a newer one.
		long connectionGeneration = client.ConnectionGeneration;

		using var streamed = new StreamedSymbolSet(progress);
		string? token = streamed.Subscribe(client, handler: partial => streamed.Add(Parse(partial, connectionGeneration)));

		(bool succeeded, WorkspaceSymbolResponse? response) = await requestRunner
			.SendOutcomeAsync(
				ServerRequest.Create(
					LspMethodNames.WorkspaceSymbol,
					new WorkspaceSymbolParams(request.Query) { PartialResultToken = token },
					LanguageServerClientExtensions.RequestWorkspaceSymbolAsync
				),

				cancellationToken
			)
			.ConfigureAwait(false);

		IReadOnlyList<WorkspaceSymbol> answered = succeeded ? Parse(response, connectionGeneration) : [];

		return streamed.Complete(answered);
	}

	private IReadOnlyList<WorkspaceSymbol> Parse(WorkspaceSymbolResponse? response, long connectionGeneration)
	{
		return WorkspaceSymbolResponseParser.Parse(
			response,
			owner: this,
			connectionGeneration,
			logger: context.Logger,
			authority: context.Options.FileUriAuthority,
			maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters,
			positions: context.PositionMapper.Begin()
		);
	}

	/// <inheritdoc/>
	public async Task<WorkspaceSymbol> ResolveAsync(WorkspaceSymbol symbol, CancellationToken cancellationToken = default)
	{
		// The data of a symbol means something to the server that listed it, on the connection that listed it, and to no other.
		if (
			symbol.Location.Range is not null
			|| symbol.Data is not WorkspaceSymbolOffer offer
			|| !ReferenceEquals(offer.Owner, this)
			|| context.Client is not { } client
			|| !client.NegotiatedCapabilities.SupportsWorkspaceSymbolResolve
			|| offer.ConnectionGeneration != client.ConnectionGeneration
		)
		{
			return symbol;
		}

		return await ResolveRunner
			.RunAsync<WorkspaceSymbolPayload, WorkspaceSymbol>(
				requestRunner,

				request: ServerRequest.Create(
					LspMethodNames.WorkspaceSymbolResolve,
					offer.Payload,
					LanguageServerClientExtensions.ResolveWorkspaceSymbolAsync
				),

				unresolvedItem: symbol,
				isListingConnectionActive: () => offer.ConnectionGeneration == client.ConnectionGeneration,

				adopt: resolved =>
					// An answer without a range gains the host nothing, so the symbol the user chose stays as it was.
					WorkspaceSymbolResponseParser.ParseResolved(
						resolved,
						offer,
						logger: context.Logger,
						authority: context.Options.FileUriAuthority,
						maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters,
						positions: context.PositionMapper.Begin()
					)
						is { Location.Range: not null } resolvedSymbol
						? resolvedSymbol
						: null,

				logFailure: exception =>
					context.Logger.LogWarning(
						exception,
						"Failed to resolve {DisplayName} workspace symbol '{Name}'; falling back to the unresolved symbol.",
						context.ProviderDisplayName,
						context.CutServerText(symbol.Name)
					),

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private async Task<bool> EnsureStartedAsync(CancellationToken cancellationToken)
	{
		Task<bool> start = lifecycle.TryEnsureStartedForOperationAsync(CancellationToken.None);

		try
		{
			return await start.WaitAsync(context.Options.RequestTimeout, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception)
			when (exception is TimeoutException || (exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
		{
			// The start goes on without this search, and its failure is logged instead of surfacing as an unobserved task exception.
			context.ObserveBackgroundTask(start, "workspace symbol search startup");

			if (exception is not TimeoutException)
				throw;

			context.Logger.LogDebug(
				"The {DisplayName} server did not initialize within {Timeout} for a workspace symbol search; answering an empty list.",
				context.ProviderDisplayName,
				context.Options.RequestTimeout
			);

			return false;
		}
	}
}
