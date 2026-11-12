#if AVALONIATREELIST
using Avalonia;
using Avalonia.Layout;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIATREELIST
/// <summary>Owns the nodes, the controller, the coordinator and the view of one tree under test, laid out at a fixed size.</summary>
internal sealed class ViewTestHost : IDisposable
{
	public const double RowHeight = 22.0;

#if AVALONIATREELIST
	private readonly HostWindow _window;
#endif // AVALONIATREELIST

	public ViewTestHost(
		IReadOnlyList<FakeViewNode> roots,
		TreeListDragHub? hub = null,
		double width = 400.0,
		double height = 110.0,
		Func<TreeListDragRequest, Task<TransferEffects>>? startDrag = null,
		DropZonePolicy zonePolicy = DropZonePolicy.Sorted
	)
	{
#if !AVALONIATREELIST
		// A WPF test thread has no synchronization context until a frame runs, and the continuations of the controller expect the one of the UI thread.
		SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
#endif // AVALONIATREELIST

		Roots = [.. roots];
		EditPolicy = new ScriptedEditPolicy();

		Controller = new TreeListController<FakeViewNode, string>(
			new DelegateTreeListSource<FakeViewNode, string>(getKey: node => node.Name, getRoots: () => Roots, getChildren: node => node.Children, keyComparer: StringComparer.Ordinal),
			new TreeListControllerHooks<FakeViewNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) { IsContainer = node.Children.Count > 0 } },
			EditPolicy
		);

		Hub = hub ?? new TreeListDragHub();
		Policy = new ScriptedViewPolicy();

		Coordinator = new TreeListDragCoordinator<FakeViewNode, string>(
			Controller,
			Hub,
			sourcePolicy: Policy,
			dropPolicy: Policy,
			options: TreeListDragCoordinatorOptions.Default with { ZonePolicy = zonePolicy }
		);

		View = new TreeListView(
			Controller,
			dragCoordinator: Coordinator,
			reportFault: Faults.Add,
			startDrag: (_, _, request) => startDrag is null ? Task.FromResult(TransferEffects.None) : startDrag(request)
		);

#if AVALONIATREELIST
		// An Avalonia control gets its template when a visual root holds it, so the view stands in a window of the headless platform.
		View.HorizontalAlignment = HorizontalAlignment.Left;
		View.VerticalAlignment = VerticalAlignment.Top;
		View.Width = width;
		View.Height = height;

		_window = AvaloniaToolkitTestHost.ShowInHostWindow(View);
#else
		// A WPF control that no window shows finds its default style, and so its template, only after it is initialized.
		_ = WpfToolkitTestHost.Realize(View);

		View.Measure(new Size(width, height));
		View.Arrange(new Rect(x: 0.0, y: 0.0, width, height));
#endif // AVALONIATREELIST

		View.Refresh();
	}

	public List<FakeViewNode> Roots { get; }

	public ScriptedEditPolicy EditPolicy { get; }

	public List<Exception> Faults { get; } = [];

	public TreeListController<FakeViewNode, string> Controller { get; }

	public TreeListDragHub Hub { get; }

	public ScriptedViewPolicy Policy { get; }

	public TreeListDragCoordinator<FakeViewNode, string> Coordinator { get; }

	public TreeListView View { get; }

	public static TreeListPointerInput Pointer(double x, double y, InputModifiers modifiers = InputModifiers.None, int clicks = 1) =>
		new(x, y, modifiers, IsPrimary: true, ClickCount: clicks, Source: null);

	public static double RowY(int row) => (row * RowHeight) + (RowHeight / 2.0);

	public void Press(int row, InputModifiers modifiers = InputModifiers.None, double x = 100.0, int clicks = 1) =>
		View.HandlePressed(Pointer(x, y: RowY(row), modifiers, clicks));

	public void Release(int row, InputModifiers modifiers = InputModifiers.None) => View.HandleReleased(Pointer(100.0, RowY(row), modifiers));

#if AVALONIATREELIST
	/// <summary>The window of the headless platform that holds the view.</summary>
	public HostWindow Window => _window;

	/// <summary>Gives the view another size and lays it out again.</summary>
	public void Resize(double width, double height)
	{
		View.Width = width;
		View.Height = height;

		View.UpdateLayout();
		View.Refresh();
	}

#endif // AVALONIATREELIST
	/// <summary>Runs the layout pass that follows a change of the rows, as the dispatcher does before the next frame.</summary>
	public void UpdateLayout() => View.UpdateLayout();

	public void Dispose()
	{
#if AVALONIATREELIST
		_window.Dispose();
#endif // AVALONIATREELIST

		View.Dispose();
		Coordinator.Dispose();
		Controller.Dispose();
	}
}
