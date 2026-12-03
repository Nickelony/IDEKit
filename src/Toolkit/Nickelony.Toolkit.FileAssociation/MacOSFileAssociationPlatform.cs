namespace Nickelony.Toolkit.FileAssociation;

/// <summary>Writes nothing, because the association is fixed when the application is built.</summary>
/// <remarks>
/// macOS reads the document types of an application from the <c>Info.plist</c> of its bundle, and Launch Services
/// registers the bundle when it first sees it.
/// </remarks>
internal sealed class MacOSFileAssociationPlatform : IFileAssociationPlatform
{
	public bool CanApplyAtRunTime => false;

	public FileAssociationResult Set(FileAssociationRequest request) => new(FileAssociationOutcome.DeclaredAtBuildTime);

	public FileAssociationResult Clear(string extension, string executablePath, string identifier) => new(FileAssociationOutcome.DeclaredAtBuildTime);

	public string? GetAssociatedExecutablePath(string extension) => null;
}
