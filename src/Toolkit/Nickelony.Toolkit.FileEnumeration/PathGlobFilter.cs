using System.IO.Enumeration;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>
/// A list of path globs that a walk uses to leave entries out of the files and folders below a root folder, or a search
/// uses to select them.
/// </summary>
/// <remarks>
/// <para>
/// A glob without a slash is matched against the name of an entry at any depth, and a trailing slash
/// alone does not change that. A glob with a slash before its last name, or at its start, is matched segment by segment
/// against the path of an entry below the root, written with slashes: a segment matches one segment of the path
/// with the simple wildcards, and the segment <c>**</c> matches zero or more segments. A walk that leaves matches out does
/// not enter a folder that matches, and <see cref="MatchesPathOrAncestor"/> tests each folder of a path.
/// </para>
/// <para>
/// The filter is immutable, so any thread can call it.
/// </para>
/// </remarks>
public sealed class PathGlobFilter
{
	private const string AnyDepthSegment = "**";

	private readonly string[] _nameGlobs;
	private readonly string[][] _pathGlobs;
	private readonly bool _ignoreCase;

	/// <summary>
	/// Creates a filter of the entries that <paramref name="globs"/> match, with casing decided
	/// by <paramref name="pathComparison"/>.
	/// </summary>
	/// <param name="globs">The globs, in the grammar the type describes.</param>
	/// <param name="pathComparison">The comparison that decides whether casing matters.</param>
	/// <exception cref="ArgumentNullException"><paramref name="globs"/> is <see langword="null"/>.</exception>
	public PathGlobFilter(IReadOnlyList<string> globs, LocalPathComparisonPolicy pathComparison)
	{
		ArgumentNullException.ThrowIfNull(globs);

		List<string> names = [];
		List<string[]> paths = [];

		foreach (string glob in globs)
		{
			string trimmed = glob.Trim();
			string[] segments = trimmed.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);

			if (segments.Length == 0)
				continue;

			bool anchored = trimmed[0] is '/' or '\\';

			if (!anchored && segments.Length == 1 && segments[0] != AnyDepthSegment)
				names.Add(segments[0]);
			else
				paths.Add(CollapseAnyDepth(segments));
		}

		_nameGlobs = [.. names];
		_pathGlobs = [.. paths];
		_ignoreCase = pathComparison.IgnoreCase;

		PathComparison = pathComparison;
	}

	/// <summary>
	/// The comparison that decides whether casing matters, which a walk also uses to place a folder below its root.
	/// </summary>
	public LocalPathComparisonPolicy PathComparison { get; }

	/// <summary>Tells whether a glob matches one file or folder, without looking at the folders above it.</summary>
	/// <param name="relativePath">The path of the entry below the root, written with slashes.</param>
	/// <returns>
	/// <see langword="true"/> when the entry matches a glob; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="relativePath"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A glob without a slash matches the entry by its last name, and the other globs match it by the whole path. A caller
	/// that leaves matches out reads <see langword="true"/> as excluded, and one that selects reads it as included.
	/// </remarks>
	public bool Matches(string relativePath)
	{
		ArgumentNullException.ThrowIfNull(relativePath);

		return Matches(LastSegment(relativePath), relativePath);
	}

	/// <summary>Tells whether a glob matches a path itself or one of the folders above it.</summary>
	/// <param name="relativePath">The path below the root, written with slashes.</param>
	/// <returns>
	/// <see langword="true"/> when the path or one of its folders matches a glob; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="relativePath"/> is <see langword="null"/>.</exception>
	public bool MatchesPathOrAncestor(string relativePath)
	{
		ArgumentNullException.ThrowIfNull(relativePath);

		if (_nameGlobs.Length == 0 && _pathGlobs.Length == 0)
			return false;

		int start = 0;

		while (start < relativePath.Length)
		{
			int separator = relativePath.IndexOf('/', start);
			int end = separator < 0 ? relativePath.Length : separator;

			if (Matches(relativePath.AsSpan(start, end - start), relativePath.AsSpan(0, end)))
				return true;

			start = end + 1;
		}

		return false;
	}

	private static ReadOnlySpan<char> LastSegment(string relativePath)
	{
		int separator = relativePath.LastIndexOf('/');
		return relativePath.AsSpan(separator + 1);
	}

	private bool Matches(ReadOnlySpan<char> name, ReadOnlySpan<char> relativePath)
	{
		foreach (string glob in _nameGlobs)
		{
			if (FileSystemName.MatchesSimpleExpression(glob, name, _ignoreCase))
				return true;
		}

		foreach (string[] glob in _pathGlobs)
		{
			if (MatchesFrom(glob, 0, relativePath))
				return true;
		}

		return false;
	}

	// Two adjacent any-depth segments mean the same as one.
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

	// Matches the segments of the glob from one position against the rest of the path, which has no segments left when it is empty.
	private bool MatchesFrom(string[] glob, int globIndex, ReadOnlySpan<char> path)
	{
		if (globIndex == glob.Length)
			return path.IsEmpty;

		if (glob[globIndex] == AnyDepthSegment)
		{
			if (globIndex == glob.Length - 1)
				return true;

			ReadOnlySpan<char> rest = path;

			while (true)
			{
				if (MatchesFrom(glob, globIndex + 1, rest))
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

		return FileSystemName.MatchesSimpleExpression(glob[globIndex], segment, _ignoreCase)
			&& MatchesFrom(glob, globIndex + 1, AfterFirstSegment(path));
	}

	private static ReadOnlySpan<char> AfterFirstSegment(ReadOnlySpan<char> path)
	{
		int separator = path.IndexOf('/');
		return separator < 0 ? [] : path[(separator + 1)..];
	}
}
