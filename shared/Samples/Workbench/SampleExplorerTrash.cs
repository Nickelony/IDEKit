using System.IO;
using Nickelony.Toolkit.FileOperations;

namespace Nickelony.Samples;

/// <summary>
/// The trash of the explorer: a delete goes through the document store, which moves the item to the trash folder,
/// and an undo moves it back.
/// </summary>
/// <remarks>
/// The delete closes the tabs and clears the bookmarks of the documents it removes, as every delete
/// of the explorer does. The restore is plain disk work, so the file returns to its folder and its tab stays closed.
/// </remarks>
internal sealed class SampleExplorerTrash(SampleDocuments documents) : IFileTrash
{
	public string MoveToTrash(string path)
	{
		// The store holds the file system that moves the item, so a file no tab shows goes through it too; the runner calls on a pool thread.
		Task<string> deleting = Directory.Exists(path) ? documents.DeleteFolderAsync(path) : documents.DeleteFileAsync(path);
		string outcome = deleting.GetAwaiter().GetResult();

		if (outcome != "Deleted")
			throw new IOException(outcome);

		return documents.TryTakeTrashedPath(path, out string? trashed)
			? trashed
			: throw new IOException($"\"{Path.GetFileName(path)}\" went to the trash, but the sample lost track of where.");
	}

	public bool CanRestore(string token) => File.Exists(token) || Directory.Exists(token);

	public void Restore(string token, string path)
	{
		if (Directory.Exists(token))
			Directory.Move(token, path);
		else
			File.Move(token, path);

		RemoveEmptyHolder(Path.GetDirectoryName(token));
	}

	// Each delete has a folder of its own in the trash, which holds nothing once the item left.
	private static void RemoveEmptyHolder(string? holder)
	{
		try
		{
			if (holder is not null && !Directory.EnumerateFileSystemEntries(holder).Any())
				Directory.Delete(holder);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// An empty folder in the trash that stays is only clutter.
		}
	}
}
