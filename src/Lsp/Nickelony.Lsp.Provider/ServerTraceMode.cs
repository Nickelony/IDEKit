namespace Nickelony.Lsp.Provider;

/// <summary>
/// How much of its own work a language server reports to the host through <see cref="ServerTraceMessage"/>.
/// </summary>
public enum ServerTraceMode
{
	/// <summary>The server reports nothing.</summary>
	Off,

	/// <summary>The server reports a message for each request and notification it handles.</summary>
	Messages,

	/// <summary>The server also reports the details of each message.</summary>
	Verbose,
}
