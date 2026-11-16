namespace Nickelony.Toolkit.FileAssociation;

/// <summary>
/// Writes nothing. macOS reads the document types of an application from the <c>Info.plist</c> of its bundle,
/// and Launch Services registers the bundle when it first sees it, so the association is fixed when the application
/// is built.
/// </summary>
internal sealed class MacFileAssociationPlatform : IFileAssociationPlatform
{
	public bool CanApplyAtRunTime => false;

	public FileAssociationResult Set(FileAssociationRequest request) => new(FileAssociationOutcome.DeclaredAtBuildTime);

	public FileAssociationResult Clear(string extension, string openWith, string identifier) => new(FileAssociationOutcome.DeclaredAtBuildTime);

	public string? GetAssociatedExecutable(string extension) => null;
}
