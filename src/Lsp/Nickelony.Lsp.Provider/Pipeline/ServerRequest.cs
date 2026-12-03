namespace Nickelony.Lsp.Provider;

/// <summary>
/// One request to the language server: the call through the typed request methods of the client and the label its log
/// lines use.
/// </summary>
/// <typeparam name="TResponse">The response the call returns.</typeparam>
/// <param name="Label">
/// The name the log lines of the runner give the request, which is the LSP method of the call.
/// </param>
/// <param name="SendAsync">
/// Sends the request through a client under a token that carries the timeout and the cancellation of the runner.
/// </param>
internal sealed record ServerRequest<TResponse>(string Label, Func<ILanguageServerClient, CancellationToken, Task<TResponse>> SendAsync);

/// <summary>
/// Creates a <see cref="ServerRequest{TResponse}"/> from the typed request method of the client that sends it.
/// </summary>
internal static class ServerRequest
{
	/// <summary>Creates the request that calls <paramref name="sendAsync"/> with <paramref name="parameters"/>.</summary>
	/// <typeparam name="TParameters">The parameters the typed request method takes.</typeparam>
	/// <typeparam name="TResponse">The response the typed request method returns.</typeparam>
	/// <param name="label">The LSP method of the call, which the log lines of the runner use.</param>
	/// <param name="parameters">The parameters of the request.</param>
	/// <param name="sendAsync">The typed request method of <see cref="LanguageServerClientExtensions"/>.</param>
	/// <returns>The request.</returns>
	internal static ServerRequest<TResponse> Create<TParameters, TResponse>(
		string label,
		TParameters parameters,
		Func<ILanguageServerClient, TParameters, CancellationToken, Task<TResponse>> sendAsync
	)
	{
		return new ServerRequest<TResponse>(label, (client, cancellationToken) => sendAsync(client, parameters, cancellationToken));
	}
}
