namespace Nickelony.Toolkit.FileAssociation;

/// <summary>The association of extensions with applications on one operating system.</summary>
internal interface IFileAssociationPlatform
{
	/// <summary>
	/// Whether <see cref="Set"/> and <see cref="Clear"/> change the operating system while the application runs.
	/// </summary>
	bool CanApplyAtRunTime { get; }

	FileAssociationResult Set(FileAssociationRequest request);

	/// <summary>
	/// Removes the association that the identifier names when <paramref name="executablePath"/> is the program
	/// it opens files with, and no other registration.
	/// </summary>
	FileAssociationResult Clear(string extension, string executablePath, string identifier);

	/// <summary>Finds the program the operating system opens files of the extension with.</summary>
	/// <returns>
	/// The program of the open command as written, which can be a bare file name, or <see langword="null"/> when none is
	/// associated, the registration cannot be read, or the platform cannot tell.
	/// </returns>
	string? GetAssociatedExecutablePath(string extension);
}
