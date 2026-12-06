namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// Looks up the icon of a file on macOS by drawing the <c>NSWorkspace</c> icon at the size asked for.
/// </summary>
/// <remarks>
/// The image has exactly the pixel size asked for, because the renderer scales the nearest representation of the icon.
/// A folder or file that does not exist is reported before AppKit is asked, because <c>NSWorkspace</c> answers
/// a generic icon for a path that is not there.
/// </remarks>
internal sealed class MacOSFileIconPlatform(IMacOSFileIconRenderer renderer) : IFileIconPlatform
{
	public bool IsAvailable => OperatingSystem.IsMacOS();

	public FileIconResult Get(string filePath, FileIconSizeKind sizeKind, int pixelSize, bool allowVector)
	{
		if (!File.Exists(filePath) && !Directory.Exists(filePath))
			return new FileIconResult { Outcome = FileIconOutcome.NotFound, Message = $"'{filePath}' does not exist." };

		RasterImage? image;

		try
		{
			image = renderer.Render(filePath, pixelSize);
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
		{
			return new FileIconResult
			{
				Outcome = FileIconOutcome.Failed,
				Message = $"The Objective-C runtime could not be reached: {exception.Message}",
				Exception = exception,
			};
		}

		return image is null
			? new FileIconResult { Outcome = FileIconOutcome.NoIcon, Message = "AppKit gave no icon for the path." }
			: new FileIconResult { Outcome = FileIconOutcome.Found, Image = IconImage.FromPng(image) };
	}
}
