namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Describes how a call that adds or removes a workspace folder ended.</summary>
/// <remarks>
/// The set can grow, so a host that switches over it keeps a default branch.
/// </remarks>
public enum WorkspaceFolderChangeOutcome
{
	/// <summary>No outcome was recorded; a provider never returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// The folder joined the workspace, or left it, and the language server is told when it asked for the notification.
	/// </summary>
	Applied = 1,

	/// <summary>
	/// The workspace already held the folder to add, or held no such folder to remove, so nothing changed.
	/// </summary>
	Unchanged = 2,

	/// <summary>
	/// The provider has no language server, was disposed, or ended its server after the restart limit, so nothing changed.
	/// </summary>
	Unavailable = 3,

	/// <summary>The caller canceled the wait before the change applied, so nothing changed.</summary>
	Canceled = 4,
}
