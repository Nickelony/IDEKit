using System.Collections.ObjectModel;
using System.Text.RegularExpressions;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// Names one language, the files that belong to it, and the files
/// that describe it: its grammar and its language configuration.
/// </summary>
/// <remarks>
/// <para>
/// A definition is the join of an entry of <c>contributes.languages</c>
/// and the entry of <c>contributes.grammars</c> of the same language in the manifest of a Visual Studio Code extension,
/// which <see cref="LanguageManifestParser"/> reads. It holds paths and names only, and the host reads the files:
/// the configuration through <see cref="LanguageConfigurationParser"/> and the grammar through its TextMate binding.
/// </para>
/// <para>
/// The record equality compares the lists by reference and the first-line pattern by reference.
/// </para>
/// </remarks>
public sealed record LanguageDefinition
{
	private IReadOnlyList<string> _extensions = [];
	private IReadOnlyList<string> _fileNames = [];

	/// <param name="id">The identifier of the language, such as <c>lua</c>.</param>
	/// <exception cref="ArgumentException"><paramref name="id"/> is <see langword="null"/> or blank.</exception>
	public LanguageDefinition(string id)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		Id = id;
	}

	/// <summary>The identifier of the language.</summary>
	public string Id { get; }

	/// <summary>
	/// The file extensions of the language, each with its leading dot, such as <c>.lua</c>; the catalog compares
	/// them without regard to case.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned list is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned list holds a blank entry.</exception>
	/// <remarks>
	/// The assigned list is copied, and an extension that lacks its dot gets one.
	/// </remarks>
	public IReadOnlyList<string> Extensions
	{
		get => _extensions;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_extensions = Copy(value, normalize: static extension => extension.StartsWith('.') ? extension : "." + extension);
		}
	}

	/// <summary>
	/// The exact file names of the language, such as <c>Makefile</c>; the catalog compares them without regard to case.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned list is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned list holds a blank entry.</exception>
	/// <remarks>
	/// The assigned list is copied.
	/// </remarks>
	public IReadOnlyList<string> FileNames
	{
		get => _fileNames;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_fileNames = Copy(value, normalize: static name => name);
		}
	}

	/// <summary>
	/// The pattern that the first line of a file matches when the file belongs to the language, such as a shebang,
	/// or <see langword="null"/> for none.
	/// </summary>
	public Regex? FirstLinePattern { get; init; }

	/// <summary>
	/// The path of the file that holds the language configuration, or <see langword="null"/> when the language
	/// has none.
	/// </summary>
	public string? ConfigurationPath { get; init; }

	/// <summary>
	/// The scope name of the TextMate grammar of the language, such as <c>source.lua</c>,
	/// or <see langword="null"/> when the language has no grammar.
	/// </summary>
	public string? GrammarScopeName { get; init; }

	/// <summary>
	/// The path of the file that holds the TextMate grammar, or <see langword="null"/> when the language
	/// has no grammar.
	/// </summary>
	public string? GrammarPath { get; init; }

	private static ReadOnlyCollection<string> Copy(IReadOnlyList<string> values, Func<string, string> normalize)
	{
		string[] copy = [.. values];

		foreach (string value in copy)
		{
			if (string.IsNullOrWhiteSpace(value))
				throw new ArgumentException("The list must not hold a blank entry.", nameof(values));
		}

		return Array.AsReadOnly([.. copy.Select(normalize)]);
	}
}
