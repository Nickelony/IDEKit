namespace Nickelony.Toolkit.FileWatching;

/// <summary>Tells whether a file's content is not on the machine, so that opening the file would download it.</summary>
/// <remarks>
/// A cloud-sync provider such as OneDrive marks a file that it keeps online only with the recall attributes,
/// in every process whatever its placeholder compatibility mode. Listing such a file and reading
/// its attributes downloads nothing, and opening it does, so a reader of many files asks this probe first.
/// </remarks>
internal static class OnlineOnlyProbe
{
	// FILE_ATTRIBUTE_RECALL_ON_OPEN and FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS, which the FileAttributes enum does not name, and the offline
	// attribute that a remote-storage provider sets: opening a file that carries one of them brings its content to the machine.
	private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
	private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;

	private const FileAttributes Recalled = FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess;

	/// <summary>Determines whether the attributes of a file mark it as online only.</summary>
	/// <param name="attributes">The attributes of the file.</param>
	/// <returns>
	/// <see langword="true"/> when opening the file would download its content; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool IsOnlineOnly(FileAttributes attributes) => (attributes & Recalled) != 0;
}
