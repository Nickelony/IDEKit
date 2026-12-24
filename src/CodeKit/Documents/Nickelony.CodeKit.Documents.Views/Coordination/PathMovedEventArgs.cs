namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Tells that a file or a folder has another path now.</summary>
public sealed class PathMovedEventArgs : EventArgs
{
	/// <param name="oldPath">The path the file or the folder had.</param>
	/// <param name="newPath">The path it has now.</param>
	/// <param name="isFolder">
	/// Whether it is a folder, so every file below <paramref name="oldPath"/> moved along.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="oldPath"/> or <paramref name="newPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="oldPath"/> or <paramref name="newPath"/> is empty.</exception>
	public PathMovedEventArgs(string oldPath, string newPath, bool isFolder)
	{
		ArgumentException.ThrowIfNullOrEmpty(oldPath);
		ArgumentException.ThrowIfNullOrEmpty(newPath);

		OldPath = oldPath;
		NewPath = newPath;
		IsFolder = isFolder;
	}

	/// <summary>The path the file or the folder had.</summary>
	public string OldPath { get; }

	/// <summary>The path it has now.</summary>
	public string NewPath { get; }

	/// <summary>Whether it is a folder, so every file below <see cref="OldPath"/> moved along.</summary>
	public bool IsFolder { get; }
}
