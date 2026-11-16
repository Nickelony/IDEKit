namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Takes the calls by which a host adds a folder to its workspace and removes one at run time.</summary>
/// <remarks>
/// A provider that starts with a set of workspace folders
/// follows the changes the host reports here: its language server is told, and the file watching of each folder starts
/// and stops with it. A host that never calls the members keeps the folders it started with.
/// </remarks>
public interface IWorkspaceFolderTarget
{
	/// <summary>Adds a workspace folder.</summary>
	/// <param name="directoryPath">The absolute path of the directory to add.</param>
	/// <param name="cancellationToken">A token that can cancel waiting for the change to apply.</param>
	/// <returns>
	/// <see langword="true"/> when the folder joined the workspace; <see langword="false"/> when the workspace
	/// already held it, the provider has no language server, or the provider was disposed or ended its server
	/// after the restart limit.
	/// </returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the change applies.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="directoryPath"/> is empty, whitespace-only or relative.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="directoryPath"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A server that is not running learns the folder when it starts. A running server that does not ask for workspace
	/// folder notifications is not told, as the specification has it, but the provider still watches the folder.
	/// </remarks>
	Task<bool> AddWorkspaceFolderAsync(string directoryPath, CancellationToken cancellationToken = default);

	/// <summary>Removes a workspace folder.</summary>
	/// <param name="directoryPath">The absolute path of the directory to remove.</param>
	/// <param name="cancellationToken">A token that can cancel waiting for the change to apply.</param>
	/// <returns>
	/// <see langword="true"/> when the folder left the workspace; <see langword="false"/> when the workspace
	/// held no such folder, the provider has no language server, or the provider was disposed or ended its server
	/// after the restart limit.
	/// </returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the change applies.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="directoryPath"/> is empty, whitespace-only or relative.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="directoryPath"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Open documents of the folder stay open, because the host owns them; only the watching and the server's folder
	/// list change.
	/// </remarks>
	Task<bool> RemoveWorkspaceFolderAsync(string directoryPath, CancellationToken cancellationToken = default);
}
