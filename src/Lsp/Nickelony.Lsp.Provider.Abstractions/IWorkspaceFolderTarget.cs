namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Takes the calls by which a host adds a folder to its workspace and removes one at run time.</summary>
/// <remarks>
/// A provider that starts with a set of workspace folders
/// follows the changes the host reports here: its language server is told, and the file watching of each folder starts
/// and stops with it. A host that never calls the members keeps the folders it started with.
/// Members added after 1.0 arrive as default interface members, so a target that the host wrote keeps compiling.
/// </remarks>
public interface IWorkspaceFolderTarget
{
	/// <summary>Adds a workspace folder.</summary>
	/// <param name="folderPath">The absolute path of the folder to add.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel waiting for the change to apply. A change that applied before the token was canceled
	/// reports <see cref="WorkspaceFolderChangeOutcome.Applied"/>, and the language server is told of it.
	/// </param>
	/// <returns>
	/// <see cref="WorkspaceFolderChangeOutcome.Applied"/> when the folder joined the workspace;
	/// <see cref="WorkspaceFolderChangeOutcome.Unchanged"/> when the workspace already held it;
	/// <see cref="WorkspaceFolderChangeOutcome.Unavailable"/> when the provider has no language server, or was disposed
	/// or ended its server after the restart limit; and <see cref="WorkspaceFolderChangeOutcome.Canceled"/> when
	/// <paramref name="cancellationToken"/> was canceled before the change applied.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="folderPath"/> is empty, whitespace-only or relative. The provider checks this first, so the
	/// call throws in every state: also when the provider has no language server, ended its server or was disposed,
	/// and for a token that is canceled already.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="folderPath"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">
	/// <paramref name="folderPath"/> uses a path form that the host cannot normalize. The language-server client of the
	/// provider checks this, so a call that reaches no client answers
	/// <see cref="WorkspaceFolderChangeOutcome.Unavailable"/> without it.
	/// </exception>
	/// <exception cref="PathTooLongException">
	/// <paramref name="folderPath"/> exceeds the path-length limit of the host. The client of the provider checks this,
	/// so a call that reaches no client answers <see cref="WorkspaceFolderChangeOutcome.Unavailable"/> without it.
	/// </exception>
	/// <remarks>
	/// A server that is not running learns the folder when it starts. A running server that does not ask for workspace
	/// folder notifications is not told, as the specification has it, but the provider still watches the folder.
	/// </remarks>
	Task<WorkspaceFolderChangeOutcome> AddWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken = default);

	/// <summary>Removes a workspace folder.</summary>
	/// <param name="folderPath">The absolute path of the folder to remove.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel waiting for the change to apply. A change that applied before the token was canceled
	/// reports <see cref="WorkspaceFolderChangeOutcome.Applied"/>, and the language server is told of it.
	/// </param>
	/// <returns>
	/// <see cref="WorkspaceFolderChangeOutcome.Applied"/> when the folder left the workspace;
	/// <see cref="WorkspaceFolderChangeOutcome.Unchanged"/> when the workspace held no such folder;
	/// <see cref="WorkspaceFolderChangeOutcome.Unavailable"/> when the provider has no language server, or was disposed
	/// or ended its server after the restart limit; and <see cref="WorkspaceFolderChangeOutcome.Canceled"/> when
	/// <paramref name="cancellationToken"/> was canceled before the change applied.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="folderPath"/> is empty, whitespace-only or relative. The provider checks this first, so the
	/// call throws in every state: also when the provider has no language server, ended its server or was disposed,
	/// and for a token that is canceled already.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="folderPath"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">
	/// <paramref name="folderPath"/> uses a path form that the host cannot normalize. The language-server client of the
	/// provider checks this, so a call that reaches no client answers
	/// <see cref="WorkspaceFolderChangeOutcome.Unavailable"/> without it.
	/// </exception>
	/// <exception cref="PathTooLongException">
	/// <paramref name="folderPath"/> exceeds the path-length limit of the host. The client of the provider checks this,
	/// so a call that reaches no client answers <see cref="WorkspaceFolderChangeOutcome.Unavailable"/> without it.
	/// </exception>
	/// <remarks>
	/// Open documents of the folder stay open, because the host owns them; only the watching and the server's folder
	/// list change.
	/// </remarks>
	Task<WorkspaceFolderChangeOutcome> RemoveWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken = default);
}
