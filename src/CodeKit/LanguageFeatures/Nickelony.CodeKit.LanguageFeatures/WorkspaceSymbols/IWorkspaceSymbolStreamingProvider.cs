namespace Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

/// <summary>Provides workspace symbols that a host can list while the source is still answering.</summary>
/// <remarks>
/// <para>
/// A source that streams its symbols, as a language
/// server does that sends partial results, implements this interface next to <see cref="IWorkspaceSymbolProvider"/>,
/// which keeps answering the whole list at once. A host that lists symbols as they arrive asks through
/// <see cref="StreamWorkspaceSymbolsAsync(WorkspaceSymbolRequest, IProgress{IReadOnlyList{WorkspaceSymbol}}, CancellationToken)"/>,
/// and a host that waits for the whole list keeps asking through the other method.
/// </para>
/// <para>
/// Implementations must be safe to call from any thread.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IWorkspaceSymbolStreamingProvider : IWorkspaceSymbolProvider
{
	/// <summary>
	/// Returns the workspace symbols for the supplied request and reports each batch of them as it arrives.
	/// </summary>
	/// <param name="request">The query to match symbols against.</param>
	/// <param name="progress">
	/// Receives each batch of symbols that arrived, in arrival order, from any thread and before the call returns.
	/// A batch holds symbols that no earlier batch held, and the call returns every symbol that was reported.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The matching symbols in provider order, or an empty list when none apply; never <see langword="null"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or <paramref name="progress"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A source that cannot stream the answer to this request reports nothing and returns the whole list.
	/// The call observes the supplied cancellation token, and a report after the token was canceled is allowed.
	/// </remarks>
	Task<IReadOnlyList<WorkspaceSymbol>> StreamWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		IProgress<IReadOnlyList<WorkspaceSymbol>> progress,
		CancellationToken cancellationToken
	);
}
