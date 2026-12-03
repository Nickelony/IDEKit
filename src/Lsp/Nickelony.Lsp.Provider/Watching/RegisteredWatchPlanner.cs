using System.IO.Enumeration;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Derives the folders and file patterns to watch for the file watchers that a server registered.</summary>
/// <remarks>
/// <para>
/// A glob selects files by a path, but the watching engine selects them by a file-name pattern
/// below a folder, so the plan over-approximates. The folder is the glob's leading literal folders below its base,
/// and the pattern is the glob's last segment. The watch recurses when a folder segment follows the literal folders,
/// when the last segment is <c>**</c>, or when the pattern has no slash, because such a name matches at any depth.
/// <see cref="RegisteredFileWatcherFilter"/> still decides which of the watched changes reach the server.
/// </para>
/// <para>
/// A pattern that the profile's own watch already covers adds nothing, so it plans no watch.
/// </para>
/// </remarks>
internal static class RegisteredWatchPlanner
{
	/// <summary>Plans the watches that the registered watchers need beyond the profile's own.</summary>
	/// <param name="watchers">The watchers the server registered.</param>
	/// <param name="workspaceRootFolderPaths">
	/// The normalized roots that a pattern without a base is relative to, and that the profile watches.
	/// </param>
	/// <param name="profileSpecifications">The file patterns the profile watches below each root.</param>
	/// <param name="identityPolicy">
	/// The document identity whose file case rule decides how patterns and folders compare.
	/// </param>
	/// <returns>One plan per folder, in the order the registrations first named it.</returns>
	internal static IReadOnlyList<RegisteredWatchPlan> Plan(
		IReadOnlyList<FileSystemWatcherPayload> watchers,
		IReadOnlyList<string> workspaceRootFolderPaths,
		IReadOnlyList<FileWatchSpecification> profileSpecifications,
		DocumentIdentityPolicy identityPolicy
	)
	{
		var specificationsByFolder = new Dictionary<string, List<FileWatchSpecification>>(identityPolicy.DefaultPathComparison.Comparer);

		foreach (FileSystemWatcherPayload watcher in watchers)
		{
			if (watcher.Kind == WatchKinds.None)
				continue;

			foreach ((string folder, string name, bool recurses) in Derive(watcher, workspaceRootFolderPaths))
			{
				bool isCovered = IsCovered(
					folder,
					name,
					recurses,
					profileRootFolderPaths: workspaceRootFolderPaths,
					profileSpecifications,
					pathComparison: identityPolicy.DefaultPathComparison
				);

				if (isCovered)
					continue;

				if (!specificationsByFolder.TryGetValue(folder, out List<FileWatchSpecification>? specifications))
				{
					specifications = [];
					specificationsByFolder.Add(folder, specifications);
				}

				Add(specifications, new FileWatchSpecification(name, recurses), identityPolicy.DefaultPathComparison);
			}
		}

		return [.. specificationsByFolder.Select(static pair => new RegisteredWatchPlan(pair.Key, pair.Value))];
	}

	/// <summary>Reports whether any of the patterns selects a file below a folder.</summary>
	/// <param name="specifications">The file patterns watched below the folder.</param>
	/// <param name="folderPath">The normalized folder.</param>
	/// <param name="normalizedPath">The normalized path of the file.</param>
	/// <param name="pathComparison">The comparison that decides whether casing matters.</param>
	/// <returns>
	/// <see langword="true"/> when the path lies below the folder, directly or as deep as a pattern recurses,
	/// and its name matches a pattern; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool Watches(
		IReadOnlyList<FileWatchSpecification> specifications,
		string folderPath,
		string normalizedPath,
		LocalPathComparisonPolicy pathComparison
	)
	{
		if (normalizedPath.Length <= folderPath.Length || !LocalPath.IsFolderOrDescendant(normalizedPath, folderPath, pathComparison))
			return false;

		string fileName = Path.GetFileName(normalizedPath);
		bool isDirectChild = pathComparison.Comparer.Equals(Path.GetDirectoryName(normalizedPath), folderPath);

		foreach (FileWatchSpecification specification in specifications)
		{
			if (
				(specification.IncludeSubdirectories || isDirectChild)
				&& FileSystemName.MatchesSimpleExpression(MatchFilter(specification.Filter), fileName, pathComparison.IgnoreCase)
			)
			{
				return true;
			}
		}

		return false;
	}

	private static IEnumerable<(string Folder, string Name, bool Recurses)> Derive(
		FileSystemWatcherPayload watcher,
		IReadOnlyList<string> workspaceRootFolderPaths
	)
	{
		string pattern = watcher.Pattern.Replace('\\', '/');

		IReadOnlyList<string> bases;
		string[] segments;

		if (watcher.BaseUri is not null)
		{
			if (
				!DocumentUri.TryParse(watcher.BaseUri, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? baseUri)
				|| baseUri.LocalPath is not { } baseDirectory
			)
			{
				yield break;
			}

			bases = [baseDirectory];
			segments = SplitSegments(pattern);
		}
		else if (Path.IsPathFullyQualified(pattern))
		{
			string root = Path.GetPathRoot(pattern) ?? string.Empty;

			bases = [root];
			segments = SplitSegments(pattern[root.Length..]);
		}
		else
		{
			bases = workspaceRootFolderPaths;
			segments = SplitSegments(pattern);
		}

		if (segments.Length == 0)
			yield break;

		int literalCount = 0;

		while (literalCount < segments.Length - 1 && !HasGlobCharacter(segments[literalCount]))
			literalCount++;

		string[] names = ExpandNames(segments[^1]);

		// A pattern without a slash names a file at any depth, as PathGlobFilter reads it.
		bool recurses = segments.Length - literalCount > 1 || segments[^1] == "**" || !pattern.Contains('/');
		string relativeFolder = string.Join(Path.DirectorySeparatorChar, segments.Take(literalCount));

		foreach (string baseFolder in bases)
		{
			if (!LocalPath.TryNormalize(Path.Combine(baseFolder, relativeFolder), out string folder))
				continue;

			foreach (string name in names)
				yield return (folder, name, recurses);
		}
	}

	private static string[] SplitSegments(string pattern) => pattern.Split('/', StringSplitOptions.RemoveEmptyEntries);

	private static bool HasGlobCharacter(string segment) => segment.AsSpan().IndexOfAny("*?[{") >= 0;

	// A name that the watching engine cannot express, such as a character range, watches every file, because the filter of the sender narrows it.
	private static string[] ExpandNames(string lastSegment)
	{
		string segment = lastSegment.Replace("**", "*");

		if (segment.Contains('[') || ServerGlobMatcher.ExpandAlternatives(segment) is not { } alternatives)
			return ["*"];

		return
		[
			.. alternatives
				.Where(static alternative => alternative is not ("" or "." or "..") && !string.IsNullOrWhiteSpace(alternative))
				.Distinct(StringComparer.Ordinal),
		];
	}

	private static bool IsCovered(
		string folder,
		string name,
		bool recurses,
		IReadOnlyList<string> profileRootFolderPaths,
		IReadOnlyList<FileWatchSpecification> profileSpecifications,
		LocalPathComparisonPolicy pathComparison
	)
	{
		string? root = profileRootFolderPaths.FirstOrDefault(candidate => LocalPath.IsFolderOrDescendant(folder, candidate, pathComparison));

		if (root is null)
			return false;

		bool isRoot = pathComparison.Comparer.Equals(folder, root);

		foreach (FileWatchSpecification specification in profileSpecifications)
		{
			string filter = MatchFilter(specification.Filter);

			if (filter != "*" && !pathComparison.Comparer.Equals(filter, name))
				continue;

			if (specification.IncludeSubdirectories || (isRoot && !recurses))
				return true;
		}

		return false;
	}

	private static void Add(List<FileWatchSpecification> specifications, FileWatchSpecification added, LocalPathComparisonPolicy pathComparison)
	{
		foreach (FileWatchSpecification existing in specifications)
		{
			if (pathComparison.Comparer.Equals(existing.Filter, added.Filter) && (existing.IncludeSubdirectories || !added.IncludeSubdirectories))
				return;
		}

		specifications.RemoveAll(existing => pathComparison.Comparer.Equals(existing.Filter, added.Filter));
		specifications.Add(added);
	}

	private static string MatchFilter(string filter) => string.IsNullOrEmpty(filter) || filter == "*.*" ? "*" : filter;
}
