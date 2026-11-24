#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// A source whose folders answer when the test releases them, on the thread of the test, so a test holds the rows of a view
/// at the point where some folders answered and others did not.
/// </summary>
internal sealed class GatedViewSource : ITreeListSource<FakeViewNode, string>
{
	private readonly Dictionary<string, TaskCompletionSource<IReadOnlyList<FakeViewNode>>> _pending = new(StringComparer.Ordinal);

	/// <summary>The items at the top level, which the host of the view fills.</summary>
	public IReadOnlyList<FakeViewNode> Roots { get; set; } = [];

	public IEqualityComparer<string> KeyComparer { get; } = StringComparer.Ordinal;

	public event EventHandler<ItemsChangedEventArgs<string>>? ItemsChanged;

	public string GetKey(FakeViewNode item) => item.Name;

	public IReadOnlyList<FakeViewNode> GetRoots() => Roots;

	public bool HasChildren(FakeViewNode item) => item.Children.Count > 0;

	public bool TryGetChildren(FakeViewNode item, out IReadOnlyList<FakeViewNode> children)
	{
		children = [];
		return false;
	}

	public ValueTask<IReadOnlyList<FakeViewNode>> GetChildrenAsync(FakeViewNode item, CancellationToken cancellationToken)
	{
		var answer = new TaskCompletionSource<IReadOnlyList<FakeViewNode>>();

		_pending[item.Name] = answer;

		return new ValueTask<IReadOnlyList<FakeViewNode>>(answer.Task);
	}

	/// <summary>Answers the load of a folder with its children.</summary>
	public void Release(FakeViewNode folder) => _pending[folder.Name].SetResult(folder.Children);

	public void RaiseChanged(ItemsChangedEventArgs<string> change) => ItemsChanged?.Invoke(this, change);
}
