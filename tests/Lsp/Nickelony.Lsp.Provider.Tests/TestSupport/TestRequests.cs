namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Creates the requests that a runner test sends to a fake client.</summary>
internal static class TestRequests
{
	/// <summary>
	/// Creates a request that sends <paramref name="parameters"/> under <paramref name="method"/> through the untyped
	/// send of the client.
	/// </summary>
	/// <typeparam name="TResponse">The response the request returns.</typeparam>
	/// <param name="method">The LSP method name, which is also the label of the request.</param>
	/// <param name="parameters">The request parameters.</param>
	/// <returns>The request.</returns>
	internal static ServerRequest<TResponse> Untyped<TResponse>(string method, object parameters)
	{
		return new ServerRequest<TResponse>(
			method,
			(client, cancellationToken) => client.SendRequestAsync<TResponse>(method, parameters, cancellationToken)
		);
	}
}
