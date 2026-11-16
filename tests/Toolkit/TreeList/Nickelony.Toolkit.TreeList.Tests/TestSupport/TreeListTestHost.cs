namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// Owns an in-memory tree, the source over it and the controller of the tests, and exposes both to a test.
/// </summary>
internal sealed class TreeListTestHost : IDisposable
{
	public TreeListTestHost(
		IReadOnlyList<FakeNode> roots,
		TreeListControllerOptions? options = null,
		ITreeListEditPolicy<FakeNode, string>? editPolicy = null,
		TimeProvider? timeProvider = null,
		Comparison<FakeNode>? sort = null
	)
	{
		Roots = [.. roots];

		Source = new DelegateTreeListSource<FakeNode, string>(
			getKey: node => node.Name,
			getRoots: () => Roots,
			getChildren: node => node.Children,
			keyComparer: StringComparer.Ordinal
		);

		Controller = new TreeListController<FakeNode, string>(
			Source,

			hooks: new TreeListControllerHooks<FakeNode>
			{
				DescribeItem = node => new TreeListItemDescriptor(node.Name) { IsContainer = node.IsFolder },
				SortComparison = sort,
			},

			editPolicy,
			decorations: null,
			options,
			dispatcher: new SynchronizationContextDispatcher(),
			timeProvider,
			reportFault: Faults.Add
		);

		Controller.StateChanged += (_, _) => StateChangedCount++;
	}

	public List<FakeNode> Roots { get; }

	public List<Exception> Faults { get; } = [];

	public DelegateTreeListSource<FakeNode, string> Source { get; }

	public TreeListController<FakeNode, string> Controller { get; }

	public int StateChangedCount { get; private set; }

	/// <summary>
	/// Lists the labels of all rows as indented text, which a test compares with the expected layout.
	/// </summary>
	public string[] Layout() => [.. Controller.GetRows(0, Controller.RowCount).Select(row => new string(' ', row.Depth * 2) + row.Descriptor.Label)];

	public string[] Labels() => [.. Controller.GetRows(0, Controller.RowCount).Select(row => row.Descriptor.Label)];

	public void Dispose() => Controller.Dispose();

	/// <summary>Builds a tree of folders with files, such as <c>a(b(c.txt),d.txt)</c> spelled as nodes.</summary>
	public static FakeNode Folder(string name, params FakeNode[] children) => new(name, children) { IsFolder = true };

	public static FakeNode File(string name) => new(name);
}
