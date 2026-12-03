namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>Looks up the icon of a file on one operating system.</summary>
internal interface IFileIconPlatform
{
	/// <summary>Whether the platform can look up icons on the machine it runs on.</summary>
	bool IsAvailable { get; }

	/// <summary>
	/// Looks up the icon of a file or folder at an edge in pixels; the kind is the nearest of the four shell sizes.
	/// </summary>
	FileIconResult Get(string filePath, FileIconSizeKind sizeKind, int pixelSize, bool allowVector);
}
