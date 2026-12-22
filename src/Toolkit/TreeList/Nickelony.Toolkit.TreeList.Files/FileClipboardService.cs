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
/// name conflicts through the conflict resolver of the service, once for the whole paste.
/// </para>
/// <para>
/// A paste of cut files asks the move question of <see cref="ConfirmMoveAsync"/> once, when a host set it, whether the cut
/// came from this tree or from another application; a paste of copied files never asks. A host that also asks before a drag
/// moves sets the same delegate on <see cref="FileTreePolicy.ConfirmMoveAsync"/>, so both gestures ask alike.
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

	/// <summary>
	/// Asks whether a paste may move the cut files, or is <see langword="null"/> to move without asking;
	/// <see langword="false"/> ends the paste with a canceled result, changes nothing and leaves the cut on the clipboard.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The question runs once for each paste of cut files, before the conflict question, on the context of the caller of
	/// <see cref="PasteAsync"/>, which is the thread of the tree when a window calls it, so it may show a dialog. It
	/// receives the files of the clipboard and the folder that would receive them. A paste of copied files never asks.
	/// </para>
	/// <para>
	/// A host that also sets <see cref="FileTreePolicy.ConfirmMoveAsync"/> sets the same delegate on both, so a drag and a
	/// paste ask alike and a choice such as "do not ask again" holds for both.
	/// </para>
	/// </remarks>
	public Func<FileMoveRequest, CancellationToken, Task<bool>>? ConfirmMoveAsync { get; init; }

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
	/// <returns>
	/// How the operation ended, which is a canceled result when <see cref="ConfirmMoveAsync"/> refused the move, or
	/// <see langword="null"/> when the clipboard holds no files.
	/// </returns>
	/// <exception cref="IOException">
	/// <see cref="IFileClipboard.GetAsync"/> found the clipboard held by another application; nothing moved then.
	/// </exception>
	/// <remarks>
	/// <para>
	/// Once a cut moved its files, the service empties the clipboard even when <paramref name="cancellationToken"/> is
	/// canceled or the clipboard is held, and returns the result of the move either way. A cut that stays on the
	/// clipboard pastes as missing files, which the result reports.
	/// </para>
	/// <para>
	/// The call comes back to the synchronization context of its caller after the read of the clipboard and after the
	/// move question, so the question and the conflict question of the service run there and may show a dialog. Blocking on
	/// the returned task from that thread can deadlock.
	/// </para>
	/// </remarks>
	public async Task<FileOperationResult?> PasteAsync(string? targetPath, CancellationToken cancellationToken)
	{
		// The question and the conflict question may show a dialog, so the call resumes on the context of its caller, which is the thread of the tree.
		FileClipboardSnapshot? snapshot = await _clipboard.GetAsync(cancellationToken).ConfigureAwait(true);

		if (snapshot is not { FilePaths.Count: > 0 })
			return null;

		string folder = targetPath is null ? _source.RootFolderPath : _service.Planner.GetFolderOf(targetPath) ?? _source.RootFolderPath;

		bool isCut = snapshot.IsCut || IsOwnCut(snapshot.FilePaths);

		if (isCut && ConfirmMoveAsync is { } confirmAsync)
		{
			bool isConfirmed = await confirmAsync(new FileMoveRequest(snapshot.FilePaths, folder), cancellationToken).ConfigureAwait(true);

			if (!isConfirmed)
				return new FileOperationResult(FileOperationOutcome.Canceled, [], []) { Message = _service.Messages.OperationCanceled };
		}

		FileOperationResult result = await _service
			.TransferAsync(
				sourcePaths: snapshot.FilePaths,
				destinationFolderPath: folder,
				mode: isCut ? FileTransferMode.Move : FileTransferMode.Copy,
				cancellationToken: cancellationToken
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
