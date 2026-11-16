using Nickelony.Toolkit.FileEnumeration;

namespace Nickelony.Lsp.Provider;

/// <summary>Matches a path against a glob pattern that a language server sent.</summary>
/// <remarks>
/// <para>
/// The matching is the shared <see cref="PathGlobFilter"/>, after the glob expands the <c>{a,b}</c>
/// alternatives of a pattern into separate globs. A pattern with a <c>[</c> character range, or with more alternatives
/// than the bound, is beyond that matching, so it accepts every path: reporting a file the server did not ask for costs
/// a notification it ignores, and withholding one it asked for leaves it stale.
/// </para>
/// <para>
/// A glob matches a candidate, which is a path with forward slashes and without a leading slash.
/// <see cref="CandidatesOf"/> builds the candidates of a path: its path relative to each workspace root
/// that holds it, and its absolute path.
/// </para>
/// </remarks>
internal sealed class ServerGlobMatcher
{
	private const int MaxAlternatives = 64;

	// Null when the pattern is beyond the matching and accepts every path.
	private readonly PathGlobFilter? _filter;

	/// <param name="pattern">The glob pattern, in the grammar of the specification.</param>
	/// <param name="comparison">The comparison that decides whether casing matters.</param>
	internal ServerGlobMatcher(string pattern, LocalPathComparisonPolicy comparison)
	{
		if (!pattern.Contains('[') && ExpandAlternatives(pattern) is { } globs)
			_filter = new PathGlobFilter(globs, comparison);
	}

	/// <summary>Reports whether the glob accepts a candidate.</summary>
	/// <param name="candidate">A path with forward slashes and without a leading slash.</param>
	/// <returns>
	/// <see langword="true"/> when the candidate matches or the glob
	/// accepts every path; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool Matches(string candidate) => _filter is null || _filter.Matches(candidate);

	/// <summary>Reports whether the glob accepts any of several candidates.</summary>
	/// <param name="candidates">The candidates of one path.</param>
	/// <returns>
	/// <see langword="true"/> when one candidate matches or the glob
	/// accepts every path; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool MatchesAny(IEnumerable<string> candidates) => _filter is null || candidates.Any(_filter.Matches);

	/// <summary>Builds the candidates of a path: relative to each workspace root that holds it, and absolute.</summary>
	/// <param name="normalizedPath">The normalized path.</param>
	/// <param name="workspaceRoots">The normalized workspace roots.</param>
	/// <param name="comparer">The comparer that decides which roots hold the path.</param>
	/// <returns>The candidates, with the absolute path last.</returns>
	internal static string[] CandidatesOf(string normalizedPath, IReadOnlyList<string> workspaceRoots, DocumentUriComparer comparer)
	{
		var candidates = new List<string>();

		foreach (string root in workspaceRoots)
		{
			if (comparer.IsDirectoryOrDescendant(normalizedPath, root))
				candidates.Add(RelativeTo(root, normalizedPath));
		}

		candidates.Add(normalizedPath.Replace('\\', '/').TrimStart('/'));

		return [.. candidates];
	}

	/// <summary>Writes a path relative to a directory, with forward slashes.</summary>
	/// <param name="directory">The normalized directory.</param>
	/// <param name="path">The normalized path below it.</param>
	/// <returns>The relative path.</returns>
	internal static string RelativeTo(string directory, string path) => Path.GetRelativePath(directory, path).Replace('\\', '/');

	/// <summary>Expands the <c>{a,b}</c> alternatives of a pattern into separate patterns.</summary>
	/// <param name="pattern">The pattern, which may nest alternatives.</param>
	/// <returns>
	/// The patterns without alternatives, or <see langword="null"/> when more than the bound would result.
	/// </returns>
	internal static List<string>? ExpandAlternatives(string pattern)
	{
		var expanded = new List<string>();
		return Expand(pattern, expanded) ? expanded : null;
	}

	private static bool Expand(string pattern, List<string> expanded)
	{
		int open = pattern.IndexOf('{');
		int close = open < 0 ? -1 : FindClosingBrace(pattern, open);

		if (close < 0)
		{
			expanded.Add(pattern);
			return expanded.Count <= MaxAlternatives;
		}

		string prefix = pattern[..open];
		string suffix = pattern[(close + 1)..];

		foreach (string alternative in SplitTopLevel(pattern[(open + 1)..close]))
		{
			if (!Expand(prefix + alternative + suffix, expanded))
				return false;
		}

		return true;
	}

	private static int FindClosingBrace(string pattern, int open)
	{
		int depth = 0;

		for (int i = open; i < pattern.Length; i++)
		{
			if (pattern[i] == '{')
				depth++;
			else if (pattern[i] == '}' && --depth == 0)
				return i;
		}

		return -1;
	}

	private static List<string> SplitTopLevel(string alternatives)
	{
		var parts = new List<string>();

		int depth = 0;
		int start = 0;

		for (int i = 0; i < alternatives.Length; i++)
		{
			if (alternatives[i] == '{')
			{
				depth++;
			}
			else if (alternatives[i] == '}')
			{
				depth--;
			}
			else if (alternatives[i] == ',' && depth == 0)
			{
				parts.Add(alternatives[start..i]);
				start = i + 1;
			}
		}

		parts.Add(alternatives[start..]);

		return parts;
	}
}
