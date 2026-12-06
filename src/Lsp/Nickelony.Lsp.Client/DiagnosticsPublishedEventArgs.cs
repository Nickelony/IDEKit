using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Provides the data for the <see cref="ILanguageServerClient.DiagnosticsPublished"/> event.</summary>
/// <remarks>
/// The payload is immutable, and every subscriber receives the same instance.
/// The coalescing rule is described on <see cref="ILanguageServerClient.DiagnosticsPublished"/>.
/// </remarks>
public sealed class DiagnosticsPublishedEventArgs : EventArgs
{
	/// <param name="parameters">The <c>textDocument/publishDiagnostics</c> notification payload.</param>
	/// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
	public DiagnosticsPublishedEventArgs(PublishDiagnosticsParams parameters)
	{
		ArgumentNullException.ThrowIfNull(parameters);
		Parameters = parameters;
	}

	/// <summary>
	/// The immutable <c>textDocument/publishDiagnostics</c> notification payload.
	/// </summary>
	public PublishDiagnosticsParams Parameters { get; }
}
