namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Settles the decoration that a row shows: the one of the source, else the one of the item, else the kind
/// that a propagating decoration below the row gives it.
/// </summary>
/// <remarks>
/// The propagated kinds are worked out for all rows at once and kept until a change of the source
/// or of the tree invalidates them, so a repaint reads one dictionary and asks the source for each key it shows.
/// </remarks>
internal sealed class TreeListDecorationTracker<TKey>
	where TKey : notnull
{
	private readonly ITreeListDecorationSource<TKey> _source;
	private readonly ITreeListAncestorSource<TKey>? _ancestors;
	private readonly IEqualityComparer<TKey> _comparer;

	private Dictionary<TKey, TreeListDecorationKind>? _propagated;

	internal TreeListDecorationTracker(
		ITreeListDecorationSource<TKey> source,
		ITreeListAncestorSource<TKey>? ancestors,
		IEqualityComparer<TKey> comparer
	)
	{
		_source = source;
		_ancestors = ancestors;
		_comparer = comparer;
	}

	/// <summary>Forgets the propagated kinds, because the decorations or the keys of the tree changed.</summary>
	internal void Invalidate() => _propagated = null;

	/// <summary>Gets the decoration that the row of a key shows.</summary>
	/// <param name="key">The key of the item.</param>
	/// <param name="own">The decoration that the item carries, or <see langword="null"/> for none.</param>
	internal TreeListDecoration? Resolve(TKey key, TreeListDecoration? own)
	{
		if (_source.GetDecoration(key) is { } decoration)
			return decoration;

		if (own is not null)
			return own;

		return GetPropagated().TryGetValue(key, out TreeListDecorationKind kind) ? new TreeListDecoration { Kind = kind } : null;
	}

	private Dictionary<TKey, TreeListDecorationKind> GetPropagated()
	{
		if (_propagated is { } known)
			return known;

		Dictionary<TKey, TreeListDecorationKind> propagated = new(_comparer);

		if (_ancestors is not null)
		{
			foreach (TKey key in _source.GetPropagatingKeys())
			{
				if (_source.GetDecoration(key) is not { PropagatesToAncestors: true, Kind: not TreeListDecorationKind.None } decoration)
					continue;

				foreach (TKey ancestor in _ancestors.GetAncestorKeys(key))
				{
					if (!propagated.TryGetValue(ancestor, out TreeListDecorationKind existing) || decoration.Kind > existing)
						propagated[ancestor] = decoration.Kind;
				}
			}
		}

		return _propagated = propagated;
	}
}
