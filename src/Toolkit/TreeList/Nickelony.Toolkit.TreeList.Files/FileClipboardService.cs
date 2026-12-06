namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// Cuts, copies and pastes the files of a tree through the operating system clipboard,
/// and pastes through the same service call as a drop.
/// </summary>
/// <remarks>
/// <para>
/// A cut puts the paths on the clipboard marked to move, and a paste of cut files moves them and empties
/// the clipboard once they moved. The clipboard is shared with the file manager and other applications,
/// so files copied there paste into the tree as a copy, and files cut there paste as a move. A paste settles
/// name conflicts through the conflict resolver of the service, once for the whole paste, and does not ask the move
/// question of <see cref="FileTreePolicy.ConfirmMoveAsync"/>, because the user already chose the move.
/// </para>
/// </remarks>
public sealed class FileClipboardService
{
	private readonly FileOperationService _service;
	private readonly FileTreeSource _source;
	private readonly IFileClipboard _clipboard;

	// A system with no cut flag, such as macOS, hands a cut back as a copy, so the service remembers what it cut itself.
	private HashSet<string>? _cutPaths;

	/// <summary>Creates a service that cuts, copies and pastes the files of the tree through the clipboard.</summary>
	/// <param name="service">The service that carries out a paste.</param>
	/// <param name="source">
	/// The source of the tree, which names the folder that receives a paste when no item is current.
	/// </param>
	/// <param name="clipboard">The clipboard of the operating system.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="service"/>, <paramref name="source"/> or <paramref name="clipboard"/> is <see langword="null"/>.
	/// </exception>
	public FileClipboardService(FileOperationService service, FileTreeSource source, IFileClipboard clipboard)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(clipboard);

		_service = service;
		_source = source;
		_clipboard = clipboard;
	}

	/// <summary>Puts files on the clipboard to be copied.</summary>
	/// <param name="paths">The files and folders.</param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
	public Task CopyAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(paths);

		_cutPaths = null;
		return paths.Count == 0 ? Task.CompletedTask : _clipboard.SetAsync(new FileClipboardSnapshot([.. paths], IsCut: false), cancellationToken);
	}

	/// <summary>Puts files on the clipboard to be moved by a paste.</summary>
	/// <param name="paths">
	/// The files and folders; the root folder of the tree stays out, because it cannot move.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
	public Task CutAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(paths);

		string[] movable = [.. paths.Where(path => !_source.KeyComparer.Equals(path, _source.RootFolderPath))];

		_cutPaths = movable.Length == 0 ? null : new HashSet<string>(movable.Select(LocalPath.Normalize), _source.KeyComparer);
		return movable.Length == 0 ? Task.CompletedTask : _clipboard.SetAsync(new FileClipboardSnapshot(movable, IsCut: true), cancellationToken);
	}

	/// <summary>Brings the files of the clipboard into the folder of an item, as a drop on it does.</summary>
	/// <param name="targetPath">
	/// The path of the current item: a folder receives the files, a file passes them to its folder,
	/// and <see langword="null"/> means the root folder.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <returns>How the operation ended, or <see langword="null"/> when the clipboard holds no files.</returns>
	/// <exception cref="IOException">
	/// <see cref="IFileClipboard.GetAsync"/> found the clipboard held by another application; nothing moved then.
	/// </exception>
	/// <remarks>
	/// Once a cut moved its files, the service empties the clipboard even when <paramref name="cancellationToken"/> is
	/// canceled or the clipboard is held, and returns the result of the move either way. A cut that stays on the
	/// clipboard pastes as missing files, which the result reports.
	/// </remarks>
	public async Task<FileOperationResult?> PasteAsync(string? targetPath, CancellationToken cancellationToken)
	{
		FileClipboardSnapshot? snapshot = await _clipboard.GetAsync(cancellationToken).ConfigureAwait(false);

		if (snapshot is not { FilePaths.Count: > 0 })
			return null;

		string folder = targetPath is null ? _source.RootFolderPath : _service.Planner.GetFolderOf(targetPath) ?? _source.RootFolderPath;

		bool isCut = snapshot.IsCut || IsOwnCut(snapshot.FilePaths);

		FileOperationResult result = await _service
			.TransferAsync(
				sourcePaths: snapshot.FilePaths,
				destinationFolderPath: folder,
				mode: isCut ? FileTransferMode.Move : FileTransferMode.Copy,
				cancellationToken
			)
			.ConfigureAwait(false);

		if (isCut && result.Succeeded && result.CompletedSteps.Count > 0)
		{
			_cutPaths = null;

			// The move happened, so a cancel or a held clipboard must not hide its result from the caller.
			try
			{
				await _clipboard.ClearAsync(CancellationToken.None).ConfigureAwait(false);
			}
			catch (IOException)
			{
				// The cut stays on the clipboard, and a paste of it reports the missing files.
			}
		}

		return result;
	}

	private bool IsOwnCut(IReadOnlyList<string> paths) => _cutPaths is { } cut && cut.SetEquals(paths.Select(LocalPath.Normalize));
}
