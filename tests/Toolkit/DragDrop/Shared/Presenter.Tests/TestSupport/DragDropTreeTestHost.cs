using System.Collections.ObjectModel;
#if AVALONIADRAGDROP
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.DragDrop.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.DragDrop.Wpf.Tests;

#endif // AVALONIADRAGDROP

/// <summary>
/// Owns a window with a tree view of <see cref="FakeNode"/> items, and optionally a list box beside it under the same hub, and drives their pointer,
/// drag and drop inputs through the attachers.
/// </summary>
/// <remarks>
/// The tree starts as a (expanded: a1, a2), b (collapsed: b1), c (leaf) and d (empty group).
/// </remarks>
internal sealed class DragDropTreeTestHost : IDisposable
{
	private TaskCompletionSource<TransferEffects> _drag = new();
#if !AVALONIADRAGDROP
	private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
#endif // AVALONIADRAGDROP

	internal DragDropTreeTestHost(bool withList = false)
	{
#if !AVALONIADRAGDROP
		// A frame of the dispatcher installs its synchronization context only while it runs, and the work after a drop resumes on the context that the drop saw.
		SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
#endif // AVALONIADRAGDROP

		FakeNode a = new("a", isGroup: true);
		FakeNode b = new("b", isGroup: true);
		FakeNode d = new("d", isGroup: true);

		a.Children!.Add(new FakeNode("a1"));
		a.Children.Add(new FakeNode("a2"));
		b.Children!.Add(new FakeNode("b1"));

		Roots = [a, b, new FakeNode("c"), d];

		Tree = new TreeView { ItemsSource = Roots, Height = 320.0 };

#if AVALONIADRAGDROP
		Tree.DataTemplates.Add(new FuncTreeDataTemplate<FakeNode>((node, _) => new TextBlock { Text = node.Name }, node => node.Children ?? []));
#else
		HierarchicalDataTemplate template = new(typeof(FakeNode)) { ItemsSource = new Binding(nameof(FakeNode.Children)) };
		FrameworkElementFactory text = new(typeof(TextBlock));

		text.SetBinding(TextBlock.TextProperty, new Binding(nameof(FakeNode.Name)));

		template.VisualTree = text;
		Tree.ItemTemplate = template;
#endif // AVALONIADRAGDROP

		DragDropBehavior.SetIsDragSource(Tree, true);
		DragDropBehavior.SetIsDropTarget(Tree, true);

		StackPanel panel = new();

		AddChild(panel, Tree);

		if (withList)
		{
			ListItems = [];
			List = new ListBox { ItemsSource = ListItems, Height = 120.0 };

			DragDropBehavior.SetIsDragSource(List, true);
			DragDropBehavior.SetIsDropTarget(List, true);

			AddChild(panel, List);
		}

		DragDropBehavior.SetHub(panel, new DragHub());

		Window = TestHost.ShowInHostWindow(panel);

		TreeAttacher = DragDropBehavior.Attach(Tree, (_, _, request) => StartDrag(request));

		if (List is not null)
			ListAttacher = DragDropBehavior.Attach(List, (_, _, request) => StartDrag(request));

		Expand("a");
	}

	internal HostWindow Window { get; }

	internal TreeView Tree { get; }

	internal ObservableCollection<FakeNode> Roots { get; }

	internal ListBox? List { get; }

	internal ObservableCollection<FakeNode>? ListItems { get; }

	internal DragDropAttacher TreeAttacher { get; }

	internal DragDropAttacher? ListAttacher { get; }

	internal SystemDragRequest? Request { get; private set; }

	/// <summary>Gets the names of the nodes of a list, in order.</summary>
	internal static string Names(IEnumerable<FakeNode>? nodes) => string.Join(",", (nodes ?? []).Select(node => node.Name));

	internal FakeNode Find(string name) => FindIn(Roots, name) ?? throw new InvalidOperationException($"No node named {name}.");

	/// <summary>Expands the node with the name, so the tree shows its children.</summary>
	internal void Expand(string name)
	{
		TreeRowInfo row = RowOf(name);

		ItemsControlSeam.ExpandRow(Tree, row.Container);
		DispatcherTestHelpers.PumpUntilIdle();
	}

	internal bool IsExpanded(string name) => RowOf(name).IsExpanded;

	/// <summary>Gets the row of a node as the tree shows it now.</summary>
	internal TreeRowInfo RowOf(string name)
	{
		List<TreeRowInfo> rows = [];

		ItemsControlSeam.GetTreeRows(Tree, rows);

		return rows.Find(row => row.Item is FakeNode node && node.Name == name) is { Container: not null } found ? found : throw new InvalidOperationException($"No row of {name}.");
	}

	/// <summary>Gets the names of the rows the tree shows, in order.</summary>
	internal IReadOnlyList<string> RowNames()
	{
		List<TreeRowInfo> rows = [];

		ItemsControlSeam.GetTreeRows(Tree, rows);

		return [.. rows.Select(row => ((FakeNode)row.Item!).Name)];
	}

	/// <summary>Presses a node and moves far enough to start the drag, which stays open until <see cref="EndDrag"/>.</summary>
	internal SystemDragRequest? Start(string name, InputModifiers modifiers = InputModifiers.None)
	{
		(double x, double y) = Point(name, along: 0.5);

		_ = TreeAttacher.HandlePress(new SourceInput(x, y, modifiers, IsPrimaryDown: true, Source: null, Event: null));

		TreeAttacher.HandleMove(new SourceInput(X: x + 24.0, Y: y + 24.0, modifiers, IsPrimaryDown: true, Source: null, Event: null));

		return Request;
	}

	internal void EndDrag(TransferEffects effect)
	{
		_ = _drag.TrySetResult(effect);
		DispatcherTestHelpers.PumpUntilIdle();
	}

	/// <summary>Gets a position over a row: in its header, a fraction of its height from the top.</summary>
	internal (double X, double Y) Point(string name, double along, double indent = 40.0)
	{
		ItemBounds bounds = RowOf(name).Bounds;
		return (bounds.Left + indent, bounds.Top + (bounds.Height * along));
	}

	/// <summary>Builds the input of a drag over a node of the tree.</summary>
	internal DropInput Over(string name, double along, double indent = 40.0, InputModifiers modifiers = InputModifiers.None)
	{
		(double x, double y) = Point(name, along, indent);
		return OverAt(x, y, modifiers);
	}

	internal DropInput OverAt(double x, double y, InputModifiers modifiers = InputModifiers.None) =>
		new(DescriptorText: Request!.DescriptorText, Files: [], Text: null, x, y, modifiers, AllowedEffects: TransferEffects.Move | TransferEffects.Copy);

	/// <summary>Builds the input of a drag over the empty space of the list beside the tree.</summary>
	internal DropInput OverListItemAtEnd() => OverAt(50.0, 100.0);

	/// <summary>Gets the position of an item of the list beside the tree, in the coordinates of the list.</summary>
	internal (double X, double Y) ListPoint(int index)
	{
		ItemBounds bounds = ItemsControlSeam.GetBounds(List!, index)!.Value;
		return (bounds.Left + (bounds.Width / 2.0), bounds.Top + (bounds.Height / 2.0));
	}

	internal bool IsLineShown() => TreeAttacher.Adorner is { } adorner && IsVisible(adorner.Line);

	internal string? HintOfTree() => TreeAttacher.Adorner is { } adorner && IsVisible(adorner.Hint) ? adorner.Hint.Text : null;

	public void Dispose()
	{
		TreeAttacher.Dispose();
		ListAttacher?.Dispose();

		_ = _drag.TrySetResult(TransferEffects.None);

		Window.Dispose();

#if !AVALONIADRAGDROP
		SynchronizationContext.SetSynchronizationContext(_previousContext);
#endif // AVALONIADRAGDROP
	}

	private static FakeNode? FindIn(IEnumerable<FakeNode> nodes, string name)
	{
		foreach (FakeNode node in nodes)
		{
			if (node.Name == name)
				return node;

			if (node.Children is { } children && FindIn(children, name) is { } found)
				return found;
		}

		return null;
	}

	private Task<TransferEffects> StartDrag(SystemDragRequest request)
	{
		Request = request;
		_drag = new TaskCompletionSource<TransferEffects>();

		return _drag.Task;
	}

	private static void AddChild(StackPanel panel, Control child)
	{
#if AVALONIADRAGDROP
		panel.Children.Add(child);
#else
		_ = panel.Children.Add(child);
#endif // AVALONIADRAGDROP
	}

	private static bool IsVisible(Control element) =>
#if AVALONIADRAGDROP
		element.IsVisible;
#else
		element.Visibility == Visibility.Visible;
#endif // AVALONIADRAGDROP
}
