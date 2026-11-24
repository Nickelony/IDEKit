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

	/// <summary>
	/// The roots of the held host: two folders and a file, each folder with children.
	/// </summary>
	internal static FakeViewNode[] HeldRoots { get; } =
	[
		new("A", new FakeViewNode("a1"), new FakeViewNode("a2")),
		new("B", new FakeViewNode("b1")),
		new("C"),
	];

	/// <summary>
	/// Creates a view of <see cref="HeldRoots"/> where both folders started loading, so it draws A, a loading row, B, a loading row and C, and then A answered
	/// while B is still out, which the controller holds back: the live list is A, a1, a2, B, a loading row and C.
	/// </summary>
	/// <param name="source">The source that holds the answers.</param>
	/// <param name="selected">The key of a row to select before the hold starts, or <see langword="null"/> for none.</param>
	internal static ViewTestHost CreateHeldHost(GatedViewSource source, string? selected = null)
	{
		var host = new ViewTestHost(HeldRoots, height: 8 * ViewTestHost.RowHeight, gated: source);

		_ = host.Controller.ExpandAsync("A");
		_ = host.Controller.ExpandAsync("B");

		if (selected is not null)
			host.Controller.SelectRow(host.Controller.FindRowIndex(selected), InputModifiers.None);

		source.Release(HeldRoots[0]);

		return host;
	}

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
