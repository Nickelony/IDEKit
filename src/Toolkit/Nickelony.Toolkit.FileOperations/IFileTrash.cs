namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Holds the files and folders that a delete removed, so it can be undone: a trash folder, the recycle bin
/// of the system, or the trash of a document store.
/// </summary>
/// <remarks>
/// <para>
/// A path is a full path in the form <see cref="IFileTreeFileSystem"/> lists.
/// The members run on a pool thread, one call at a time for one operation, and throw <see cref="IOException"/>
/// or <see cref="UnauthorizedAccessException"/> for a failure that the operation reports.
/// </para>
/// <para>
/// <see cref="FolderFileTrash"/> keeps the items in a folder. A host that sends them to the recycle bin implements
/// this contract over the shell of its system, and returns as the token whatever its restore needs: over the recycle bin of
/// Windows, that is the <c>RecycledPath</c> inside the bin that <c>ShellRecycleBin.Recycle</c> of <c>Nickelony.Toolkit.RecycleBin</c> returns.
/// </para>
/// <para>
/// A host that sends a delete to the recycle bin and cannot restore from it does not implement this contract
/// with a <see cref="CanRestore"/> that answers <see langword="false"/>, because the service then records an undo
/// that only reports the item gone. It derives from <see cref="WritableFileTreeFileSystemDecorator"/> and overrides
/// <see cref="WritableFileTreeFileSystemDecorator.Delete"/>, and the service records that delete as a barrier
/// in the undo history.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface IFileTrash
{
	/// <summary>Moves a file or a folder with its content into the trash.</summary>
	/// <param name="path">The file or folder.</param>
	/// <returns>
	/// A token that <see cref="Restore"/> and <see cref="CanRestore"/> take, which the trash alone interprets.
	/// </returns>
	string MoveToTrash(string path);

	/// <summary>Tells whether an item that <see cref="MoveToTrash"/> took is still in the trash.</summary>
	/// <param name="token">The token <see cref="MoveToTrash"/> returned.</param>
	bool CanRestore(string token);

	/// <summary>Puts an item back from the trash.</summary>
	/// <param name="token">The token <see cref="MoveToTrash"/> returned.</param>
	/// <param name="path">
	/// The path to restore the item to, which is the path it was taken from; the folder above it exists, and the path
	/// does not.
	/// </param>
	void Restore(string token, string path);

	/// <summary>Finds where an item of the trash is.</summary>
	/// <param name="token">The token <see cref="MoveToTrash"/> returned.</param>
	/// <returns>
	/// The full path of the item, or <see langword="null"/>, which the default member answers, when it has none that anybody
	/// else knows.
	/// </returns>
	/// <remarks>
	/// A trash that moves the items through a file system which tells of its moves, such as that of a document store, names the
	/// path. An undo history that follows a file is at that path then, and the check of a step finds the item and its content
	/// there.
	/// </remarks>
	string? FindPath(string token) => null;
}
