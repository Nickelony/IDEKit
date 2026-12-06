namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// The clipboard of the operating system as far as files go, so a tree cuts, copies and pastes files with the file
/// manager and with other applications.
/// </summary>
/// <remarks>
/// <para>
/// A window package supplies the implementation for its toolkit. Any thread may call the members, because a paste ends
/// on a pool thread when it empties the clipboard; the implementation brings the work to the thread of its toolkit.
/// Each member may throw <see cref="IOException"/> when another application holds the clipboard.
/// </para>
/// <para>
/// A token that is canceled before the call ends it with an <see cref="OperationCanceledException"/> before any work is
/// dispatched; a read or a write that the toolkit already dispatched is not interrupted.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface IFileClipboard
{
	/// <summary>Replaces the content of the clipboard with files.</summary>
	/// <param name="snapshot">The files, and whether a paste moves them.</param>
	/// <param name="cancellationToken">A token that can cancel the write before it is dispatched.</param>
	Task SetAsync(FileClipboardSnapshot snapshot, CancellationToken cancellationToken);

	/// <summary>Reads the files on the clipboard.</summary>
	/// <param name="cancellationToken">A token that can cancel the read before it is dispatched.</param>
	/// <returns>The files, or <see langword="null"/> when the clipboard holds none.</returns>
	Task<FileClipboardSnapshot?> GetAsync(CancellationToken cancellationToken);

	/// <summary>Empties the clipboard, as a paste of cut files does once they moved.</summary>
	/// <param name="cancellationToken">A token that can cancel the call before it is dispatched.</param>
	Task ClearAsync(CancellationToken cancellationToken);
}
