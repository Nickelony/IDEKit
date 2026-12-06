namespace Nickelony.Toolkit.FileOperations;

/// <summary>Settles the conflicts of a move or a copy, usually by asking the user once for all of them.</summary>
/// <remarks>
/// Members added after 1.0 arrive as default interface members, so a resolver that the host wrote keeps compiling.
/// </remarks>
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
	/// <see cref="SingleAnswerConflictResolver"/> is the ready resolver for the usual case, which gives every conflict
	/// the one answer of a callback.
	/// </remarks>
	Task<IReadOnlyList<FileConflictPolicy>> ResolveAsync(IReadOnlyList<FileConflict> conflicts, CancellationToken cancellationToken);
}
