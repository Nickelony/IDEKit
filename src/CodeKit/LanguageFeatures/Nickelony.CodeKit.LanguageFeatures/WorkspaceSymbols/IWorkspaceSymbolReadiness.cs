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
/// <para>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface IWorkspaceSymbolReadiness
{
	/// <summary>Whether the source is loading now.</summary>
	bool IsLoading { get; }

	/// <summary>Waits until the source has finished loading.</summary>
	/// <param name="cancellationToken">A token that can cancel the wait.</param>
	/// <returns>
	/// A task that completes at once when the source is not loading, and otherwise when the load ends. The task also
	/// completes, without a fault, when the load fails or the source stops, as a lost connection does, so a waiter is
	/// never left waiting for a load that cannot end. An implementation faults the task only for its own error, which
	/// a waiter treats as loaded, as the composite provider does.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	Task WaitUntilLoadedAsync(CancellationToken cancellationToken = default);
}
