namespace Nickelony.Toolkit.Localization;

/// <summary>Reads the localization files from a folder that holds one subfolder per language.</summary>
/// <remarks>
/// The subfolder is named for the language tag, and a file
/// is <c>{file name}{extension}</c> inside it. The match of the subfolder ignores casing, so a folder named <c>EN</c>
/// serves the tag <c>en</c> on a case-sensitive file system too. A language exists when its folder exists, even when the
/// folder holds no file.
/// </remarks>
public sealed class FolderLocalizationFileSource : ILocalizationFileSource
{
	private readonly string _rootFolderPath;
	private readonly string _fileExtension;

	/// <param name="rootFolderPath">The folder that holds the language folders.</param>
	/// <param name="fileExtension">The extension of a localization file, with its leading dot.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/> or <paramref name="fileExtension"/> is <see langword="null"/>.
	/// </exception>
	public FolderLocalizationFileSource(string rootFolderPath, string fileExtension = ".json")
	{
		ArgumentNullException.ThrowIfNull(rootFolderPath);
		ArgumentNullException.ThrowIfNull(fileExtension);

		_rootFolderPath = rootFolderPath;
		_fileExtension = fileExtension;
	}

	/// <inheritdoc/>
	public bool HasLanguage(string languageTag)
	{
		ArgumentNullException.ThrowIfNull(languageTag);
		return FindLanguageFolder(languageTag) is not null;
	}

	/// <inheritdoc/>
	public string? ReadFile(string languageTag, string fileName)
	{
		ArgumentNullException.ThrowIfNull(languageTag);
		ArgumentNullException.ThrowIfNull(fileName);

		string? folder = FindLanguageFolder(languageTag);

		if (folder is null)
			return null;

		string filePath = Path.Combine(folder, fileName + _fileExtension);

		return File.Exists(filePath) ? File.ReadAllText(filePath) : null;
	}

	private string? FindLanguageFolder(string languageTag)
	{
		if (!Directory.Exists(_rootFolderPath))
			return null;

		foreach (string folder in Directory.EnumerateDirectories(_rootFolderPath))
		{
			if (string.Equals(Path.GetFileName(folder), languageTag, StringComparison.OrdinalIgnoreCase))
				return folder;
		}

		return null;
	}
}
