using System.Collections.ObjectModel;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using ListSelectionMode = Avalonia.Controls.SelectionMode;
using Element = Avalonia.Controls.Control;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using ListSelectionMode = System.Windows.Controls.SelectionMode;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.DragAndDrop.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Owns a window with one or more list boxes under the drag and drop behavior, and drives their pointer, drag and drop
/// inputs through the attacher, because a test cannot enter the drag loop of the operating system.
/// </summary>
/// <remarks>
/// A drag that starts through <see cref="Start"/> stays open until <see cref="EndDrag"/>, so a test reads the state
/// of the target between two inputs.
/// </remarks>
internal sealed class DragAndDropListTestHost : IDisposable
{
	private TaskCompletionSource<TransferEffects> _drag = new();
#if !AVALONIA
	private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
#endif // AVALONIA
	private readonly List<DragAndDropAttacher> _attachers = [];

	internal DragAndDropListTestHost(int listCount = 1, int itemCount = 4, Func<int, string>? name = null, double listHeight = 160.0)
	{
#if !AVALONIA
		// A frame of the dispatcher installs its synchronization context only while it runs, and the work after a drop resumes on the context that the drop saw.
		SynchronizationContext.SetSynchronizationContext(
			new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher)
		);

#endif // AVALONIA
		StackPanel panel = new();

		for (int index = 0; index < listCount; index++)
		{
			int list = index;

			ObservableCollection<string> items =
			[
				.. Enumerable
					.Range(0, itemCount)
					.Select(item => name?.Invoke(item) ?? $"{(char)('a' + (item % 26))}{(item >= 26 ? item / 26 : string.Empty)}"),
			];

			ListBox box = new()
			{
				ItemsSource = items,
				Height = listHeight,
				SelectionMode = Multiple,
			};

			DragAndDropBehavior.SetIsDragSource(box, true);
			DragAndDropBehavior.SetIsDropTarget(box, true);

			Lists.Add(box);
			Items.Add(items);

			_attachers.Add(DragAndDropBehavior.Attach(box, startDragAsync: (_, _, request) => StartDrag(list, request)));

#if AVALONIA
			panel.Children.Add(box);
#else
			_ = panel.Children.Add(box);
#endif // AVALONIA
		}

		Panel = panel;
		Window = TestHost.ShowInHostWindow(panel);
	}

	private static ListSelectionMode Multiple =>
#if AVALONIA
		ListSelectionMode.Multiple;
#else
		ListSelectionMode.Extended;
#endif

	internal StackPanel Panel { get; }

	internal HostWindow Window { get; }

	internal List<ListBox> Lists { get; } = [];

	internal List<ObservableCollection<string>> Items { get; } = [];

	/// <summary>The request of the drag that started last, or <see langword="null"/> before the first.</summary>
	internal SystemDragRequest? Request { get; private set; }

	/// <summary>The list the drag that started last came from.</summary>
	internal int SourceList { get; private set; }

	internal DragAndDropAttacher AttacherOf(int list) => _attachers[list];

	/// <summary>Gets the bounds of an item in the coordinates of its list.</summary>
	internal ItemBounds BoundsOf(int list, int index) =>
		ItemsControlSeam.GetBounds(Lists[list], index) ?? throw new InvalidOperationException($"Item {index} of list {list} has no container.");

	/// <summary>Selects the items at the indexes and leaves every other item unselected.</summary>
	internal void Select(int list, params int[] indexes) =>
		ItemsControlSeam.SelectItems(Lists[list], [.. indexes.Select(index => (object)Items[list][index])]);

	internal IReadOnlyList<object> SelectedOf(int list) => ItemsControlSeam.GetSelectedItems(Lists[list]);

	/// <summary>
	/// Presses the primary button over an item, and returns whether the press was kept from the control.
	/// </summary>
	internal bool Press(int list, int index, InputModifiers modifiers = InputModifiers.None, double along = 0.5)
	{
		(double x, double y) = Point(list, index, along);
		return _attachers[list].HandlePress(new SourceInput(x, y, modifiers, IsPrimaryDown: true, Source: null, Event: null));
	}

	internal void Release(int list, int index, InputModifiers modifiers = InputModifiers.None, double along = 0.5)
	{
		(double x, double y) = Point(list, index, along);
		_attachers[list].HandleRelease(new SourceInput(x, y, modifiers, IsPrimaryDown: false, Source: null, Event: null));
	}

	/// <summary>
	/// Presses an item and moves far enough to start the drag, which stays open until <see cref="EndDrag"/>.
	/// </summary>
	internal SystemDragRequest? Start(int list, int index, InputModifiers modifiers = InputModifiers.None)
	{
		_ = Press(list, index, modifiers);

		(double x, double y) = Point(list, index, along: 0.5);

		_attachers[list].HandleMove(new SourceInput(X: x + 24.0, Y: y + 24.0, modifiers, IsPrimaryDown: true, Source: null, Event: null));

		return Request;
	}

	internal void EndDrag(TransferEffects effect)
	{
		_ = _drag.TrySetResult(effect);
		DispatcherTestHelpers.PumpUntilIdle();
	}

	/// <summary>Builds the input of a drag over a list at a position in the coordinates of that list.</summary>
	internal DropInput Over(
		double x,
		double y,
		InputModifiers modifiers = InputModifiers.None,
		TransferEffects allowed = TransferEffects.Move | TransferEffects.Copy
	)
	{
		return new(DescriptorText: Request!.DescriptorText, FilePaths: [], Text: null, x, y, modifiers, AllowedEffects: allowed);
	}

	/// <summary>
	/// Builds the input of a drag over an item, a fraction of its extent along the axis from its start.
	/// </summary>
	internal DropInput OverItem(
		int list,
		int index,
		double along,
		InputModifiers modifiers = InputModifiers.None,
		TransferEffects allowed = TransferEffects.Move | TransferEffects.Copy
	)
	{
		(double x, double y) = Point(list, index, along);
		return Over(x, y, modifiers, allowed);
	}

	internal (double X, double Y) Point(int list, int index, double along)
	{
		ItemBounds bounds = BoundsOf(list, index);
		return (bounds.Left + (bounds.Width / 2.0), bounds.Top + (bounds.Height * along));
	}

	internal bool IsLineShown(int list)
	{
		DropAdorner? adorner = _attachers[list].Adorner;
		return adorner is not null && IsVisible(adorner.Line);
	}

	internal bool IsHighlightShown(int list)
	{
		DropAdorner? adorner = _attachers[list].Adorner;
		return adorner is not null && IsVisible(adorner.Highlight);
	}

	internal string? HintOf(int list)
	{
		DropAdorner? adorner = _attachers[list].Adorner;
		return adorner is not null && IsVisible(adorner.Hint) ? adorner.Hint.Text : null;
	}

	/// <summary>Gets the height of a list.</summary>
	internal double GetHeight(int list) =>
#if AVALONIA
		Lists[list].Bounds.Height;
#else
		Lists[list].ActualHeight;
#endif // AVALONIA

	/// <summary>Gets how far the list is scrolled along its vertical axis.</summary>
	internal double GetScrollOffset(int list)
	{
		ScrollViewer viewer = TestHost.FindVisualDescendants<ScrollViewer>(Lists[list]).First();

#if AVALONIA
		return viewer.Offset.Y;
#else
		return viewer.VerticalOffset;
#endif // AVALONIA
	}

	public void Dispose()
	{
		foreach (DragAndDropAttacher attacher in _attachers)
			attacher.Dispose();

		_ = _drag.TrySetResult(TransferEffects.None);

		Window.Dispose();

#if !AVALONIA
		SynchronizationContext.SetSynchronizationContext(_previousContext);
#endif // AVALONIA
	}

	private Task<TransferEffects> StartDrag(int list, SystemDragRequest request)
	{
		Request = request;
		SourceList = list;

		_drag = new TaskCompletionSource<TransferEffects>();

		return _drag.Task;
	}

	private static bool IsVisible(Element element) =>
#if AVALONIA
		element.IsVisible;
#else
		element.Visibility == Visibility.Visible;
#endif // AVALONIA
}
