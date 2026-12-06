namespace Nickelony.Lsp.Provider;

/// <summary>
/// How much of its own work a language server reports to the host through <see cref="ServerTraceMessage"/>.
/// </summary>
/// <remarks>
/// The enum can grow as the protocol adds another trace level, and an existing value keeps its meaning.
/// </remarks>
public enum ServerTraceMode
{
	/// <summary>The server reports nothing.</summary>
	Off,

	/// <summary>The server reports a message for each request and notification it handles.</summary>
	Messages,

	/// <summary>The server also reports the details of each message.</summary>
	Verbose,
}
