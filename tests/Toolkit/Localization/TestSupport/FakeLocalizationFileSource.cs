using System.IO;
using Nickelony.Toolkit.Localization;

namespace Nickelony.Toolkit.Localization.Testing;

/// <summary>
/// Holds localization files in memory, so a test controls which languages and files exist and which file
/// cannot be read.
/// </summary>
internal sealed class FakeLocalizationFileSource : ILocalizationFileSource
{
	private readonly Dictionary<(string Language, string File), string> _files = [];
	private readonly HashSet<string> _languages = new(StringComparer.OrdinalIgnoreCase);
	private readonly HashSet<(string Language, string File)> _unreadable = [];

	public int ReadCount { get; private set; }

	/// <summary>Adds a file, which also adds its language.</summary>
	public FakeLocalizationFileSource With(string language, string file, string json)
	{
		_languages.Add(language);
		_files[(language.ToUpperInvariant(), file)] = json;

		return this;
	}

	/// <summary>Adds a language that holds no file.</summary>
	public FakeLocalizationFileSource WithLanguage(string language)
	{
		_languages.Add(language);
		return this;
	}

	/// <summary>Makes a file fail to read, as a locked or vanished file does.</summary>
	public FakeLocalizationFileSource WithUnreadable(string language, string file)
	{
		_languages.Add(language);
		_unreadable.Add((language.ToUpperInvariant(), file));

		return this;
	}

	public bool HasLanguage(string languageTag) => _languages.Contains(languageTag);

	public string? ReadFile(string languageTag, string fileName)
	{
		ReadCount++;

		(string, string) key = (languageTag.ToUpperInvariant(), fileName);

		if (_unreadable.Contains(key))
			throw new IOException("The file is locked.");

		return _files.GetValueOrDefault(key);
	}
}
