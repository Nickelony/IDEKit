namespace Nickelony.Toolkit.Localization;

/// <summary>Supplies the JSON text of the localization files of each language.</summary>
/// <remarks>
/// A file is the first segment of a key, so the source answers
/// for <c>TombEditor</c> in <c>TombEditor.MainWindow.Title</c>. The shipped <see cref="FolderLocalizationFileSource"/>
/// reads a folder with one subfolder per language, and a host or a test supplies another to keep the files in memory
/// or in resources. Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// The localizer calls both members from any thread, possibly at the same time, and can read one file more than once
/// when two lookups race; an implementation is thread safe.
/// </remarks>
public interface ILocalizationFileSource
{
	/// <summary>Tells whether the source holds the language.</summary>
	/// <param name="languageTag">
	/// The language tag, such as <c>en</c> or <c>pt-BR</c>; the comparison ignores casing.
	/// </param>
	/// <returns><see langword="true"/> when the language exists; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="IOException">The source cannot tell whether the language exists.</exception>
	/// <remarks>
	/// The localizer contains an <see cref="IOException"/> or an <see cref="UnauthorizedAccessException"/> from this
	/// member as it does from <see cref="ReadFile"/>: it reports an invalid file and skips that language, as one the
	/// source does not hold.
	/// </remarks>
	bool HasLanguage(string languageTag);

	/// <summary>Reads the JSON text of one file of a language.</summary>
	/// <param name="languageTag">The language tag.</param>
	/// <param name="fileName">The file name without its extension.</param>
	/// <returns>The text, or <see langword="null"/> when the language holds no such file.</returns>
	/// <exception cref="IOException">The file exists and cannot be read.</exception>
	string? ReadFile(string languageTag, string fileName);
}
