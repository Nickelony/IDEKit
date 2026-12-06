using System.Collections.Concurrent;
using System.IO;
using Nickelony.CodeKit.Editor.Languages;
using IGrammar = TextMateSharp.Grammars.IGrammar;
#if AVALONIA
using Nickelony.CodeKit.TextMate.Avalonia;
#else
using Nickelony.CodeKit.TextMate.Wpf;
#endif

namespace Nickelony.Samples;

/// <summary>
/// The languages that the files in the Languages folder of the sample describe: a manifest, a grammar and a language
/// configuration each.
/// </summary>
/// <remarks>
/// <para>
/// Each subfolder is a language the way a Visual Studio Code extension ships one: its <c>package.json</c> names
/// the file extensions, the grammar and the configuration, so a folder
/// dropped next to the Lua folder adds a language with no code. The sample reads the Lua folder for the comments,
/// the auto-closing pairs, the brackets, the indentation, the folding markers, the words and the highlighting
/// of a Lua file.
/// </para>
/// <para>
/// A malformed manifest or configuration file throws when its language is first used, with the member that breaks the
/// format in the message, and a grammar that cannot be read leaves the language without highlighting.
/// </para>
/// </remarks>
internal sealed class SampleLanguages
{
	/// <summary>
	/// The identifier of the language that the sample has an in-process language server and in-process providers for.
	/// </summary>
	internal const string LuaId = "lua";

	private readonly LanguageCatalog _catalog;
	private readonly ConcurrentDictionary<string, LanguageConfiguration> _configurations = new(StringComparer.OrdinalIgnoreCase);
	private readonly ConcurrentDictionary<string, IGrammar> _grammars = new(StringComparer.OrdinalIgnoreCase);

	private SampleLanguages(LanguageCatalog catalog) => _catalog = catalog;

	/// <summary>The languages that ship with the sample, in the Languages folder beside its executable.</summary>
	internal static SampleLanguages Shared { get; } = Load(Path.Combine(AppContext.BaseDirectory, "Languages"));

	/// <summary>Reads the manifest of every subfolder of a folder.</summary>
	/// <param name="folder">
	/// The folder that holds one folder for each language; a folder that does not exist holds no language.
	/// </param>
	internal static SampleLanguages Load(string folder)
	{
		List<LanguageDefinition> definitions = [];

		if (Directory.Exists(folder))
		{
			foreach (
				string manifest in Directory
					.EnumerateFiles(folder, "package.json", SearchOption.AllDirectories)
					.Order(StringComparer.OrdinalIgnoreCase)
			)
			{
				definitions.AddRange(LanguageManifestParser.Parse(File.ReadAllText(manifest), Path.GetDirectoryName(manifest)!));
			}
		}

		return new SampleLanguages(new LanguageCatalog(definitions));
	}

	/// <summary>Finds the language of a file by its name.</summary>
	/// <returns>The definition, or <see langword="null"/> when no language claims the file.</returns>
	internal LanguageDefinition? FindByPath(string path) => _catalog.FindByPath(path);

	/// <summary>Reads the language configuration of a language, once.</summary>
	/// <returns>The configuration, or <see langword="null"/> when the language is unknown or names none.</returns>
	internal LanguageConfiguration? ConfigurationOf(string languageId)
	{
		if (!_catalog.TryGetLanguage(languageId, out LanguageDefinition? language) || language.ConfigurationPath is not { } path)
			return null;

		return _configurations.GetOrAdd(languageId, _ => LanguageConfigurationParser.Parse(File.ReadAllText(path)));
	}

	/// <summary>Reads the language configuration of a document kind.</summary>
	/// <returns>
	/// The configuration of Lua for a Lua document, and <see langword="null"/> for every other kind, which the sample
	/// configures in code.
	/// </returns>
	internal LanguageConfiguration? ConfigurationOf(SampleDocumentKind kind) => kind == SampleDocumentKind.Lua ? ConfigurationOf(LuaId) : null;

	/// <summary>Reads the grammar of a language and keeps it; a file that cannot be read is read again by the next call.</summary>
	/// <returns>
	/// The grammar, or <see langword="null"/> when the language is unknown, names none or names a file that cannot be read.
	/// </returns>
	internal IGrammar? GrammarOf(string languageId)
	{
		if (!_catalog.TryGetLanguage(languageId, out LanguageDefinition? language) || language.GrammarPath is not { } path)
			return null;

		if (_grammars.TryGetValue(languageId, out IGrammar? cached))
			return cached;

		TextMateGrammarReadResult read = TextMateGrammarReader.ReadFile(path);

		return read.Succeeded ? _grammars.GetOrAdd(languageId, read.Grammar) : null;
	}
}
