using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>
/// Takes the calls by which a host tells a language server about the files it creates, renames and deletes.
/// </summary>
/// <remarks>
/// <para>
/// A host asks before the operation and reports after it: <see cref="WillRunFileOperationAsync"/> returns the edit
/// a server wants applied first, such as the imports
/// a rename rewrites, and <see cref="DidRunFileOperationAsync"/> tells the server the operation happened.
/// <see cref="FileOperationTargetExtensions.RunFileOperationAsync"/> performs the whole sequence around the host's
/// own operation.
/// </para>
/// <para>
/// A server states, by glob, the files it wants to hear about, so a file that its filters leave
/// out sends nothing. A provider with no running server sends nothing either, because the server learns of the files
/// when it starts.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a target that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IFileOperationTarget
{
	/// <summary>Asks the server which edit to apply before a file operation runs.</summary>
	/// <param name="kind">The operation the host is about to perform.</param>
	/// <param name="files">The files or folders the operation affects.</param>
	/// <param name="cancellationToken">A token that can cancel the wait for the server.</param>
	/// <returns>
	/// The edit to apply first, or <see langword="null"/> when the server asked for none, its filters select no file
	/// of the operation, or no server is running.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="files"/> contains a <see langword="null"/> entry,
	/// or <paramref name="kind"/> is <see cref="FileOperationKind.Rename"/> and an entry
	/// has no <see cref="FileOperationDescriptor.NewDocumentUri"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined operation.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the call completes.
	/// </exception>
	Task<WorkspaceEdit?> WillRunFileOperationAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken = default
	);

	/// <summary>Tells the server that a file operation ran.</summary>
	/// <param name="kind">The operation the host performed.</param>
	/// <param name="files">The files or folders the operation affected.</param>
	/// <param name="cancellationToken">A token that can cancel waiting for local dispatch.</param>
	/// <returns>A task that completes once the notification went out or was skipped.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="files"/> contains a <see langword="null"/> entry,
	/// or <paramref name="kind"/> is <see cref="FileOperationKind.Rename"/> and an entry
	/// has no <see cref="FileOperationDescriptor.NewDocumentUri"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined operation.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the notification is dispatched.
	/// </exception>
	/// <remarks>
	/// A connection that fails while the notification goes out is marked unavailable and the call still completes,
	/// because the operation already happened and the restart of the server scans the files again.
	/// </remarks>
	Task DidRunFileOperationAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken = default
	);
}
