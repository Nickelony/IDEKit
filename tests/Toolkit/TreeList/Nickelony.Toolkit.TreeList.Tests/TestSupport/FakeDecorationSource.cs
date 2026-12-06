namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>A decoration source over a table that a test fills, which raises its change on demand.</summary>
internal sealed class FakeDecorationSource : ITreeListDecorationSource<string>
{
	private readonly Dictionary<string, TreeListDecoration> _decorations = new(StringComparer.Ordinal);

	public event EventHandler? DecorationsChanged;

	/// <summary>How many handlers listen to the change, which a test reads to see that a controller let go.</summary>
	public int HandlerCount => DecorationsChanged?.GetInvocationList().Length ?? 0;

	public List<string> Asked { get; } = [];

	public TreeListDecoration? GetDecoration(string key)
	{
		Asked.Add(key);
		return _decorations.GetValueOrDefault(key);
	}

	public IReadOnlyList<string> GetPropagatingKeys() => [.. _decorations.Where(pair => pair.Value.PropagateKindToAncestors).Select(pair => pair.Key)];

	/// <summary>Sets the decoration of a key, or removes it, and raises the change.</summary>
	public void Set(string key, TreeListDecoration? decoration)
	{
		if (decoration is null)
			_ = _decorations.Remove(key);
		else
			_decorations[key] = decoration;

		Raise();
	}

	public void Raise() => DecorationsChanged?.Invoke(this, EventArgs.Empty);
}
