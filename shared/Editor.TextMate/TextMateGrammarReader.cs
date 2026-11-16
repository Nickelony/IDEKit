using System.IO;
using TextMateSharp.Grammars;
using TextMateSharp.Internal.Types;
using TextMateSharp.Registry;
using TextMateSharp.Themes;
#if AVALONIA

namespace Nickelony.CodeKit.TextMate.Avalonia;

#else

namespace Nickelony.CodeKit.TextMate.Wpf;

#endif

/// <summary>
/// Reads the TextMate grammar of a language from its file, so a host adds a language by dropping in a grammar.
/// </summary>
/// <remarks>
/// <para>
/// The grammar comes from a <c>.tmLanguage.json</c> file, such as the one that a Visual Studio Code extension ships,
/// and a <see cref="TextMateSharp.Grammars.IGrammar"/> tokenizes with it. A grammar is immutable, so a host reads
/// one once and shares it between the editors of the language.
/// </para>
/// <para>
/// The reader resolves no scope that the grammar includes from another file, so a grammar that embeds other languages
/// colors only its own scopes. The grammar carries no theme, because <see cref="TextMateHighlightingSession"/> colors
/// the tokens by its own theme.
/// </para>
/// </remarks>
public static class TextMateGrammarReader
{
	/// <summary>Reads the grammar that a file holds.</summary>
	/// <param name="path">The path of the grammar file.</param>
	/// <returns>The grammar of the file.</returns>
	/// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/> or blank.</exception>
	/// <exception cref="FileNotFoundException">The file does not exist.</exception>
	/// <exception cref="InvalidDataException">
	/// The file holds no grammar, or it is not a grammar that the reader can load, such as a truncated JSON file,
	/// a grammar without a <c>scopeName</c> and a property list; the failure of the grammar loader
	/// is the inner exception.
	/// </exception>
	/// <exception cref="IOException">The file cannot be read.</exception>
	/// <exception cref="UnauthorizedAccessException">The file is not accessible to the caller.</exception>
	public static IGrammar ReadFile(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		if (!File.Exists(path))
			throw new FileNotFoundException($"The grammar file '{path}' does not exist.", path);

		IGrammar? grammar;

		try
		{
			grammar = new Registry(new FileGrammarOptions()).LoadGrammarFromPathSync(path, 0, null);
		}
		catch (Exception exception)
			when (exception is not (IOException or UnauthorizedAccessException or OutOfMemoryException or OperationCanceledException))
		{
			// The loader reports a malformed grammar with whatever its parser meets, such as a null key or a bad cast.
			throw new InvalidDataException($"The file '{path}' is not a TextMate grammar that can be loaded: {exception.Message}", exception);
		}

		return grammar ?? throw new InvalidDataException($"The file '{path}' holds no TextMate grammar.");
	}

	// The registry needs a theme to be built, and a grammar needs none, so the options give an empty one and no other grammar.
	private sealed class FileGrammarOptions : IRegistryOptions
	{
		IRawTheme IRegistryOptions.GetDefaultTheme() => new EmptyTheme();

		IRawTheme? IRegistryOptions.GetTheme(string scopeName) => null;

		IRawGrammar? IRegistryOptions.GetGrammar(string scopeName) => null;

		ICollection<string>? IRegistryOptions.GetInjections(string scopeName) => null;
	}

	private sealed class EmptyTheme : IRawTheme
	{
		string? IRawTheme.GetName() => null;

		string? IRawTheme.GetInclude() => null;

		ICollection<IRawThemeSetting> IRawTheme.GetSettings() => [];

		ICollection<IRawThemeSetting> IRawTheme.GetTokenColors() => [];

		ICollection<KeyValuePair<string, object>> IRawTheme.GetGuiColors() => [];
	}
}
