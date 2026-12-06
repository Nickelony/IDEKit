namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>
/// Lists the stable failure codes that a language-server provider reports through its failure events.
/// </summary>
/// <remarks>
/// <see cref="StartupFailure.Code"/> and <see cref="WorkspaceFileWatchFailure.Code"/> carry one of these values.
/// A host branches on the code, not on the wording of the message, which a language package may change.
/// The set is open: the library raises only the codes listed here, a later release may add one, so a host that
/// branches keeps a default branch, and a failure that a host builds itself may carry a code of its own. No member
/// validates a code against the list.
/// </remarks>
public static class ProviderFailureCodes
{
	/// <summary>A start attempt failed, whether the process did not start or the handshake did not complete.</summary>
	/// <remarks>
	/// <see cref="StartupFailure.IsPersistent"/> tells whether the provider stopped retrying.
	/// </remarks>
	public const string StartFailed = "StartFailed";

	/// <summary>The server started and died more often than the provider allows within its restart window.</summary>
	/// <remarks>
	/// The failure is persistent: the provider starts no more until the host restarts the server on request
	/// or recreates the provider.
	/// </remarks>
	public const string RestartLimitReached = "RestartLimitReached";

	/// <summary>The provider has no language-server client, so it can never start the server.</summary>
	public const string ClientUnavailable = "ClientUnavailable";

	/// <summary>The workspace file watcher could not be started.</summary>
	public const string FileWatchStartFailed = "FileWatchStartFailed";

	/// <summary>The workspace file watcher failed and the automatic restart did not recover it.</summary>
	public const string FileWatchRecoveryFailed = "FileWatchRecoveryFailed";

	/// <summary>A workspace root folder does not exist, so nothing can be watched there until it reappears.</summary>
	/// <remarks>
	/// The provider reports it once per root and starts the watcher again by itself when the folder reappears.
	/// </remarks>
	public const string FileWatchRootUnavailable = "FileWatchRootUnavailable";

	/// <summary>The workspace changes missed while a watcher recovered could not be forwarded to the server.</summary>
	/// <remarks>
	/// The provider forwards them again with the next recovery or rescan of the root.
	/// </remarks>
	public const string FileWatchReconciliationFailed = "FileWatchReconciliationFailed";
}
