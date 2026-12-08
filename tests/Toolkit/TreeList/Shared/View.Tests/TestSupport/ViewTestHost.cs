#if AVALONIA
using Avalonia;
using Avalonia.Layout;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA
/// <summary>
/// Owns the nodes, the controller, the coordinator and the view of one tree under test, laid out at a fixed size.
/// </summary>
internal sealed class ViewTestHost : IDisposable
{
	public const double RowHeight = 22.0;

#if AVALONIA
#endif // AVALONIA

	public ViewTestHost(
		IReadOnlyList<FakeViewNode> roots,
		DragHub? hub = null,
		double width = 400.0,
		double height = 110.0,
		Func<SystemDragRequest, Task<TransferEffects>>? startDragAsync = null,
		DropZonePolicy zonePolicy = DropZonePolicy.Sorted,
		TreeListControllerOptions? options = null,
		GatedViewSource? gated = null,
		Func<ITreeListDragCoordinator, ITreeListDragCoordinator>? wrapCoordinator = null,
		Element? neighbor = null
	)
	{
#if !AVALONIA
		// A WPF test thread has no synchronization context until a frame runs, and the continuations of the controller expect the one of the UI thread.
		SynchronizationContext.SetSynchronizationContext(
			new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher)
		);
#endif // AVALONIA

		Roots = [.. roots];
		EditPolicy = new ScriptedEditPolicy();

		Source = new DelegateTreeListSource<FakeViewNode, string>(
			getKey: node => node.Name,
			getRoots: () => Roots,
			getChildren: node => node.Children,
			keyComparer: StringComparer.Ordinal
		);

		if (gated is not null)
			gated.Roots = Roots;

		Controller = new TreeListController<FakeViewNode, string>(
			source: gated is null ? Source : (ITreeListSource<FakeViewNode, string>)gated,

			hooks: new TreeListControllerHooks<FakeViewNode>
			{
				DescribeItem = node => new TreeListItemDescriptor(node.Name) { IsContainer = node.Children.Count > 0 },
			},

			EditPolicy,
			options: options,

			// A held publish waits on a clock that the test never advances, so no timer decides the moment of a click.
			dispatcher: gated is null ? null : new Nickelony.Toolkit.AsyncCoordination.Threading.SynchronizationContextDispatcher(new Nickelony.Testing.FakeTimeProvider())
		);

		Hub = hub ?? new DragHub();
		Policy = new ScriptedViewPolicy();

		Coordinator = new TreeListDragCoordinator<FakeViewNode, string>(
			Controller,
			Hub,
			sourcePolicy: Policy,
			dropPolicy: Policy,

			options: TreeListDragCoordinatorOptions.Default with
			{
				ZonePolicy = zonePolicy,
			}
		);

		View = new TreeListView(
			Controller,
			dragCoordinator: wrapCoordinator is null ? Coordinator : wrapCoordinator(Coordinator),
			reportFault: Faults.Add,
			startDragAsync: (_, _, request) => startDragAsync is null ? Task.FromResult(TransferEffects.None) : startDragAsync(request)
		);

#if AVALONIA
		// An Avalonia control gets its template when a visual root holds it, so the view stands in a window of the headless platform.
		View.HorizontalAlignment = HorizontalAlignment.Left;
		View.VerticalAlignment = VerticalAlignment.Top;
		View.Width = width;
		View.Height = height;

		if (neighbor is null)
		{
			Window = AvaloniaToolkitTestHost.ShowInHostWindow(View);
		}
		else
		{
			// An element of the host above the view, which can hold the focus that the view must leave alone.
			var panel = new global::Avalonia.Controls.DockPanel();

			global::Avalonia.Controls.DockPanel.SetDock(neighbor, global::Avalonia.Controls.Dock.Top);

			panel.Children.Add(neighbor);
			panel.Children.Add(View);

			Window = AvaloniaToolkitTestHost.ShowInHostWindow(panel);
		}
#else
		if (neighbor is null)
		{
			// A WPF control that no window shows finds its default style, and so its template, only after it is initialized.
			_ = WpfToolkitTestHost.Realize(View);

			View.Measure(new Size(width, height));
			View.Arrange(new Rect(x: 0.0, y: 0.0, width, height));
		}
		else
		{
			// Keyboard focus needs a window that is active, so a host with a neighbor shows the view in one.
			var panel = new System.Windows.Controls.DockPanel();

			System.Windows.Controls.DockPanel.SetDock(neighbor, System.Windows.Controls.Dock.Top);

			View.HorizontalAlignment = HorizontalAlignment.Left;
			View.VerticalAlignment = VerticalAlignment.Top;
			View.Width = width;
			View.Height = height;

			panel.Children.Add(neighbor);
			panel.Children.Add(View);

			Window = WpfToolkitTestHost.ShowInHostWindow(panel);

			TestWindowActivation.Activate(Window);
		}
#endif // AVALONIA

		View.Refresh();
	}

	public List<FakeViewNode> Roots { get; }

	public ScriptedEditPolicy EditPolicy { get; }

	public List<Exception> Faults { get; } = [];

	public DelegateTreeListSource<FakeViewNode, string> Source { get; }

	public TreeListController<FakeViewNode, string> Controller { get; }

	public DragHub Hub { get; }

	public ScriptedViewPolicy Policy { get; }

	public TreeListDragCoordinator<FakeViewNode, string> Coordinator { get; }

	public TreeListView View { get; }

	public static TreeListPointerInput Pointer(double x, double y, InputModifiers modifiers = InputModifiers.None, int clicks = 1) =>
		new(x, y, modifiers, IsPrimary: true, ClickCount: clicks, Source: null);

	public static double RowY(int row) => (row * RowHeight) + (RowHeight / 2.0);

	public void Press(int row, InputModifiers modifiers = InputModifiers.None, double x = 100.0, int clicks = 1) =>
		View.HandlePressed(Pointer(x, y: RowY(row), modifiers, clicks));

	public void Release(int row, InputModifiers modifiers = InputModifiers.None) => View.HandleReleased(Pointer(100.0, RowY(row), modifiers));

#if !AVALONIA
	/// <summary>The window that holds the view and its neighbor, or <see langword="null"/> when the view stands alone.</summary>
	public HostWindow? Window { get; }
#endif // AVALONIA

#if AVALONIA
	/// <summary>The window of the headless platform that holds the view.</summary>
	public HostWindow Window { get; }

	/// <summary>Gives the view another size and lays it out again.</summary>
	public void Resize(double width, double height)
	{
		View.Width = width;
		View.Height = height;

		View.UpdateLayout();
		View.Refresh();
	}
#endif // AVALONIA

	/// <summary>
	/// Runs the layout pass that follows a change of the rows, as the dispatcher does before the next frame.
	/// </summary>
	public void UpdateLayout() => View.UpdateLayout();

	/// <summary>
	/// The distance from the top of the view to the top of a part of its template or of one of its rows.
	/// </summary>
	public double TopOf(Element part) =>
#if AVALONIA
		part.TranslatePoint(new Point(0.0, 0.0), View)!.Value.Y;
#else
		part.TranslatePoint(new Point(0.0, 0.0), View).Y;
#endif // AVALONIA

	/// <summary>The height of a part of the template, as laid out.</summary>
	public static double HeightOf(Element part) =>
#if AVALONIA
		part.Bounds.Height;
#else
		part.ActualHeight;
#endif // AVALONIA

	/// <summary>The distance from the left edge of the view to the right edge of a part of its template.</summary>
	public double RightOf(Element part) =>
#if AVALONIA
		part.TranslatePoint(new Point(part.Bounds.Width, 0.0), View)!.Value.X;
#else
		part.TranslatePoint(new Point(part.ActualWidth, 0.0), View).X;
#endif // AVALONIA

	public void Dispose()
	{
#if AVALONIA
		Window.Dispose();
#else
		Window?.Dispose();
#endif // AVALONIA

		View.Dispose();
		Coordinator.Dispose();
		Controller.Dispose();
	}
}
