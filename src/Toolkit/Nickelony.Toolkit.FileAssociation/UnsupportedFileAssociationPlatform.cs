namespace Nickelony.Toolkit.FileAssociation;

/// <summary>
/// The platform of an operating system that has no file association an application can set, such as a browser.
/// </summary>
internal sealed class UnsupportedFileAssociationPlatform : IFileAssociationPlatform
{
	public bool CanApplyAtRunTime => false;

	public FileAssociationResult Set(FileAssociationRequest request) => new(FileAssociationOutcome.Unsupported);

	public FileAssociationResult Clear(string extension, string openWith, string identifier) => new(FileAssociationOutcome.Unsupported);

	public string? GetAssociatedExecutable(string extension) => null;
}
