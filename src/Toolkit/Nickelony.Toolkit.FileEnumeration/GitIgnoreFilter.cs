using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>
/// Decides which files and folders below a root folder the <c>.gitignore</c> files of the root
/// and of its subfolders exclude.
/// </summary>
/// <remarks>
/// <para>
/// The filter reads each <c>.gitignore</c> through an <see cref="IFileTreeFileSystem"/> when the first entry
/// below its folder is asked about, and keeps it for its lifetime. It follows the pattern format of Git:
/// </para>
/// <list type="bullet">
/// <item><description>A blank line and a line that starts with <c>#</c> are skipped.</description></item>
/// <item>
/// <description>
/// A pattern with a slash before its last name, or at its start, is anchored at the folder of its file.
/// Any other pattern matches the name of an entry at any depth below that folder.
/// </description>
/// </item>
/// <item>
/// <description>
/// A trailing slash limits a pattern to folders, and <c>*</c>, <c>?</c>, <c>[set]</c>, <c>**</c> and a backslash escape
/// work as Git reads them.
/// </description>
/// </item>
/// <item>
/// <description>
/// A later pattern overrides an earlier one, a deeper <c>.gitignore</c> overrides a shallower one, and a leading
/// <c>!</c> includes what an earlier pattern excluded.
/// </description>
/// </item>
/// <item>
/// <description>An excluded folder excludes everything below it, whatever a pattern includes again.</description>
/// </item>
/// <item>
/// <description>
/// An entry named <c>.git</c> is always excluded at any depth, because Git never tracks its own folder, and no pattern
/// includes it again.
/// </description>
/// </item>
/// <item>
/// <description>
/// The patterns of <c>.git/info/exclude</c>, of the global ignore file and of a <c>.gitignore</c> above the root
/// are not read, and a POSIX class such as <c>[[:alpha:]]</c> is not supported.
/// </description>
/// </item>
/// </list>
/// <para>
/// The filter caches what it reads and is safe to share across threads, so each <c>.gitignore</c>
/// is read once however many threads ask. It does not see a later change of a <c>.gitignore</c>, so create one filter
/// for each walk or each batch of changes.
/// </para>
/// </remarks>
public sealed class GitIgnoreFilter
{
	private const string AnyDepthSegment = "**";
	private const string GitFolderName = ".git";

	private readonly string _rootFolderPath;
	private readonly IFileTreeFileSystem _fileSystem;
	private readonly LocalPathComparisonPolicy _pathComparison;

	// Guards both caches and the reads that fill them.
	private readonly object _cacheLock = new();
	private readonly Dictionary<string, RuleSet[]> _ruleSetsByFolder;
	private readonly Dictionary<string, bool> _excludedByFolder;

	/// <summary>
	/// Creates a filter for the <c>.gitignore</c> files of <paramref name="rootFolderPath"/> and of its subfolders,
	/// which <paramref name="fileSystem"/> reads.
	/// </summary>
	/// <param name="rootFolderPath">The root folder, as a normalized absolute path.</param>
	/// <param name="fileSystem">Reads the <c>.gitignore</c> files.</param>
	/// <param name="pathComparison">
	/// The comparison that decides whether casing matters and which paths lie below the root.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/> or <paramref name="fileSystem"/> is <see langword="null"/>.
	/// </exception>
	public GitIgnoreFilter(string rootFolderPath, IFileTreeFileSystem fileSystem, LocalPathComparisonPolicy pathComparison)
	{
		ArgumentNullException.ThrowIfNull(rootFolderPath);
		ArgumentNullException.ThrowIfNull(fileSystem);

		_rootFolderPath = rootFolderPath;
		_fileSystem = fileSystem;
		_pathComparison = pathComparison;
		_ruleSetsByFolder = new Dictionary<string, RuleSet[]>(pathComparison.Comparer);
		_excludedByFolder = new Dictionary<string, bool>(pathComparison.Comparer);
	}

	/// <summary>The name of the file that holds the patterns of a folder.</summary>
	public static string FileName { get; } = ".gitignore";

	/// <summary>Tells whether a file or a folder is excluded, itself or by a folder above it.</summary>
	/// <param name="path">The full path of the entry, in the same form as the root.</param>
	/// <param name="isDirectory"><see langword="true"/> when the entry is a folder.</param>
	/// <returns>
	/// <see langword="true"/> when the entry is excluded; <see langword="false"/> when it is included or lies
	/// outside the root.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	public bool Excludes(string path, bool isDirectory)
	{
		ArgumentNullException.ThrowIfNull(path);

		if (
			!LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: path,
				normalizedFolder: _rootFolderPath,
				pathComparison: _pathComparison,
				out string relativePath
			)
			|| relativePath.Length == 0
		)
		{
			return false;
		}

		string? parent = Path.GetDirectoryName(path);

		// The first caller that needs a folder reads its .gitignore, and the other callers wait for that read.
		lock (_cacheLock)
			return parent is not null && (IsFolderExcluded(parent) || Evaluate(path, parent, relativePath, isDirectory));
	}

	private bool IsFolderExcluded(string folder)
	{
		if (_pathComparison.Comparer.Equals(folder, _rootFolderPath) || folder.Length <= _rootFolderPath.Length)
			return false;

		if (_excludedByFolder.TryGetValue(folder, out bool known))
			return known;

		string? parent = Path.GetDirectoryName(folder);

		bool excluded =
			parent is not null
			&& LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: folder,
				normalizedFolder: _rootFolderPath,
				pathComparison: _pathComparison,
				out string relativePath
			)
			&& (IsFolderExcluded(parent) || Evaluate(path: folder, parent, relativePath, isDirectory: true));

		_excludedByFolder[folder] = excluded;

		return excluded;
	}

	// The last pattern that matches decides, from the shallowest .gitignore to the deepest one, so a deeper file overrides a shallower one.
	private bool Evaluate(string path, string parent, string relativePath, bool isDirectory)
	{
		string name = Path.GetFileName(path);

		if (string.Equals(name, GitFolderName, _pathComparison.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
			return true;

		bool excluded = false;

		foreach (RuleSet set in RuleSetsOf(parent))
		{
			string relativeToSet = set.BasePath.Length == 0 ? relativePath : relativePath[(set.BasePath.Length + 1)..];

			foreach (IgnoreRule pattern in set.Patterns)
			{
				if (pattern.Matches(name, relativePath: relativeToSet, isDirectory, ignoreCase: _pathComparison.IgnoreCase))
					excluded = !pattern.IsNegated;
			}
		}

		return excluded;
	}

	private RuleSet[] RuleSetsOf(string folder)
	{
		if (_ruleSetsByFolder.TryGetValue(folder, out RuleSet[]? known))
			return known;

		RuleSet[] inherited = [];
		string basePath = string.Empty;

		if (!_pathComparison.Comparer.Equals(folder, _rootFolderPath))
		{
			string? parent = Path.GetDirectoryName(folder);

			if (
				parent is null
				|| !LocalPath.TryGetRelativePathWithSlashes(
					normalizedPath: folder,
					normalizedFolder: _rootFolderPath,
					pathComparison: _pathComparison,
					relativePath: out basePath
				)
			)
			{
				return _ruleSetsByFolder[folder] = [];
			}

			inherited = RuleSetsOf(parent);
		}

		RuleSet[] sets = inherited;

		if (_fileSystem.ReadText(Path.Combine(folder, FileName)) is { } text && IgnoreRule.ParseAll(text) is { Length: > 0 } patterns)
			sets = [.. inherited, new RuleSet(basePath, patterns)];

		return _ruleSetsByFolder[folder] = sets;
	}

	private sealed record RuleSet(string BasePath, IgnoreRule[] Patterns);

	private sealed class IgnoreRule
	{
		private readonly string[] _segments;

		private readonly bool _isAnchored;
		private readonly bool _isDirectoryOnly;

		private IgnoreRule(string[] segments, bool isAnchored, bool isDirectoryOnly, bool isNegated)
		{
			_segments = segments;
			_isAnchored = isAnchored;
			_isDirectoryOnly = isDirectoryOnly;

			IsNegated = isNegated;
		}

		internal bool IsNegated { get; }

		internal static IgnoreRule[] ParseAll(string text)
		{
			List<IgnoreRule> patterns = [];

			foreach (string line in text.Split('\n'))
			{
				if (Parse(line.TrimEnd('\r')) is { } pattern)
					patterns.Add(pattern);
			}

			return [.. patterns];
		}

		internal bool Matches(string name, string relativePath, bool isDirectory, bool ignoreCase)
		{
			if (_isDirectoryOnly && !isDirectory)
				return false;

			return _isAnchored
				? MatchesFrom(segments: _segments, index: 0, path: relativePath, ignoreCase)
				: GlobMatches(_segments[0], name, ignoreCase);
		}

		private static IgnoreRule? Parse(string line)
		{
			if (line.Length == 0 || line[0] == '#')
				return null;

			// Trailing spaces are dropped unless a backslash escapes the last one.
			int end = line.Length;

			while (end > 0 && line[end - 1] == ' ' && !(end >= 2 && line[end - 2] == '\\'))
				end--;

			string text = line[..end];
			bool isNegated = text.StartsWith('!');

			if (isNegated)
				text = text[1..];

			bool isDirectoryOnly = text.EndsWith('/');

			if (isDirectoryOnly)
				text = text.TrimEnd('/');

			bool hasLeadingSlash = text.StartsWith('/');

			string[] segments = CollapseAnyDepth(text.Split('/', StringSplitOptions.RemoveEmptyEntries));

			if (segments.Length == 0)
				return null;

			bool isAnchored = hasLeadingSlash || segments.Length > 1 || segments[0] == AnyDepthSegment;

			return new IgnoreRule(segments, isAnchored, isDirectoryOnly, isNegated);
		}

		private static string[] CollapseAnyDepth(string[] segments)
		{
			List<string> collapsed = new(segments.Length);

			foreach (string segment in segments)
			{
				if (segment == AnyDepthSegment && collapsed.Count > 0 && collapsed[^1] == AnyDepthSegment)
					continue;

				collapsed.Add(segment);
			}

			return [.. collapsed];
		}

		// A segment of ** matches zero or more folders, and a trailing ** matches whatever lies inside the folder before it, not the folder itself.
		private static bool MatchesFrom(string[] segments, int index, ReadOnlySpan<char> path, bool ignoreCase)
		{
			if (index == segments.Length)
				return path.IsEmpty;

			if (segments[index] == AnyDepthSegment)
			{
				if (index == segments.Length - 1)
					return !path.IsEmpty;

				ReadOnlySpan<char> rest = path;

				while (true)
				{
					if (MatchesFrom(segments, index: index + 1, path: rest, ignoreCase))
						return true;

					if (rest.IsEmpty)
						return false;

					rest = AfterFirstSegment(rest);
				}
			}

			if (path.IsEmpty)
				return false;

			int separator = path.IndexOf('/');
			ReadOnlySpan<char> segment = separator < 0 ? path : path[..separator];

			return GlobMatches(segments[index], segment, ignoreCase)
				&& MatchesFrom(segments, index: index + 1, path: AfterFirstSegment(path), ignoreCase);
		}

		private static ReadOnlySpan<char> AfterFirstSegment(ReadOnlySpan<char> path)
		{
			int separator = path.IndexOf('/');
			return separator < 0 ? [] : path[(separator + 1)..];
		}

		// Matches one name against a glob of *, ?, [set] and backslash escapes, backing up to the last * when a literal fails.
		private static bool GlobMatches(string glob, ReadOnlySpan<char> text, bool ignoreCase)
		{
			int globIndex = 0;
			int textIndex = 0;
			int starIndex = -1;
			int starText = 0;

			while (textIndex < text.Length)
			{
				if (globIndex < glob.Length && glob[globIndex] == '*')
				{
					starIndex = globIndex++;
					starText = textIndex;

					continue;
				}

				int next = globIndex;

				if (globIndex < glob.Length && MatchesAtom(glob, index: ref next, character: text[textIndex], ignoreCase))
				{
					globIndex = next;
					textIndex++;

					continue;
				}

				if (starIndex < 0)
					return false;

				globIndex = starIndex + 1;
				textIndex = ++starText;
			}

			while (globIndex < glob.Length && glob[globIndex] == '*')
				globIndex++;

			return globIndex == glob.Length;
		}

		// Reads the atom of the glob at the index, moves the index past it, and tells whether the character matches it.
		private static bool MatchesAtom(string glob, ref int index, char character, bool ignoreCase)
		{
			char atom = glob[index++];

			switch (atom)
			{
				case '?':
					return true;

				case '\\' when index < glob.Length:
					return CharactersEqual(glob[index++], character, ignoreCase);

				case '[':
					int close = FindSetEnd(glob, index);

					if (close < 0)
						return CharactersEqual(atom, character, ignoreCase);

					bool matches = SetContains(glob.AsSpan(index, close - index), character, ignoreCase);

					index = close + 1;

					return matches;

				default:
					return CharactersEqual(atom, character, ignoreCase);
			}
		}

		// The set ends at the first ] after its first character, which may itself be ] or the ! that negates the set; -1 when the glob never closes it.
		private static int FindSetEnd(string glob, int start)
		{
			int index = start;

			if (index < glob.Length && glob[index] is '!' or '^')
				index++;

			if (index < glob.Length && glob[index] == ']')
				index++;

			while (index < glob.Length)
			{
				if (glob[index] == ']')
					return index;

				index++;
			}

			return -1;
		}

		private static bool SetContains(ReadOnlySpan<char> set, char character, bool ignoreCase)
		{
			bool isNegated = set.Length > 0 && set[0] is '!' or '^';

			if (isNegated)
				set = set[1..];

			bool found = false;

			for (int index = 0; index < set.Length && !found; index++)
			{
				if (index + 2 < set.Length && set[index + 1] == '-')
				{
					found = IsInRange(low: set[index], high: set[index + 2], character, ignoreCase);
					index += 2;
				}
				else
				{
					found = CharactersEqual(set[index], character, ignoreCase);
				}
			}

			return found != isNegated;
		}

		private static bool IsInRange(char low, char high, char character, bool ignoreCase)
		{
			if (character >= low && character <= high)
				return true;

			if (!ignoreCase)
				return false;

			char lower = char.ToLowerInvariant(character);
			char upper = char.ToUpperInvariant(character);

			return (lower >= low && lower <= high) || (upper >= low && upper <= high);
		}

		private static bool CharactersEqual(char left, char right, bool ignoreCase) =>
			left == right || (ignoreCase && char.ToUpperInvariant(left) == char.ToUpperInvariant(right));
	}
}
