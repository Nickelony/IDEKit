using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Groups the state and owner callbacks shared by every connection collaborator, so each collaborator takes one context
/// instead of the full set.
/// </summary>
/// <param name="State">Provides session lookup and connection-generation fencing.</param>
/// <param name="Logger">The logger used for connection lifecycle and server-message diagnostics.</param>
/// <param name="CanAcceptServerMessagesForGeneration">
/// Reports whether a connection generation still accepts server messages.
/// </param>
/// <param name="TryMarkConnectionUnhealthy">
/// Marks one observed connection generation unhealthy and reports whether it was still current.
/// </param>
/// <param name="RaiseConnectionUnavailable">
/// Raises the client connection-unavailable event for a lost ready connection.
/// </param>
/// <param name="Roots">
/// The workspace roots of the client, which the answers to server requests and the diagnostics read as they stand
/// when the message arrives.
/// </param>
/// <param name="Lifetime">
/// The lifetime of the owning client: its disposed state, its token and its disposal budget.
/// </param>
/// <param name="Hooks">
/// The host delegates that receive the server messages the client does not surface by itself.
/// </param>
/// <param name="ServerOutput">
/// The bounds on the lines, frames and log text that a server can make the client buffer or log.
/// </param>
/// <param name="ApplyWorkspaceEditGate">
/// Admits one <c>workspace/applyEdit</c> request at a time, in arrival order, across every connection of the client.
/// </param>
/// <param name="TimeProvider">
/// The clock of the lifecycle timers: the probe, the shutdown and exit waits, and the hang report.
/// </param>
/// <param name="HonorDynamicRegistration">
/// Whether the RPC target merges the registrations of the capabilities the client honors.
/// </param>
/// <remarks>
/// The hosting client builds one instance in its constructor and passes it to the connection collaborators;
/// a collaborator adds only the pieces unique to it (for example the connection timeouts, the settings factory,
/// or the per-generation RPC target). This is distinct from the public <see cref="LanguageServerConnectRequest"/>,
/// which carries the complete input of one connect call to a transport.
/// </remarks>
internal sealed record ConnectionCollaboratorContext(
	ConnectionState State,
	ILogger Logger,
	Func<long, bool> CanAcceptServerMessagesForGeneration,
	Func<long, bool> TryMarkConnectionUnhealthy,
	Action<long> RaiseConnectionUnavailable,
	WorkspaceRoots Roots,
	ClientLifetime Lifetime,
	LanguageServerClientHooks Hooks,
	LanguageServerOutputOptions ServerOutput,
	SemaphoreSlim ApplyWorkspaceEditGate,
	TimeProvider TimeProvider,
	bool HonorDynamicRegistration = false
);
