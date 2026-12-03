using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// Finds the language of a file by its name or its first line, among the languages that a host has added.
/// </summary>
/// <remarks>
/// <para>
/// A catalog is immutable: a host that adds a language builds a new catalog over the definitions it read.
/// When two definitions claim the same name, the one listed later wins, as an extension that is installed later wins
/// in Visual Studio Code.
/// </para>
/// <para>
/// <see cref="FindByPath"/> decides in three steps. An exact file name wins first, then the longest extension
/// that the file name ends with, so <c>.d.ts</c> beats <c>.ts</c>, and the first-line pattern decides last, for a file
/// that has no name to go by.
/// </para>
/// </remarks>
public sealed class LanguageCatalog
{
	private readonly Dictionary<string, LanguageDefinition> _byId = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, LanguageDefinition> _byFileName = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, LanguageDefinition> _byExtension = new(StringComparer.OrdinalIgnoreCase);

	/// <param name="languages">The definitions, in the order in which a later one overrides an earlier one.</param>
	/// <exception cref="ArgumentNullException"><paramref name="languages"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="languages"/> holds a <see langword="null"/> entry.
	/// </exception>
	public LanguageCatalog(IEnumerable<LanguageDefinition> languages)
	{
		ArgumentNullException.ThrowIfNull(languages);

		Languages = Array.AsReadOnly([.. languages]);

		foreach (LanguageDefinition language in Languages)
		{
			if (language is null)
				throw new ArgumentException("The definitions must not hold a null entry.", nameof(languages));

			_byId[language.Id] = language;

			foreach (string fileName in language.FileNames)
				_byFileName[fileName] = language;

			foreach (string extension in language.Extensions)
				_byExtension[extension] = language;
		}
	}

	/// <summary>The definitions the catalog was built from, in the order given.</summary>
	public IReadOnlyList<LanguageDefinition> Languages { get; }

	/// <summary>Finds a language by its identifier.</summary>
	/// <param name="id">The identifier, compared without regard to case.</param>
	/// <param name="language">
	/// Receives the definition, or <see langword="null"/> when no language has the identifier.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when a language has the identifier; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
	public bool TryGetLanguage(string id, [NotNullWhen(true)] out LanguageDefinition? language)
	{
		ArgumentNullException.ThrowIfNull(id);
		return _byId.TryGetValue(id, out language);
	}

	/// <summary>Finds the language of a file.</summary>
	/// <param name="path">The path or the name of the file; only the part after the last separator counts.</param>
	/// <param name="firstLine">
	/// The first line of the file, or <see langword="null"/> to decide by the name alone.
	/// </param>
	/// <returns>The definition, or <see langword="null"/> when no language claims the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public LanguageDefinition? FindByPath(string path, string? firstLine = null)
	{
		ArgumentNullException.ThrowIfNull(path);

		string fileName = path[(path.AsSpan().LastIndexOfAny('\\', '/') + 1)..];

		if (_byFileName.TryGetValue(fileName, out LanguageDefinition? named))
			return named;

		// Each dot of the name starts a candidate extension, and the first candidate that a language claims is the longest.
		for (int dot = fileName.IndexOf('.'); dot >= 0; dot = fileName.IndexOf('.', dot + 1))
		{
			if (_byExtension.TryGetValue(fileName[dot..], out LanguageDefinition? byExtension))
				return byExtension;
		}

		return firstLine is null ? null : FindByFirstLine(firstLine);
	}

	private LanguageDefinition? FindByFirstLine(string firstLine)
	{
		// The language listed last wins, so the scan runs backward.
		for (int index = Languages.Count - 1; index >= 0; index--)
		{
			if (Languages[index].FirstLinePattern is { } pattern && IsMatch(pattern, firstLine))
				return Languages[index];
		}

		return null;
	}

	private static bool IsMatch(Regex pattern, string text)
	{
		try
		{
			return pattern.IsMatch(text);
		}
		catch (RegexMatchTimeoutException)
		{
			return false;
		}
	}
}
