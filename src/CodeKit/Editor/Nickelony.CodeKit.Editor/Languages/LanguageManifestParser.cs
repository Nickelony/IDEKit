using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// Reads the languages and the grammars that the manifest of a Visual Studio Code extension contributes, so a host adds
/// a language by dropping files in a folder.
/// </summary>
/// <remarks>
/// <para>
/// The input is the <c>package.json</c> of an extension,
/// or any JSON object that holds <c>languages</c> and <c>grammars</c> arrays directly, which is the shape
/// of its <c>contributes</c> member. Each entry of <c>languages</c> becomes a <see cref="LanguageDefinition"/>
/// with its <c>id</c>, <c>extensions</c>, <c>filenames</c>, <c>firstLine</c> pattern and <c>configuration</c> path,
/// and the entry of <c>grammars</c> whose <c>language</c> names the same id adds the scope name and the path
/// of the grammar. A grammar with no <c>language</c>, such as an injection, is ignored, and so are <c>aliases</c>
/// and <c>filenamePatterns</c>.
/// </para>
/// <para>
/// The reader opens no file. It resolves each relative path against the folder of the manifest, so the definitions hold
/// absolute paths.
/// </para>
/// </remarks>
public static class LanguageManifestParser
{
	private static readonly JsonDocumentOptions s_documentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

	/// <summary>Reads the languages of a manifest and throws when the text is malformed.</summary>
	/// <param name="json">The text of the manifest.</param>
	/// <param name="baseDirectory">
	/// The folder that holds the manifest, against which the relative paths of the entries resolve.
	/// </param>
	/// <returns>One definition per entry of <c>languages</c>, in the order of the manifest.</returns>
	/// <remarks>
	/// A host that reads a manifest that a user adds calls <see cref="Read"/>, which returns the same fault as a result.
	/// </remarks>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="json"/> or <paramref name="baseDirectory"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="FormatException">
	/// The text is not JSON, the document is not an object, or an entry has another shape
	/// than the format gives it. The message names the member.
	/// </exception>
	public static IReadOnlyList<LanguageDefinition> Parse(string json, string baseDirectory)
	{
		LanguageManifestReadResult result = Read(json, baseDirectory);

		if (!result.Succeeded)
			throw new FormatException(result.Issue.Message, result.Issue.Exception);

		return result.Definitions;
	}

	/// <summary>Reads the languages of a manifest and returns a malformed manifest as an issue.</summary>
	/// <param name="json">The text of the manifest.</param>
	/// <param name="baseDirectory">
	/// The folder that holds the manifest, against which the relative paths of the entries resolve.
	/// </param>
	/// <returns>
	/// One definition per entry of <c>languages</c>, in the order of the manifest, or the issue that stopped the read,
	/// which names the member and carries the exception that the reader caught.
	/// </returns>
	/// <remarks>
	/// A manifest that a user adds is an expected failure, so the fault is a result and not an exception, as
	/// <c>ColorThemeReader.Read</c> of <c>Nickelony.CodeKit.ColorThemes</c> returns it.
	/// </remarks>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="json"/> or <paramref name="baseDirectory"/> is <see langword="null"/>.
	/// </exception>
	public static LanguageManifestReadResult Read(string json, string baseDirectory)
	{
		ArgumentNullException.ThrowIfNull(json);
		ArgumentNullException.ThrowIfNull(baseDirectory);

		try
		{
			return new LanguageManifestReadResult(Build(json, baseDirectory), issue: null);
		}
		catch (LanguageFormatException exception)
		{
			return new LanguageManifestReadResult(definitions: null, exception.Issue);
		}
	}

	private static List<LanguageDefinition> Build(string json, string baseDirectory)
	{
		using JsonDocument document = Open(json);
		JsonElement root = document.RootElement;

		if (root.ValueKind != JsonValueKind.Object)
			throw Malformed("(document)", "an object");

		JsonElement contributes =
			root.TryGetProperty("contributes", out JsonElement member) && member.ValueKind == JsonValueKind.Object ? member : root;

		Dictionary<string, (string ScopeName, string Path)> grammars = new(StringComparer.OrdinalIgnoreCase);

		if (Elements("grammars", contributes) is { } grammarElements)
		{
			int index = 0;

			foreach (JsonElement grammar in grammarElements.EnumerateArray())
			{
				string path = $"grammars[{index++}]";
				ValidateObject(grammar, path);

				// A grammar with no language, such as an injection into the grammars of other languages, belongs to no definition.
				if (
					ReadText(grammar, "language", path) is not { } language
					|| ReadText(grammar, "scopeName", path) is not { } scopeName
					|| ReadText(grammar, "path", path) is not { } grammarPath
				)
				{
					continue;
				}

				grammars[language] = (scopeName, Resolve(baseDirectory, grammarPath, $"{path}.path"));
			}
		}

		List<LanguageDefinition> languages = [];

		if (Elements("languages", contributes) is { } languageElements)
		{
			int index = 0;

			foreach (JsonElement language in languageElements.EnumerateArray())
			{
				string path = $"languages[{index++}]";
				ValidateObject(language, path);

				string id =
					ReadText(language, "id", path) ?? throw new LanguageFormatException(path, $"The manifest member '{path}' has no 'id' member.");
				(string ScopeName, string Path) grammar = grammars.GetValueOrDefault(id);

				languages.Add(
					new LanguageDefinition(id)
					{
						Extensions = ReadStrings(language, "extensions", path),
						FileNames = ReadStrings(language, "filenames", path),

						FirstLinePattern = ReadText(language, "firstLine", path) is { } firstLine
							? CompileFirstLine(firstLine, $"{path}.firstLine")
							: null,

						ConfigurationPath = ReadText(language, "configuration", path) is { } configuration
							? Resolve(baseDirectory, configuration, $"{path}.configuration")
							: null,

						GrammarScopeName = grammar.ScopeName,
						GrammarPath = grammar.Path,
					}
				);
			}
		}

		return languages;
	}

	private static JsonDocument Open(string json)
	{
		try
		{
			return JsonDocument.Parse(json.TrimStart('﻿'), s_documentOptions);
		}
		catch (JsonException exception)
		{
			throw new LanguageFormatException("(document)", $"The manifest is not valid JSON: {exception.Message}", exception);
		}
	}

	private static JsonElement? Elements(string name, JsonElement owner)
	{
		if (!owner.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
			return null;

		if (value.ValueKind != JsonValueKind.Array)
			throw Malformed(name, "an array");

		return value;
	}

	private static string? ReadText(JsonElement owner, string name, string ownerPath)
	{
		if (!owner.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
			return null;

		if (value.ValueKind != JsonValueKind.String)
			throw Malformed($"{ownerPath}.{name}", "a string");

		return value.GetString();
	}

	private static List<string> ReadStrings(JsonElement owner, string name, string ownerPath)
	{
		List<string> strings = [];

		if (!owner.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
			return strings;

		if (value.ValueKind != JsonValueKind.Array)
			throw Malformed($"{ownerPath}.{name}", "an array of strings");

		int index = 0;

		foreach (JsonElement item in value.EnumerateArray())
		{
			if (item.ValueKind != JsonValueKind.String)
				throw Malformed($"{ownerPath}.{name}[{index}]", "a string");

			strings.Add(item.GetString() ?? string.Empty);
			index++;
		}

		return strings;
	}

	private static Regex CompileFirstLine(string pattern, string path)
	{
		try
		{
			return new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
		}
		catch (ArgumentException exception)
		{
			throw new LanguageFormatException(
				path,
				$"The manifest member '{path}' is not a regular expression that .NET accepts: {exception.Message}",
				exception
			);
		}
	}

	private static string Resolve(string baseDirectory, string relativePath, string member)
	{
		try
		{
			return Path.GetFullPath(Path.Combine(baseDirectory, relativePath));
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
		{
			throw new LanguageFormatException(member, $"The manifest member '{member}' is not a valid path: {exception.Message}", exception);
		}
	}

	private static void ValidateObject(JsonElement element, string path)
	{
		if (element.ValueKind != JsonValueKind.Object)
			throw Malformed(path, "an object");
	}

	private static LanguageFormatException Malformed(string path, string expected)
		=> new(path, $"The manifest member '{path}' must be {expected}.");
}
