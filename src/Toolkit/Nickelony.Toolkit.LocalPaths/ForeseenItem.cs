namespace Nickelony.Toolkit.LocalPaths;

/// <summary>What a <see cref="FileForecast"/> tells of a file or a folder.</summary>
public sealed class ForeseenItem
{
	internal ForeseenItem(string path) => Path = path;

	/// <summary>Where the item will be.</summary>
	public string Path { get; }

	/// <summary>
	/// Where the item is now, such as its path in a trash folder, or <see langword="null"/> for one that a change ahead makes or
	/// brings from an unknown place. The forecast does not ask the disk, so nothing may be there.
	/// </summary>
	public string? DiskPath { get; internal init; }

	/// <summary>
	/// Whether a change ahead brings the item, or the folder above it, and nobody knows with which content, such as a copy or
	/// one that comes back from a trash that does not tell where it is.
	/// </summary>
	public bool IsUnknown { get; internal init; }

	/// <summary>
	/// The text that a change ahead leaves in the document of the file, saved or not, or <see langword="null"/> when none
	/// sets it.
	/// </summary>
	public string? Text { get; internal init; }

	/// <summary>
	/// The text that a change ahead writes to the file, or <see langword="null"/> when none writes it, so the file keeps what
	/// it holds.
	/// </summary>
	public string? SavedText { get; internal init; }
}
