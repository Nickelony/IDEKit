namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>A source that names the ancestors of a key from the parent links of an in-memory tree.</summary>
internal sealed class FakeAncestorSource(DelegateTreeListSource<FakeNode, string> inner, IReadOnlyList<FakeNode> roots)
	: ITreeListSource<FakeNode, string>,
		ITreeListAncestorSource<string>
{
	public IEqualityComparer<string> KeyComparer => inner.KeyComparer;

	public event EventHandler<ItemsChangedEventArgs<string>>? ItemsChanged
	{
		add => inner.ItemsChanged += value;
		remove => inner.ItemsChanged -= value;
	}

	public string GetKey(FakeNode item) => inner.GetKey(item);

	public IReadOnlyList<FakeNode> GetRoots() => inner.GetRoots();

	public bool HasChildren(FakeNode item) => inner.HasChildren(item);

	public bool TryGetChildren(FakeNode item, out IReadOnlyList<FakeNode> children) => inner.TryGetChildren(item, out children);

	public ValueTask<IReadOnlyList<FakeNode>> GetChildrenAsync(FakeNode item, CancellationToken cancellationToken) =>
		inner.GetChildrenAsync(item, cancellationToken);

	public IReadOnlyList<string> GetAncestorKeys(string key)
	{
		List<string> path = [];

		bool Find(IEnumerable<FakeNode> nodes)
		{
			foreach (FakeNode node in nodes)
			{
				if (node.Name == key)
					return true;

				path.Add(node.Name);

				if (Find(node.Children))
					return true;

				path.RemoveAt(path.Count - 1);
			}

			return false;
		}

		return Find(roots) ? path : [];
	}
}
