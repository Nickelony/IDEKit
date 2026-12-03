namespace Nickelony.Toolkit.TreeList;

/// <summary>The answer of a host to a commit of the inline box.</summary>
public sealed record TreeListEditResult
{
	private TreeListEditResult(TreeListEditOutcome outcome, object? key, TreeListEditIssue? issue)
	{
		Outcome = outcome;
		Key = key;
		Issue = issue;
	}

	/// <summary>How the commit ended.</summary>
	public TreeListEditOutcome Outcome { get; }

	/// <summary>
	/// The key of the renamed or created item, which the controller selects and scrolls to, or <see langword="null"/>.
	/// </summary>
	public object? Key { get; }

	/// <summary>The problem the box shows when the commit was rejected or failed.</summary>
	public TreeListEditIssue? Issue { get; }

	/// <summary>Creates the answer of a name that was applied.</summary>
	/// <param name="key">
	/// The key of the renamed or created item; a key of another type than the tree's is ignored.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public static TreeListEditResult Committed(object key)
	{
		ArgumentNullException.ThrowIfNull(key);
		return new TreeListEditResult(TreeListEditOutcome.Committed, key, issue: null);
	}

	/// <summary>Creates the answer of a name that was applied to an item the host selects by itself.</summary>
	public static TreeListEditResult CommittedWithoutKey() => new(TreeListEditOutcome.Committed, key: null, issue: null);

	/// <summary>Creates the answer of a name that the host refused.</summary>
	/// <param name="issue">Why the name was refused.</param>
	/// <exception cref="ArgumentNullException"><paramref name="issue"/> is <see langword="null"/>.</exception>
	public static TreeListEditResult Rejected(TreeListEditIssue issue)
	{
		ArgumentNullException.ThrowIfNull(issue);
		return new TreeListEditResult(TreeListEditOutcome.Rejected, key: null, issue);
	}

	/// <summary>Creates the answer of a name that the host failed to apply.</summary>
	/// <param name="issue">What went wrong.</param>
	/// <exception cref="ArgumentNullException"><paramref name="issue"/> is <see langword="null"/>.</exception>
	public static TreeListEditResult Failed(TreeListEditIssue issue)
	{
		ArgumentNullException.ThrowIfNull(issue);
		return new TreeListEditResult(TreeListEditOutcome.Failed, key: null, issue);
	}
}
