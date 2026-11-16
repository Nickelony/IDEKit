namespace Nickelony.Lsp.Provider;

/// <summary>
/// One folder to watch for the file watchers that a server registered, with the file patterns that select its files.
/// </summary>
/// <param name="FolderPath">
/// The normalized folder the watch is rooted at, which may lie outside every workspace root.
/// </param>
/// <param name="Specifications">The file patterns to watch below the folder.</param>
internal sealed record RegisteredWatchPlan(string FolderPath, IReadOnlyList<FileWatchSpecification> Specifications)
{
	/// <summary>Identifies the plan by its folder and patterns, so two plans with one key describe one watch.</summary>
	internal string Key { get; } =
		FolderPath
		+ "|"
		+ string.Join(";", Specifications.Select(static specification => (specification.IncludeSubdirectories ? "r:" : "d:") + specification.Filter));
}
