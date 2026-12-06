using System.Text.RegularExpressions;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Output;

/// <summary>
/// Finds the links in a line of output: web addresses, and the files that a compiler message, a stack frame
/// or a path names.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A file is named by a compiler message <c>File.cs(12,5): error</c>,
/// a .NET stack frame <c>at X in /path/File.cs:line 12</c>, the <c>path:line:column</c> of a compiler,
/// a linter or an interpreter, or a path alone. A line and a column are one-based
/// as the tool printed them, and the target holds them zero-based, counting UTF-16 code units as the tool did.
/// </description>
/// </item>
/// <item>
/// <description>
/// A path is a link only to a file that exists, found as written
/// or below the first of <see cref="OutputLinkScannerOptions.Folders"/> that holds it; the <c>/_/</c> prefix
/// that a deterministic build gives the source root counts as relative. A UNC path is tested only when its host
/// is in <see cref="OutputLinkScannerOptions.AllowedUncHosts"/>, and a device path never is.
/// </description>
/// </item>
/// <item>
/// <description>
/// A path alone is a rooted path, or a relative path with a directory separator and a file extension, so a bare
/// <c>Game.cs</c> is no link. Only a stack frame may name a path with a space in it. Punctuation that ends a sentence
/// or closes a bracket after a path alone or a web address stays outside the link.
/// </description>
/// </item>
/// <item>
/// <description>
/// A link never overlaps another: the web address wins over a path inside it, then the stack frame,
/// the compiler message, the <c>path:line</c> form and the path alone. The scanner holds no state, so one instance
/// serves every thread.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class OutputLinkScanner
{
	private const int MatchTimeoutMilliseconds = 200;

	private static readonly char[] s_trailingPunctuation = ['.', ',', ';', ':', '!', '?', ')', ']', '}', '\'', '"'];

	private readonly IReadOnlyList<string> _folders;
	private readonly IReadOnlyList<string> _allowedUncHosts;

	private readonly Func<string, bool> _fileExists;
	private readonly int _maxLineCharacters;

	/// <param name="options">
	/// The folders, the allowed UNC hosts, the file test and the line limit,
	/// or <see langword="null"/> for <see cref="OutputLinkScannerOptions.Default"/>.
	/// </param>
	public OutputLinkScanner(OutputLinkScannerOptions? options = null)
	{
		options ??= OutputLinkScannerOptions.Default;

		_folders = options.Folders;
		_allowedUncHosts = options.AllowedUncHosts;
		_fileExists = options.FileExists ?? File.Exists;
		_maxLineCharacters = options.MaxLineCharacters;
	}

	/// <summary>Finds the links in one line of output.</summary>
	/// <param name="line">The text of the line, without its line terminator.</param>
	/// <returns>The links in the order they start; empty for a line with none and for a line over the limit.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	public IReadOnlyList<OutputLink> Scan(string line)
	{
		ArgumentNullException.ThrowIfNull(line);

		if (line.Length == 0 || line.Length > _maxLineCharacters)
			return [];

		List<OutputLink> links = [];

		try
		{
			foreach (Match match in WebAddress().Matches(line))
			{
				string text = match.Value.TrimEnd(s_trailingPunctuation);

				if (Uri.TryCreate(text, UriKind.Absolute, out Uri? address) && text.Length > 0)
					links.Add(new OutputLink(new TextRange(match.Index, text.Length), new OutputWebTarget(address)));
			}

			AddFiles(links, StackFrame().Matches(line), trimsPunctuation: false);
			AddFiles(links, CompilerMessage().Matches(line), trimsPunctuation: false);
			AddFiles(links, PathWithPlace().Matches(line), trimsPunctuation: false);
			AddFiles(links, PathAlone().Matches(line), trimsPunctuation: true);
		}
		catch (RegexMatchTimeoutException)
		{
			// A line that defeats the patterns keeps the links found before it, and the rest of the line has none.
		}

		links.Sort(static (first, second) => first.Range.Offset.CompareTo(second.Range.Offset));
		return links;
	}

	private void AddFiles(List<OutputLink> links, MatchCollection matches, bool trimsPunctuation)
	{
		foreach (Match match in matches)
		{
			Group path = match.Groups["path"];
			string written = trimsPunctuation ? path.Value.TrimEnd(s_trailingPunctuation) : path.Value;

			// The link starts at the path, so the "in" of a stack frame stays outside it, and it ends with the place that follows the path.
			int end = trimsPunctuation ? path.Index + written.Length : match.Index + match.Length;

			// A text that another link covers is not tested on disk, so the path inside a web address never reaches the file system.
			if (Overlaps(links, path.Index, end) || Resolve(written) is not { } documentUri)
				continue;

			TextPosition? position = null;

			if (match.Groups["line"].Success && int.TryParse(match.Groups["line"].Value, out int lineNumber))
			{
				int character = match.Groups["col"].Success && int.TryParse(match.Groups["col"].Value, out int columnNumber) ? Math.Max(0, columnNumber - 1) : 0;
				position = new TextPosition(Math.Max(0, lineNumber - 1), character);
			}

			links.Add(new OutputLink(new TextRange(path.Index, end - path.Index), new OutputFileTarget(documentUri, position)));
		}
	}

	private static bool Overlaps(List<OutputLink> links, int start, int end) =>
		links.Exists(link => start < link.Range.EndOffset && link.Range.Offset < end);

	private DocumentUri? Resolve(string written)
	{
		string path = written.Trim();

		bool isSourceRootRelative = path.StartsWith("/_/", StringComparison.Ordinal);

		if (isSourceRootRelative)
			path = path[3..];

		if (path.Length == 0 || IsBlockedNetworkPath(path))
			return null;

		IEnumerable<string> candidates =
			!isSourceRootRelative && Path.IsPathRooted(path) ? [path] : _folders.Select(folder => Path.Combine(folder, path));

		foreach (string candidate in candidates)
		{
			if (LocalPath.TryNormalize(candidate, out string normalized) && _fileExists(normalized))
				return DocumentUri.FromLocalPath(normalized);
		}

		return null;
	}

	// A path that starts with two separators of either kind names a network host, and one that continues with "." or "?" names a device.
	// The NT spelling of a device path reaches the same redirector, and LocalPath rejects it, so it is never a link.
	private bool IsBlockedNetworkPath(string path)
	{
		// The tests read the spelling of the output, not what the platform makes of it, so the answer is the same on every platform, and the
		// file test never reaches a host that nobody allowed.
		if (path.Length >= 4 && IsSeparator(path[0]) && path[1] == '?' && path[2] == '?' && IsSeparator(path[3]))
			return true;

		if (path.Length < 2 || !IsSeparator(path[0]) || !IsSeparator(path[1]))
			return false;

		ReadOnlySpan<char> rest = path.AsSpan(2);
		ReadOnlySpan<char> host = TakeSegment(ref rest);

		if (host is "." or "?")
		{
			bool isUnc = host is "?" && TakeSegment(ref rest).Equals("UNC", StringComparison.OrdinalIgnoreCase);

			if (!isUnc)
				return true;

			host = TakeSegment(ref rest);
		}

		foreach (string allowed in _allowedUncHosts)
		{
			if (host.Equals(allowed, StringComparison.OrdinalIgnoreCase))
				return false;
		}

		return true;
	}

	private static ReadOnlySpan<char> TakeSegment(ref ReadOnlySpan<char> rest)
	{
		int end = rest.IndexOfAny('\\', '/');

		if (end < 0)
			end = rest.Length;

		ReadOnlySpan<char> segment = rest[..end];
		rest = rest[Math.Min(end + 1, rest.Length)..];

		return segment;
	}

	private static bool IsSeparator(char character) => character is '\\' or '/';

	[GeneratedRegex("""https?://[^\s<>"'`]+""", RegexOptions.CultureInvariant, MatchTimeoutMilliseconds)]
	private static partial Regex WebAddress();

	[GeneratedRegex(@"\bin (?<path>(?:[A-Za-z]:)?[^\r\n]+?):line (?<line>\d+)", RegexOptions.CultureInvariant, MatchTimeoutMilliseconds)]
	private static partial Regex StackFrame();

	[GeneratedRegex(
		"""(?<path>(?:[A-Za-z]:)?[^\s:*?"<>|()]+?)\((?<line>\d+)(?:,(?<col>\d+))?(?:-\d+(?:,\d+)?|,\d+,\d+)?\)(?=:|\s|$)""",
		RegexOptions.CultureInvariant,
		MatchTimeoutMilliseconds
	)]
	private static partial Regex CompilerMessage();

	[GeneratedRegex(
		"""(?<path>(?:[A-Za-z]:)?[^\s:*?"<>|()]*\.[A-Za-z0-9_]+):(?<line>\d+)(?::(?<col>\d+))?(?=[:\s]|$)""",
		RegexOptions.CultureInvariant,
		MatchTimeoutMilliseconds
	)]
	private static partial Regex PathWithPlace();

	// A rooted path, or a relative one that holds a directory separator and ends in an extension, that follows a space, a quote or an opening bracket.
	[GeneratedRegex(
		"""(?<path>(?:[A-Za-z]:[\\/]|[\\/])[^\s:*?"<>|]+|(?<![^\s"'(\[<=])[^\s:*?"<>|()]+[\\/][^\s:*?"<>|()]*\.[A-Za-z0-9_]+)""",
		RegexOptions.CultureInvariant,
		MatchTimeoutMilliseconds
	)]
	private static partial Regex PathAlone();
}
