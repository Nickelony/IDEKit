namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// A source that lists a folder only when it expands, as a disk does, and finds matches from an index
/// that a test fills, so the filter has to load the folders above a match.
/// </summary>
internal sealed class FakeIndexedTreeListSource : ITreeListSource<FakeNode, string>, ITreeListFilterSource<string>
{
	private readonly List<FakeNode> _roots;
	private readonly List<(string Text, CancellationToken Token)> _searches = [];
	private readonly List<TreeListFilterQuery> _queries = [];

	public FakeIndexedTreeListSource(IEnumerable<FakeNode> roots) => _roots = [.. roots];

	/// <summary>The texts that were searched, with the token of each search.</summary>
	public IReadOnlyList<(string Text, CancellationToken Token)> Searches => _searches;

	/// <summary>The queries that were searched, in order.</summary>
	public IReadOnlyList<TreeListFilterQuery> Queries => _queries;

	/// <summary>The folders that were listed, in order.</summary>
	public List<string> Listed { get; } = [];

	/// <summary>Finds the matches of a text; a test replaces it to answer in its own way.</summary>
	public Func<string, CancellationToken, Task<IReadOnlyList<TreeListFilterMatch<string>>>> Finder { get; set; } =
		(_, _) => Task.FromResult<IReadOnlyList<TreeListFilterMatch<string>>>([]);

	public IEqualityComparer<string> KeyComparer { get; } = StringComparer.Ordinal;

	public event EventHandler<ItemsChangedEventArgs<string>>? ItemsChanged
	{
		add { }
		remove { }
	}

	public string GetKey(FakeNode item) => item.Name;

	public IReadOnlyList<FakeNode> GetRoots() => _roots;

	public bool HasChildren(FakeNode item) => item.IsFolder;

	public bool TryGetChildren(FakeNode item, out IReadOnlyList<FakeNode> children)
	{
		children = [];
		return false;
	}

	public async ValueTask<IReadOnlyList<FakeNode>> GetChildrenAsync(FakeNode item, CancellationToken cancellationToken)
	{
		Listed.Add(item.Name);

		await Task.Yield();

		return item.Children;
	}

	public async ValueTask<IReadOnlyList<TreeListFilterMatch<string>>> FindMatchesAsync(
		TreeListFilterQuery query,
		CancellationToken cancellationToken
	)
	{
		_searches.Add((query.Text, cancellationToken));
		_queries.Add(query);

		await Task.Yield();

		return await Finder(query.Text, cancellationToken);
	}

	/// <summary>
	/// Answers a search with the files whose name holds the text, found by a walk of the whole tree, with the folders
	/// above each.
	/// </summary>
	public void FindByWalking()
	{
		Finder = (text, _) =>
		{
			List<TreeListFilterMatch<string>> matches = [];

			void Walk(IEnumerable<FakeNode> nodes, List<string> above)
			{
				foreach (FakeNode node in nodes)
				{
					if (node.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
						matches.Add(new TreeListFilterMatch<string>(node.Name, [.. above]));

					above.Add(node.Name);
					Walk(node.Children, above);
					above.RemoveAt(above.Count - 1);
				}
			}

			Walk(_roots, []);

			return Task.FromResult<IReadOnlyList<TreeListFilterMatch<string>>>(matches);
		};
	}
}
