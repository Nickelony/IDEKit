namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// The rules of the inline edit of a host: which items can be renamed, which names are valid and how a name is applied.
/// </summary>
/// <typeparam name="TItem">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <remarks>
/// Members added after 1.0 arrive as default interface members, so a policy that the host wrote keeps compiling.
/// </remarks>
public interface ITreeListEditPolicy<TItem, TKey>
	where TKey : notnull
{
	/// <summary>Tells whether an item can be renamed.</summary>
	/// <param name="item">The item.</param>
	bool CanRename(TItem item);

	/// <summary>Checks a name while the user types, without changing anything.</summary>
	/// <param name="request">The name and what it is for.</param>
	/// <returns>The problem with the name, or <see langword="null"/> when it is acceptable.</returns>
	TreeListEditIssue? Validate(TreeListEditRequest<TItem, TKey> request);

	/// <summary>Applies a name that <see cref="Validate"/> accepted.</summary>
	/// <param name="request">The name and what it is for.</param>
	/// <param name="cancellationToken">A token that can cancel the commit.</param>
	Task<TreeListEditResult> CommitAsync(TreeListEditRequest<TItem, TKey> request, CancellationToken cancellationToken);
}
