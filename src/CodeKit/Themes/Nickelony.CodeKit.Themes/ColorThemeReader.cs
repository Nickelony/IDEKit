using System.Collections.ObjectModel;
using System.Text;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.TextMate;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Themes;

/// <summary>Reads a color theme file of Visual Studio Code into a <see cref="ColorTheme"/>.</summary>
/// <remarks>
/// <para>
/// The file is JSON with comments and trailing commas. Its <c>include</c> names another theme file,
/// relative to the folder of the file that names it, and the including file wins: it overrides a color
/// of the included file, and its rules come after the included rules. The reader returns the editor colors,
/// the <c>tokenColors</c> and the <c>semanticTokenColors</c>; a key of <c>colors</c> that no editor surface reads
/// is ignored and logged once for the read.
/// </para>
/// <para>
/// The kind of the theme is the one the host passes, else the <c>type</c> of the file, else the kind that the luminance
/// of <c>editor.background</c> shows, because the light themes that Visual Studio Code ships have no <c>type</c>:
/// the editor takes the kind from the <c>uiTheme</c> of the extension that contributes the file.
/// </para>
/// <para>
/// A file that is not valid JSON, a member of the wrong shape and an include that cannot be read end the read
/// with a <see cref="ColorThemeIssue"/> that holds the place of the fault. A reader is safe to share between threads.
/// </para>
/// </remarks>
public sealed partial class ColorThemeReader
{
	private const int MaxIncludeDepth = 16;

	private const int MaxLoggedColorKeys = 20;

	// The 5000 block belongs to the Themes package.
	[LoggerMessage(
		EventId = 5000,
		EventName = "UnmappedColors",
		Level = LogLevel.Information,
		Message = "The color theme '{Theme}' sets {Count} colors that no editor surface reads, and the reader ignores them: {Keys}."
	)]
	private static partial void LogUnmappedColors(ILogger logger, string theme, int count, string keys);

	private static readonly StringComparer s_pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

	private readonly ILogger? _logger;
	private readonly ThemeDocumentReader _documentReader;

	/// <param name="logger">
	/// An optional logger that reports the keys of a file that no surface reads, and the entries the reader cannot use.
	/// </param>
	public ColorThemeReader(ILogger? logger = null)
	{
		_logger = logger;
		_documentReader = new ThemeDocumentReader(logger);
	}

	/// <summary>Reads a theme file and the files its <c>include</c> chain names.</summary>
	/// <param name="path">The path of the theme file.</param>
	/// <param name="kind">
	/// The kind that the host knows, such as the one the <c>uiTheme</c> of the contributing extension names;
	/// <see langword="null"/> takes the <c>type</c> of the file, or the kind of its background when it has none.
	/// </param>
	/// <returns>
	/// The theme, or the issue that stopped the read; a file that cannot be read is an issue at line 1, column 1.
	/// </returns>
	public ColorThemeReadResult ReadFile(string path, ColorThemeKind? kind = null)
	{
		ArgumentNullException.ThrowIfNull(path);

		string fullPath = Path.GetFullPath(path);

		try
		{
			byte[] utf8;

			try
			{
				utf8 = ReadUtf8(fullPath);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				throw new ColorThemeFormatException(
					new ColorThemeIssue(Message: $"The file cannot be read: {exception.Message}", FilePath: fullPath, LineNumber: 1, ColumnNumber: 1)
				);
			}

			HashSet<string> chain = new(s_pathComparer) { fullPath };
			ThemeDocument document = Load(file: new ThemeFile(utf8, fullPath), directory: Path.GetDirectoryName(fullPath), chain, depth: 0);

			return Complete(document, hostKind: kind, fallbackName: Path.GetFileNameWithoutExtension(fullPath), description: fullPath);
		}
		catch (ColorThemeFormatException exception)
		{
			return new ColorThemeReadResult(theme: null, exception.Issue);
		}
	}

	/// <summary>Reads theme text that is not in a file.</summary>
	/// <param name="json">The text of the theme file.</param>
	/// <param name="includeDirectory">
	/// The folder that an <c>include</c> of the text
	/// is relative to, or <see langword="null"/> when the text has none, which makes an include an issue.
	/// </param>
	/// <param name="kind">
	/// The kind that the host knows, such as the one the <c>uiTheme</c> of the contributing extension names;
	/// <see langword="null"/> takes the <c>type</c> of the text, or the kind of its background when it has none.
	/// </param>
	/// <returns>The theme, or the issue that stopped the read.</returns>
	public ColorThemeReadResult Read(string json, string? includeDirectory = null, ColorThemeKind? kind = null)
	{
		ArgumentNullException.ThrowIfNull(json);

		try
		{
			ThemeDocument document = Load(
				file: new ThemeFile(Encoding.UTF8.GetBytes(json), FilePath: null),
				directory: includeDirectory,
				chain: new HashSet<string>(s_pathComparer),
				depth: 0
			);

			return Complete(document, hostKind: kind, fallbackName: string.Empty, description: "(text)");
		}
		catch (ColorThemeFormatException exception)
		{
			return new ColorThemeReadResult(theme: null, exception.Issue);
		}
	}

	private static byte[] ReadUtf8(string path)
	{
		byte[] bytes = File.ReadAllBytes(path);

		// The reader of JSON rejects a byte order mark, which editors on Windows write.
		return bytes is [0xEF, 0xBB, 0xBF, ..] ? bytes[3..] : bytes;
	}

	private ThemeDocument Load(ThemeFile file, string? directory, HashSet<string> chain, int depth)
	{
		ThemeJsonNode root = ThemeJsonParser.Parse(file.Utf8, file.FilePath);

		if (root.Kind != ThemeJsonKind.Object)
			throw file.Fail(root.Offset, "A color theme file holds one JSON object.");

		ThemeDocument own = _documentReader.Read(root, file);

		if (root.FindEntry("include") is not { Value: var include })
			return own;

		if (include.Kind != ThemeJsonKind.String || string.IsNullOrWhiteSpace(include.Text))
			throw file.Fail(include.Offset, "The member 'include' must be the path of a theme file.");

		if (directory is null)
			throw file.Fail(include.Offset, "The theme names an include, but a theme read from text has no folder to resolve it in.");

		if (depth >= MaxIncludeDepth)
			throw file.Fail(include.Offset, "The includes nest too deeply.");

		string includedPath = Path.GetFullPath(include.Text, directory);

		if (!chain.Add(includedPath))
			throw file.Fail(include.Offset, $"The include '{include.Text}' leads back to a file that is being read.");

		byte[] utf8;

		try
		{
			utf8 = ReadUtf8(includedPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw file.Fail(include.Offset, $"The included file '{include.Text}' cannot be read: {exception.Message}");
		}

		ThemeDocument included = Load(
			file: new ThemeFile(utf8, includedPath),
			directory: Path.GetDirectoryName(includedPath),
			chain,
			depth: depth + 1
		);

		chain.Remove(includedPath);

		return ThemeDocument.Merge(included, own);
	}

	private ColorThemeReadResult Complete(ThemeDocument document, ColorThemeKind? hostKind, string fallbackName, string description)
	{
		Dictionary<string, ArgbColor> fileColors = new(document.Colors.Count, StringComparer.Ordinal);
		List<string> unmapped = [];

		foreach ((string key, string text) in document.Colors)
		{
			if (!EditorColorMap.IsMapped(key))
				unmapped.Add(key);
			else if (TextMateColorParser.TryParse(text, out ArgbColor color))
				fileColors[key] = color;
			else
				_documentReader.LogIgnored("color", key, description);
		}

		if (unmapped.Count > 0 && _logger is not null)
		{
			unmapped.Sort(StringComparer.Ordinal);
			string keys = string.Join(", ", unmapped.Take(MaxLoggedColorKeys)) + (unmapped.Count > MaxLoggedColorKeys ? ", ..." : string.Empty);

			LogUnmappedColors(logger: _logger, theme: description, count: unmapped.Count, keys);
		}

		ColorThemeKind kind = hostKind ?? document.Kind ?? EditorColorMap.InferKind(fileColors);

		var theme = new ColorTheme(
			Name: document.Name ?? fallbackName,
			kind,
			TokenTheme: new TextMateTokenTheme { Rules = document.TokenRules },
			SemanticStyles: new SemanticTokenStyleSet(document.SemanticRules),
			Colors: new ReadOnlyDictionary<string, ArgbColor>(EditorColorMap.Resolve(fileColors, kind))
		);

		return new ColorThemeReadResult(theme, issue: null);
	}
}
