namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>Draws the icon that macOS shows for a file at a size.</summary>
internal interface IMacOSFileIconRenderer
{
	/// <summary>Draws the icon of an existing file or folder into a square image.</summary>
	/// <param name="filePath">The path of the file or folder.</param>
	/// <param name="pixelSize">The edge of the image in pixels.</param>
	/// <returns>The image, or <see langword="null"/> when AppKit gave no image.</returns>
	RasterImage? Render(string filePath, int pixelSize);
}
