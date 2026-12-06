namespace Nickelony.Lsp.Provider;

/// <summary>
/// Checks the folder path of a workspace folder change before the state of the provider decides the answer.
/// </summary>
/// <remarks>
/// The provider and the composite check the path first, so a path that cannot name a folder throws also for a provider
/// that has no language server, was disposed or ended its server, and for a token that is canceled already.
/// </remarks>
internal static class WorkspaceFolderPathValidation
{
	/// <summary>Checks that a folder path is present, not blank and fully qualified.</summary>
	/// <param name="folderPath">The path that the caller passed.</param>
	/// <exception cref="ArgumentNullException"><paramref name="folderPath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="folderPath"/> is empty, whitespace-only or relative.
	/// </exception>
	internal static void Validate(string folderPath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

		if (!Path.IsPathFullyQualified(folderPath))
			throw new ArgumentException($"The folder path '{folderPath}' must be fully qualified.", nameof(folderPath));
	}
}
