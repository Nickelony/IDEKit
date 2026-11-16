namespace Nickelony.Lsp.Provider;

/// <summary>
/// Chooses whether a request may be timed out and sent again, which depends on whether sending it twice is harmless.
/// </summary>
internal enum RequestSendPolicy
{
	/// <summary>The request only reads or computes, so a second send is harmless.</summary>
	/// <remarks>
	/// Each send has the request timeout, which counts toward the restart threshold, and a connection boundary earns
	/// one retry.
	/// </remarks>
	Repeatable,

	/// <summary>The request can change state on the server, so a second send could repeat the change.</summary>
	/// <remarks>
	/// No attempt times out. Only the caller's token and the disposal of the provider cancel it, a connection boundary
	/// ends the request with its fallback, and a wait never counts toward the restart threshold.
	/// </remarks>
	Once,
}
