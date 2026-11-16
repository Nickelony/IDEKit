namespace Nickelony.Lsp.Provider;

/// <summary>Describes how one request attempt settled under the provider's failure policy.</summary>
internal enum RequestAttemptOutcome
{
	/// <summary>The attempt completed and produced a response.</summary>
	Succeeded,

	/// <summary>A connection boundary was observed on the primary attempt; the runner may retry once.</summary>
	RetryConnection,

	/// <summary>
	/// The attempt settled with the documented fallback value, because the server rejected the request,
	/// answered a payload that could not be processed, or the connection could not carry it.
	/// </summary>
	Fallback,

	/// <summary>
	/// The attempt ran out of its time, which the timeout tracking counted, and settled with the fallback value.
	/// </summary>
	TimedOut,
}

/// <summary>Carries the outcome of one request attempt and, when it succeeded, the response.</summary>
/// <typeparam name="TResponse">The expected response type.</typeparam>
/// <param name="Outcome">The attempt outcome.</param>
/// <param name="Response">
/// The response when <paramref name="Outcome"/> is <see cref="RequestAttemptOutcome.Succeeded"/>.
/// </param>
internal readonly record struct RequestAttemptResult<TResponse>(RequestAttemptOutcome Outcome, TResponse? Response);
