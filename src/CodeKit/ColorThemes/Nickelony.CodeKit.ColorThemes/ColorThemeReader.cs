using System.Collections.ObjectModel;
using System.Text;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.TextMate;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.ColorThemes;

/// <summary>Reads a color theme file of Visual Studio Code into a <see cref="ColorTheme"/>.</summary>
/// <remarks>
/// <para>
/// The file is JSON with comments and trailing commas. Its <c>include</c> names another theme file,
/// relative to the folder of the file that names it, and the including file wins: it overrides a color
/// of the included file, and its rules come after the included rules.
/// </para>
/// <para>
/// The reader returns the editor colors, the <c>tokenColors</c> and the <c>semanticTokenColors</c>.
/// A key of <c>colors</c> that no editor surface reads is left out of <see cref="ColorTheme.EditorColors"/> and logged
/// once for the read, and it stays in <see cref="ColorTheme.WorkbenchColors"/>, which holds every color of the file,
/// after the includes are merged, keyed as the file writes it and with its alpha, for a host that themes its own
/// shell from the same file.
/// </para>
/// <para>
/// A file that is not valid JSON, a member of the wrong shape and an include that cannot be read end the read
/// with a <see cref="ColorThemeIssue"/> that holds the place of the fault, and that carries the exception of a file
/// that cannot be read. A reader is safe to share between threads.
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
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="path"/> is empty, or is no valid path.</exception>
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
				throw new ColorThemeFormatException(CreateUnreadableIssue(fullPath, exception));
			}

			HashSet<string> chain = new(s_pathComparer) { fullPath };
			ThemeDocument document = ReadDocument(file: new ThemeFile(utf8, fullPath), baseDirectory: Path.GetDirectoryName(fullPath), chain, depth: 0);

			return Complete(document, hostKind: kind, fallbackName: Path.GetFileNameWithoutExtension(fullPath), description: fullPath);
		}
		catch (ColorThemeFormatException exception)
		{
			return new ColorThemeReadResult(theme: null, exception.Issue);
		}
	}

	/// <summary>Reads a theme file and the files its <c>include</c> chain names, without blocking the caller on the file reads.</summary>
	/// <param name="path">The path of the theme file.</param>
	/// <param name="kind">
	/// The kind that the host knows, such as the one the <c>uiTheme</c> of the contributing extension names;
	/// <see langword="null"/> takes the <c>type</c> of the file, or the kind of its background when it has none.
	/// </param>
	/// <param name="cancellationToken">A token that stops the read between and during the file reads.</param>
	/// <returns>
	/// The theme, or the issue that stopped the read, as <see cref="ReadFile"/> returns it.
	/// </returns>
	/// <remarks>
	/// The file reads are asynchronous and the parsing is synchronous: it runs on the thread that completes a read, which is a
	/// pool thread after a read that completes asynchronously.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="path"/> is empty, or is no valid path.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task<ColorThemeReadResult> ReadFileAsync(string path, ColorThemeKind? kind = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(path);

		string fullPath = Path.GetFullPath(path);

		try
		{
			byte[] utf8;

			try
			{
				utf8 = await ReadUtf8Async(fullPath, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				throw new ColorThemeFormatException(CreateUnreadableIssue(fullPath, exception));
			}

			HashSet<string> chain = new(s_pathComparer) { fullPath };

			ThemeDocument document = await ReadDocumentAsync(
					file: new ThemeFile(utf8, fullPath),
					baseDirectory: Path.GetDirectoryName(fullPath),
					chain,
					depth: 0,
					cancellationToken
				)
				.ConfigureAwait(false);

			return Complete(document, hostKind: kind, fallbackName: Path.GetFileNameWithoutExtension(fullPath), description: fullPath);
		}
		catch (ColorThemeFormatException exception)
		{
			return new ColorThemeReadResult(theme: null, exception.Issue);
		}
	}

	/// <summary>Reads theme text that is not in a file.</summary>
	/// <param name="json">The text of the theme file.</param>
	/// <param name="baseDirectory">
	/// The folder that an <c>include</c> of the text
	/// is relative to, or <see langword="null"/> when the text has none, which makes an include an issue.
	/// </param>
	/// <param name="kind">
	/// The kind that the host knows, such as the one the <c>uiTheme</c> of the contributing extension names;
	/// <see langword="null"/> takes the <c>type</c> of the text, or the kind of its background when it has none.
	/// </param>
	/// <returns>The theme, or the issue that stopped the read.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The text names an <c>include</c> and <paramref name="baseDirectory"/> is not a fully qualified path.
	/// An include that is no valid path, such as one with a null character, is an issue at the include instead.
	/// </exception>
	public ColorThemeReadResult Read(string json, string? baseDirectory = null, ColorThemeKind? kind = null)
	{
		ArgumentNullException.ThrowIfNull(json);

		try
		{
			ThemeDocument document = ReadDocument(
				file: new ThemeFile(Encoding.UTF8.GetBytes(json), FilePath: null),
				baseDirectory: baseDirectory,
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

	private static ColorThemeIssue CreateUnreadableIssue(string fullPath, Exception exception)
		=> new(Message: $"The file cannot be read: {exception.Message}", FilePath: fullPath, LineNumber: 1, ColumnNumber: 1) { Exception = exception };

	private static byte[] ReadUtf8(string path) => StripByteOrderMark(File.ReadAllBytes(path));

	private static async Task<byte[]> ReadUtf8Async(string path, CancellationToken cancellationToken)
		=> StripByteOrderMark(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false));

	// The reader of JSON rejects a byte order mark, which editors on Windows write.
	private static byte[] StripByteOrderMark(byte[] bytes) => bytes is [0xEF, 0xBB, 0xBF, ..] ? bytes[3..] : bytes;

	private ThemeDocument ReadDocument(ThemeFile file, string? baseDirectory, HashSet<string> chain, int depth)
	{
		(ThemeDocument own, ThemeJsonNode? include) = ReadOwn(file);

		if (include is null)
			return own;

		string includedPath = ResolveInclude(file, include, baseDirectory, chain, depth);
		byte[] utf8;

		try
		{
			utf8 = ReadUtf8(includedPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw CreateUnreadableIncludeFault(file, include, exception);
		}

		ThemeDocument included = ReadDocument(
			file: new ThemeFile(utf8, includedPath),
			baseDirectory: Path.GetDirectoryName(includedPath),
			chain,
			depth: depth + 1
		);

		chain.Remove(includedPath);

		return ThemeDocument.Merge(included, own);
	}

	private async Task<ThemeDocument> ReadDocumentAsync(
		ThemeFile file,
		string? baseDirectory,
		HashSet<string> chain,
		int depth,
		CancellationToken cancellationToken
	)
	{
		(ThemeDocument own, ThemeJsonNode? include) = ReadOwn(file);

		if (include is null)
			return own;

		string includedPath = ResolveInclude(file, include, baseDirectory, chain, depth);
		byte[] utf8;

		try
		{
			utf8 = await ReadUtf8Async(includedPath, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			throw CreateUnreadableIncludeFault(file, include, exception);
		}

		ThemeDocument included = await ReadDocumentAsync(
				file: new ThemeFile(utf8, includedPath),
				baseDirectory: Path.GetDirectoryName(includedPath),
				chain,
				depth: depth + 1,
				cancellationToken
			)
			.ConfigureAwait(false);

		chain.Remove(includedPath);

		return ThemeDocument.Merge(included, own);
	}

	// Reads what the file itself holds and finds its include, which the caller reads next.
	private (ThemeDocument Own, ThemeJsonNode? Include) ReadOwn(ThemeFile file)
	{
		ThemeJsonNode root = ThemeJsonParser.Parse(file.Utf8, file.FilePath);

		if (root.Kind != ThemeJsonKind.Object)
			throw file.Fail(root.Offset, "A color theme file holds one JSON object.");

		ThemeDocument own = _documentReader.Read(root, file);

		return (own, root.FindEntry("include")?.Value);
	}

	// Checks the include and returns the full path of the file it names, which it adds to the chain.
	private static string ResolveInclude(ThemeFile file, ThemeJsonNode include, string? baseDirectory, HashSet<string> chain, int depth)
	{
		if (include.Kind != ThemeJsonKind.String || string.IsNullOrWhiteSpace(include.Text))
			throw file.Fail(include.Offset, "The member 'include' must be the path of a theme file.");

		if (baseDirectory is null)
			throw file.Fail(include.Offset, "The theme names an include, but a theme read from text has no folder to resolve it in.");

		if (depth >= MaxIncludeDepth)
			throw file.Fail(include.Offset, "The includes nest too deeply.");

		if (!Path.IsPathFullyQualified(baseDirectory))
			throw new ArgumentException("The folder of an include must be a fully qualified path.", nameof(baseDirectory));

		string includedPath;

		try
		{
			includedPath = Path.GetFullPath(include.Text, baseDirectory);
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
		{
			throw file.Fail(include.Offset, $"The include '{include.Text}' is not a valid path: {exception.Message}", exception);
		}

		if (!chain.Add(includedPath))
			throw file.Fail(include.Offset, $"The include '{include.Text}' leads back to a file that is being read.");

		return includedPath;
	}

	private static ColorThemeFormatException CreateUnreadableIncludeFault(ThemeFile file, ThemeJsonNode include, Exception exception)
		=> file.Fail(include.Offset, $"The included file '{include.Text}' cannot be read: {exception.Message}", exception);

	private ColorThemeReadResult Complete(ThemeDocument document, ColorThemeKind? hostKind, string fallbackName, string description)
	{
		Dictionary<string, ArgbColor> fileColors = new(document.Colors.Count, StringComparer.Ordinal);
		Dictionary<string, ArgbColor> workbenchColors = new(document.Colors.Count, StringComparer.Ordinal);
		List<string> unmapped = [];

		foreach ((string key, string text) in document.Colors)
		{
			bool isColor = TextMateColorParser.TryParse(text, out ArgbColor color);

			if (isColor)
				workbenchColors[key] = color;

			if (!EditorColorMap.IsMapped(key))
				unmapped.Add(key);
			else if (isColor)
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
			SemanticTokenStyles: new SemanticTokenStyleSet(document.SemanticRules),
			EditorColors: new ReadOnlyDictionary<string, ArgbColor>(EditorColorMap.Resolve(fileColors, kind))
		)
		{
			WorkbenchColors = new ReadOnlyDictionary<string, ArgbColor>(workbenchColors),
		};

		return new ColorThemeReadResult(theme, issue: null);
	}
}
