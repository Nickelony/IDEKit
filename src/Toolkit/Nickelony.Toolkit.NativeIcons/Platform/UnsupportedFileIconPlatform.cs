namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>Answers every lookup as unsupported, on an operating system that has no lookup of file icons.</summary>
internal sealed class UnsupportedFileIconPlatform : IFileIconPlatform
{
	public bool IsAvailable => false;

	public FileIconResult Get(string filePath, FileIconSizeKind sizeKind, int pixelSize, bool allowVector) =>
		new() { Outcome = FileIconOutcome.Unsupported, Message = "This operating system offers no lookup of file icons." };
}
