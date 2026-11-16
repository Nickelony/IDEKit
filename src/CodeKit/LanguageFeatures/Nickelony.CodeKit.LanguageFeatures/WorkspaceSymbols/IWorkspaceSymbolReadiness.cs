namespace Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

/// <summary>
/// Tells whether the source of workspace symbols is still loading what its symbols come from, such as the projects
/// of a workspace.
/// </summary>
/// <remarks>
/// <para>
/// A source that implements this interface next to <see cref="IWorkspaceSymbolProvider"/> answers an empty
/// list while it loads, so a host that finds no symbol waits for the load instead of reporting that none match.
/// A provider without it keeps the single ask.
/// </para>
/// <para>
/// Implementations must be safe to call from any thread.
/// </para>
/// </remarks>
public interface IWorkspaceSymbolReadiness
{
	/// <summary>Whether the source is loading now.</summary>
	bool IsLoading { get; }

	/// <summary>Waits until the source has finished loading.</summary>
	/// <param name="cancellationToken">A token that can cancel the wait.</param>
	/// <returns>
	/// A task that completes at once when the source is not loading, and otherwise when the load ends.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	Task WaitUntilLoadedAsync(CancellationToken cancellationToken = default);
}
