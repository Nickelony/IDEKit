using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Selects the files of an operation that a server's file operation filters ask for.</summary>
/// <remarks>
/// <para>
/// A file matches a filter when the scheme of its URI
/// is the filter's scheme or the filter states none, the filter's <c>matches</c> member agrees with whether the file
/// is a folder, and the glob matches the path of the file. A rename is selected by its old URI. The glob ignores case
/// when the filter says so, and otherwise follows the file case rule of the document identity. A file that is no local
/// file has no path to match, so no filter selects it.
/// </para>
/// <para>
/// The glob matches the path relative to each workspace root that holds the file and the absolute path, as a watcher's
/// string pattern does.
/// </para>
/// </remarks>
internal static class FileOperationFilterMatcher
{
	/// <summary>Selects the files that at least one filter asks for.</summary>
	/// <param name="filters">The filters of the operation.</param>
	/// <param name="files">The files or folders the operation affects.</param>
	/// <param name="identityPolicy">
	/// The document identity whose file case rule and comparer decide how paths match.
	/// </param>
	/// <param name="workspaceRootFolderPaths">The normalized workspace roots.</param>
	/// <returns>The files a filter selects, in the order of <paramref name="files"/>.</returns>
	internal static IReadOnlyList<FileOperationDescriptor> Select(
		IReadOnlyList<FileOperationFilterPayload> filters,
		IReadOnlyList<FileOperationDescriptor> files,
		DocumentIdentityPolicy identityPolicy,
		IReadOnlyList<string> workspaceRootFolderPaths
	)
	{
		if (filters.Count == 0 || files.Count == 0)
			return [];

		(FileOperationFilterPayload Filter, ServerGlobMatcher Glob)[] globs =
		[
			.. filters.Select(filter =>
				(
					filter,

					new ServerGlobMatcher(
						filter.Pattern.Glob,

						filter.Pattern.Options is FileOperationPatternOptionsPayload { IgnoreCase: true }
							? LocalPathComparisonPolicy.CaseInsensitive
							: identityPolicy.DefaultPathComparison
					)
				)
			),
		];

		return [.. files.Where(file => globs.Any(entry => Matches(filter: entry.Filter, glob: entry.Glob, file, identityPolicy, workspaceRootFolderPaths)))];
	}

	private static bool Matches(
		FileOperationFilterPayload filter,
		ServerGlobMatcher glob,
		FileOperationDescriptor file,
		DocumentIdentityPolicy identityPolicy,
		IReadOnlyList<string> workspaceRootFolderPaths
	)
	{
		if (filter.Scheme is { Length: > 0 } scheme && !string.Equals(scheme, file.DocumentUri.Scheme, StringComparison.OrdinalIgnoreCase))
			return false;

		bool kindMatches = filter.Pattern.Matches switch
		{
			FileOperationPatternKind.File => !file.IsFolder,
			FileOperationPatternKind.Folder => file.IsFolder,
			_ => true,
		};

		if (!kindMatches)
			return false;

		return file.DocumentUri.LocalPath is { } path && glob.MatchesAny(ServerGlobMatcher.CandidatesOf(path, workspaceRootFolderPaths, identityPolicy.Comparer));
	}
}
