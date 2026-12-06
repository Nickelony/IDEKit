namespace Nickelony.Lsp.Provider;

/// <summary>
/// Restarts the language server of a provider and changes its trace level, the two lifecycle calls that
/// <see cref="ILanguageServerFeatureProvider"/> does not carry.
/// </summary>
/// <remarks>
/// <para>
/// The provider of one server implements the interface, and so does the composite provider by fanning each call out
/// to its members that do. A host that holds an <see cref="ILanguageServerFeatureProvider"/> tests for the interface to
/// offer a restart command after a persistent <see cref="StartupFailure"/> without recreating the provider.
/// </para>
/// <para>
/// The interface lives in this package, not in <c>Nickelony.Lsp.Provider.Abstractions</c>, because
/// <see cref="ServerTraceMode"/> does. Members added after 1.0 arrive only as default interface members,
/// so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface ILanguageServerLifecycleTarget
{
	/// <summary>
	/// Restarts the language server on request, also when the provider stopped starting it after repeated failures.
	/// </summary>
	/// <param name="cancellationToken">
	/// A token that can end the wait for the restart, though not the restart itself once the session has ended.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the server is ready afterwards; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the call completes.
	/// </exception>
	/// <remarks>
	/// The call ends the running session, clears the restart budget and the count of failed starts, and starts the server
	/// again with the documents the provider tracks. A provider that has no server or was disposed returns
	/// <see langword="false"/>.
	/// </remarks>
	Task<bool> RestartServerAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Changes the trace level of the language server, which reports its trace messages
	/// to <see cref="LanguageServerFeatureProviderHooks.LogTrace"/>.
	/// </summary>
	/// <param name="level">The level the server reports at.</param>
	/// <param name="cancellationToken">A token that can cancel the trace level change.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="level"/> is not a defined <see cref="ServerTraceMode"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the call completes.
	/// </exception>
	/// <remarks>
	/// A server that is not running keeps the level for its next start, and a provider that has no server, or was disposed,
	/// ignores the call.
	/// </remarks>
	Task SetTraceAsync(ServerTraceMode level, CancellationToken cancellationToken = default);
}
