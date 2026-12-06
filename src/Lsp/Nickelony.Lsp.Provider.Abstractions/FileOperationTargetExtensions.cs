using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Performs the whole sequence of a file operation around the host's own work.</summary>
public static class FileOperationTargetExtensions
{
	/// <summary>Asks the server first, applies its edit, runs the operation, and then tells the server.</summary>
	/// <param name="target">The provider to ask and to tell.</param>
	/// <param name="kind">The operation the host performs.</param>
	/// <param name="files">The files or folders the operation affects.</param>
	/// <param name="applyEditAsync">
	/// Applies the edit the server asked for and tells whether it did; the host's own edit path.
	/// </param>
	/// <param name="performAsync">Performs the operation on the file system.</param>
	/// <param name="cancellationToken">A token that can cancel the sequence until the operation has run.</param>
	/// <returns>A task that completes once the server was told, or once the operation failed.</returns>
	/// <exception cref="ArgumentNullException">An argument other than the token is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="files"/> contains a <see langword="null"/> entry,
	/// or <paramref name="kind"/> is <see cref="FileOperationKind.Rename"/> and an entry
	/// has no <see cref="FileOperationDescriptor.NewDocumentUri"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined operation.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the operation has run.
	/// </exception>
	/// <remarks>
	/// <para>
	/// <see cref="IFileOperationTarget.WillRunFileOperationAsync"/> throws the argument exceptions, and the cancellation
	/// of the token while it asks the server, as <see cref="IFileOperationTarget"/> words them, so nothing has run when
	/// they surface. A delegate of the host may throw the cancellation later, before the operation has run, and an
	/// exception of the operation reaches the caller as it is.
	/// </para>
	/// <para>
	/// An edit that the host does not apply does not stop the operation, as an editor proceeds when the user declines
	/// the edit of a rename. An operation that throws sends no notification, because nothing happened that the server
	/// could learn of. An operation that ran is reported whatever the token does after it, because a server
	/// that never hears of a rename keeps the old name.
	/// </para>
	/// <para>
	/// The server is told <paramref name="files"/> as the host described them, so the descriptors name the entries
	/// before the operation.
	/// </para>
	/// </remarks>
	public static async Task RunFileOperationAsync(
		this IFileOperationTarget target,
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		Func<WorkspaceEdit, CancellationToken, Task<bool>> applyEditAsync,
		Func<CancellationToken, Task> performAsync,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(applyEditAsync);
		ArgumentNullException.ThrowIfNull(performAsync);

		WorkspaceEdit? edit = await target.WillRunFileOperationAsync(kind, files, cancellationToken).ConfigureAwait(false);

		if (edit is not null)
			await applyEditAsync(edit, cancellationToken).ConfigureAwait(false);

		await performAsync(cancellationToken).ConfigureAwait(false);
		await target.DidRunFileOperationAsync(kind, files, CancellationToken.None).ConfigureAwait(false);
	}
}
