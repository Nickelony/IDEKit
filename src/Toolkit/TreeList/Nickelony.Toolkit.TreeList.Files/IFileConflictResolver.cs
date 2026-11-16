namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>Settles the conflicts of a move or a copy, usually by asking the user once for all of them.</summary>
public interface IFileConflictResolver
{
	/// <summary>Chooses what happens to each conflict.</summary>
	/// <param name="conflicts">The conflicts, at least one.</param>
	/// <param name="cancellationToken">A token that can cancel the question.</param>
	/// <returns>
	/// One policy for each conflict, in the same order; a list of another length cancels the operation.
	/// </returns>
	/// <remarks>
	/// The service calls it on the thread of the caller before it changes anything, so a resolver may show a dialog.
	/// </remarks>
	Task<IReadOnlyList<FileConflictPolicy>> ResolveAsync(IReadOnlyList<FileConflict> conflicts, CancellationToken cancellationToken);
}
