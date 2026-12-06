using System.IO;
using Nickelony.Toolkit.Localization;

namespace Nickelony.Toolkit.Localization.Testing;

/// <summary>
/// Holds localization files in memory, so a test controls which languages and files exist and which file
/// cannot be read.
/// </summary>
internal sealed class FakeLocalizationFileSource : ILocalizationFileSource
{
	private readonly Dictionary<(string LanguageTag, string File), string> _files = [];
	private readonly HashSet<string> _languages = new(StringComparer.OrdinalIgnoreCase);
	private readonly HashSet<(string LanguageTag, string File)> _unreadable = [];
	private readonly Dictionary<string, Exception> _failingProbes = new(StringComparer.OrdinalIgnoreCase);

	public int ReadCount { get; private set; }

	/// <summary>Adds a file, which also adds its language.</summary>
	public FakeLocalizationFileSource With(string languageTag, string file, string json)
	{
		_languages.Add(languageTag);
		_files[(languageTag.ToUpperInvariant(), file)] = json;

		return this;
	}

	/// <summary>Adds a language that holds no file.</summary>
	public FakeLocalizationFileSource WithLanguage(string languageTag)
	{
		_languages.Add(languageTag);
		return this;
	}

	/// <summary>Makes a file fail to read, as a locked or vanished file does.</summary>
	public FakeLocalizationFileSource WithUnreadable(string languageTag, string file)
	{
		_languages.Add(languageTag);
		_unreadable.Add((languageTag.ToUpperInvariant(), file));

		return this;
	}

	/// <summary>Makes <see cref="HasLanguage"/> throw for a language, as a source that cannot be read does.</summary>
	public FakeLocalizationFileSource WithFailingProbe(string languageTag, Exception exception)
	{
		_failingProbes[languageTag] = exception;
		return this;
	}

	/// <summary>Lets <see cref="HasLanguage"/> answer for a language again.</summary>
	public FakeLocalizationFileSource WithRecoveredProbe(string languageTag)
	{
		_failingProbes.Remove(languageTag);
		return this;
	}

	/// <summary>The number of times <see cref="HasLanguage"/> was asked.</summary>
	public int ProbeCount { get; private set; }

	public bool HasLanguage(string languageTag)
	{
		ProbeCount++;

		if (_failingProbes.TryGetValue(languageTag, out Exception? failure))
			throw failure;

		return _languages.Contains(languageTag);
	}

	public string? ReadFile(string languageTag, string fileName)
	{
		ReadCount++;

		(string, string) key = (languageTag.ToUpperInvariant(), fileName);

		if (_unreadable.Contains(key))
			throw new IOException("The file is locked.");

		return _files.GetValueOrDefault(key);
	}
}
