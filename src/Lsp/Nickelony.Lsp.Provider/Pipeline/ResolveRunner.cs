namespace Nickelony.Lsp.Provider;

/// <summary>Sends the request of a resolve operation and adopts its answer only while the connection that listed the item is still active.</summary>
/// <remarks>
/// Every outcome other than an adopted answer returns the unresolved item: a request the server answers with nothing, a connection that changed
/// while the server computed the answer, an answer the caller does not adopt, and any failure except the caller's cancellation, which is logged.
/// </remarks>
internal static class ResolveRunner
{
	/// <summary>Sends one resolve request and returns the adopted item, or the unresolved item.</summary>
	/// <typeparam name="TPayload">The payload the server answers with.</typeparam>
	/// <typeparam name="TItem">The item the resolve completes.</typeparam>
	/// <param name="requestRunner">The runner that sends the request.</param>
	/// <param name="method">The resolve method.</param>
	/// <param name="parameters">The payload the server listed, which the request sends back.</param>
	/// <param name="unresolvedItem">The item to return when the answer is not adopted.</param>
	/// <param name="isListingConnectionActive">Reports whether the connection that listed the item is still active.</param>
	/// <param name="adopt">Turns the answer into the resolved item, or returns <see langword="null"/> to keep the unresolved one.</param>
	/// <param name="logFailure">Logs a failure of the request or of <paramref name="adopt"/>.</param>
	/// <param name="cancellationToken">A token that can cancel the resolve request.</param>
	/// <param name="logConnectionChanged">
	/// Logs that the answer is dropped because the connection changed, or <see langword="null"/> to log nothing.
	/// </param>
	/// <returns>The resolved item, or <paramref name="unresolvedItem"/>.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	internal static async Task<TItem> RunAsync<TPayload, TItem>(
		RequestRunner requestRunner,
		string method,
		object parameters,
		TItem unresolvedItem,
		Func<bool> isListingConnectionActive,
		Func<TPayload, TItem?> adopt,
		Action<Exception> logFailure,
		CancellationToken cancellationToken,
		Action? logConnectionChanged = null
	)
		where TPayload : class
		where TItem : class
	{
		try
		{
			(bool succeeded, TPayload? resolved) = await requestRunner
				.SendOutcomeAsync<TPayload?>(method, parameters, cancellationToken)
				.ConfigureAwait(false);

			if (!succeeded || resolved is null)
				return unresolvedItem;

			// A connection that changed while the server computed the answer, or that the request was retried on, never saw the data the item was listed by.
			if (!isListingConnectionActive())
			{
				logConnectionChanged?.Invoke();
				return unresolvedItem;
			}

			return adopt(resolved) ?? unresolvedItem;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception exception)
		{
			logFailure(exception);
			return unresolvedItem;
		}
	}
}
