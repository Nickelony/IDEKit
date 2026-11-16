using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

/// <summary>
/// Gives the shared items-control handler its WPF calls: the pointer events, the containers of an items control,
/// its selection and scroll.
/// </summary>
/// <remarks>
/// <para>
/// The engine packages declare the same members, so the shared source reads
/// one set of names. WPF numbers the containers of a control by its view, so the index of a container is the index
/// of the item in <c>Items</c>, which differs from the index in a filtered source list.
/// </para>
/// <para>
/// This file never names the WPF <c>DragDrop</c> class, which <c>DragAndDropSeam</c> owns.
/// </para>
/// </remarks>
internal static class ItemsControlSeam
{
	private const double FallbackItemExtent = 20.0;

	internal static IDisposable AttachSource(
		Element element,
		Func<SourceInput, bool> pressed,
		Action<SourceInput> moved,
		Action<SourceInput> released,
		Func<int, bool> reordered
	)
	{
		void HandlePressed(object sender, MouseButtonEventArgs e)
		{
			if (pressed(Read(e, element)))
				e.Handled = true;
		}

		void HandleMoved(object sender, MouseEventArgs e) => moved(Read(e, element));

		void HandleReleased(object sender, MouseButtonEventArgs e) => released(Read(e, element));

		void HandleKeyDown(object sender, KeyEventArgs e)
		{
			Key key = e.Key == Key.System ? e.SystemKey : e.Key;

			// Alt+Up and Alt+Down belong to a control inside an item that uses them, such as a combo box, which opens its drop-down with them.
			if (Keyboard.Modifiers != ModifierKeys.Alt || key is not (Key.Up or Key.Down) || IsInteractive(e.OriginalSource, element))
				return;

			if (reordered(key == Key.Up ? -1 : 1))
				e.Handled = true;
		}

		MouseButtonEventHandler pressHandler = HandlePressed;
		MouseEventHandler moveHandler = HandleMoved;
		MouseButtonEventHandler releaseHandler = HandleReleased;
		KeyEventHandler keyHandler = HandleKeyDown;

		element.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, pressHandler);
		element.AddHandler(UIElement.PreviewMouseMoveEvent, moveHandler, handledEventsToo: true);
		element.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, releaseHandler, handledEventsToo: true);
		element.AddHandler(UIElement.PreviewKeyDownEvent, keyHandler);

		return new Subscription(() =>
		{
			element.RemoveHandler(UIElement.PreviewMouseLeftButtonDownEvent, pressHandler);
			element.RemoveHandler(UIElement.PreviewMouseMoveEvent, moveHandler);
			element.RemoveHandler(UIElement.PreviewMouseLeftButtonUpEvent, releaseHandler);
			element.RemoveHandler(UIElement.PreviewKeyDownEvent, keyHandler);
		});
	}

	internal static bool IsItemsControl(Element element) => element is ItemsControl;

	internal static IList? GetList(Element element) =>
		element is ItemsControl control ? control.ItemsSource as IList ?? (control.ItemsSource is null ? control.Items : null) : null;

	internal static int GetItemCount(Element element) => element is ItemsControl control ? control.Items.Count : 0;

	internal static object? GetItem(Element element, int index) =>
		element is ItemsControl control && index >= 0 && index < control.Items.Count ? control.Items[index] : null;

	// A view that sorts or groups shows the items in an order that the source list does not keep.
	internal static bool HasOrderedView(Element element) =>
		element is ItemsControl { Items: { GroupDescriptions.Count: > 0 } or { SortDescriptions.Count: > 0 } };

	internal static bool IsHorizontal(Element element)
	{
		return element is ItemsControl control
			&& FindItemsHost(control) switch
			{
				StackPanel panel => panel.Orientation == Orientation.Horizontal,
				VirtualizingStackPanel panel => panel.Orientation == Orientation.Horizontal,
				WrapPanel panel => panel.Orientation == Orientation.Horizontal,
				_ => false,
			};
	}

	internal static bool IsRightToLeft(Element element) => element.FlowDirection == FlowDirection.RightToLeft;

	internal static (double Width, double Height) GetSize(Element element) => (element.ActualWidth, element.ActualHeight);

	internal static object? GetDataContext(Element element) => element.DataContext;

	internal static void Focus(Element element) => _ = element.Focus();

	internal static void GetRealizedBounds(Element element, List<ItemBounds> bounds)
	{
		bounds.Clear();

		if (element is not ItemsControl control || FindItemsHost(control) is not { } host)
			return;

		int count = VisualTreeHelper.GetChildrenCount(host);

		for (int position = 0; position < count; position++)
		{
			if (VisualTreeHelper.GetChild(host, position) is not FrameworkElement child)
				continue;

			int index = control.ItemContainerGenerator.IndexFromContainer(child);

			if (index >= 0)
				bounds.Add(Measure(child, index, element));
		}
	}

	internal static ItemBounds? GetBounds(Element element, int index)
	{
		return element is ItemsControl control && control.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement container
			? Measure(container, index, element)
			: null;
	}

	internal static IReadOnlyList<object> GetSelectedItems(Element element)
	{
		if (element is not ItemsControl control)
			return [];

		IEnumerable? chosen = control switch
		{
			ListBox listBox => listBox.SelectedItems,
			Selector { SelectedItem: { } one } => new[] { one },
			_ => null,
		};

		HashSet<object> selected = [.. chosen?.Cast<object>() ?? []];

		if (selected.Count == 0)
			return [];

		// The control lists the selection in the order it was made, and a drag carries it in the order the control shows.
		List<object> ordered = [];

		foreach (object? item in control.Items)
		{
			if (item is not null && selected.Contains(item))
				ordered.Add(item);
		}

		return ordered;
	}

	internal static bool IsSelected(Element element, int index)
	{
		return element is Selector selector
			&& selector.ItemContainerGenerator.ContainerFromIndex(index) is { } container
			&& Selector.GetIsSelected(container);
	}

	internal static void SelectOnly(Element element, int index)
	{
		if (element is Selector selector)
			selector.SelectedIndex = index;
	}

	internal static void ToggleSelection(Element element, int index)
	{
		if (element is Selector selector && selector.ItemContainerGenerator.ContainerFromIndex(index) is { } container)
			Selector.SetIsSelected(container, !Selector.GetIsSelected(container));
	}

	internal static void SelectItems(Element element, IReadOnlyList<object> items)
	{
		switch (element)
		{
			case ListBox { SelectionMode: not SelectionMode.Single } listBox:
				listBox.SelectedItems.Clear();

				foreach (object item in items)
					_ = listBox.SelectedItems.Add(item);

				break;

			case Selector selector when items.Count > 0:
				selector.SelectedItem = items[0];
				break;

			default:
				break;
		}
	}

	internal static bool IsTree(Element element) => element is TreeView;

	// The rows of a tree are its shown nodes in drawing order: a node shows its children only while it is expanded. The header of a node is the row, because
	// the container of a node also holds the containers of its children.
	internal static void GetTreeRows(Element element, List<TreeRow> rows)
	{
		rows.Clear();

		if (element is TreeView tree)
			AddTreeRows(parent: tree, tree, siblings: GetList(tree), depth: 0, parentRow: -1, element, rows);
	}

	internal static void ExpandRow(Element element, object container)
	{
		if (container is not TreeViewItem item)
			return;

		item.IsExpanded = true;

		// The children get their containers at the next layout.
		element.UpdateLayout();
	}

	internal static bool IsRowSelected(Element element, object container, object? item) => container is TreeViewItem { IsSelected: true };

	internal static void SelectRowOnly(Element element, object container, object? item)
	{
		if (container is TreeViewItem node)
			node.IsSelected = true;
	}

	internal static void ToggleRow(Element element, object container, object? item)
	{
		if (container is TreeViewItem node)
			node.IsSelected = !node.IsSelected;
	}

	// A tree view of WPF selects one node, so the selection holds at most one item.
	internal static IReadOnlyList<object> GetSelectedTreeItems(Element element) => element is TreeView { SelectedItem: { } item } ? [item] : [];

	internal static void SelectRows(Element element, IReadOnlyList<TreeRow> rows)
	{
		if (rows.Count > 0 && rows[0].Container is TreeViewItem node)
			node.IsSelected = true;
	}

	private static void AddTreeRows(
		ItemsControl parent,
		Element tree,
		IList? siblings,
		int depth,
		int parentRow,
		Element element,
		List<TreeRow> rows
	)
	{
		for (int position = 0; position < parent.Items.Count; position++)
		{
			if (parent.ItemContainerGenerator.ContainerFromIndex(position) is not TreeViewItem container)
				continue;

			object? item = parent.Items[position];

			// A node that a template built takes drops inside only when the template gave it a list of children, and a node that is a container
			// holds its own items.
			IList? children =
				container.ItemsSource as IList ?? (container.ItemsSource is null && ReferenceEquals(item, container) ? container.Items : null);

			FrameworkElement header = FindHeader(container);
			Point origin = header.TranslatePoint(new Point(0.0, 0.0), element);
			int row = rows.Count;

			rows.Add(
				new TreeRow(
					item,
					container,
					depth,
					parentRow,
					ChildList: children,
					SiblingList: siblings,
					IsExpanded: container.IsExpanded,
					Bounds: new ItemBounds(Index: row, Left: origin.X, Top: origin.Y, Width: header.ActualWidth, Height: header.ActualHeight)
				)
			);

			if (container.IsExpanded)
				AddTreeRows(parent: container, tree, siblings: children, depth: depth + 1, parentRow: row, element, rows);
		}
	}

	private static FrameworkElement FindHeader(TreeViewItem container)
	{
		container.ApplyTemplate();

		return container.Template?.FindName("PART_Header", container) as FrameworkElement
			?? container.Template?.FindName("Bd", container) as FrameworkElement
			?? container;
	}

	// The scroll viewer of a list scrolls by item when its content does, so the unit of an offset is the size of an item then, and a pixel otherwise.
	internal static double GetScrollUnit(Element element, bool isHorizontal)
	{
		if (element is not ItemsControl control || FindScrollViewer(control) is not { } viewer)
			return 1.0;

		double extent = isHorizontal ? viewer.ExtentWidth : viewer.ExtentHeight;

		if (!viewer.CanContentScroll || Math.Abs(extent - control.Items.Count) >= 0.5)
			return 1.0;

		List<ItemBounds> realized = [];

		GetRealizedBounds(element, realized);

		double size = realized.Count > 0 ? (isHorizontal ? realized[0].Width : realized[0].Height) : FallbackItemExtent;

		return size > 0.0 ? size : FallbackItemExtent;
	}

	internal static bool ScrollBy(Element element, double amount, bool isHorizontal)
	{
		if (element is not ItemsControl control || FindScrollViewer(control) is not { } viewer)
			return false;

		double before = isHorizontal ? viewer.HorizontalOffset : viewer.VerticalOffset;
		double target = Math.Clamp(before + amount, 0.0, isHorizontal ? viewer.ScrollableWidth : viewer.ScrollableHeight);

		if (target == before)
			return false;

		if (isHorizontal)
			viewer.ScrollToHorizontalOffset(target);
		else
			viewer.ScrollToVerticalOffset(target);

		// The containers move with the offset at the next layout, and the caller measures them again right after.
		element.UpdateLayout();

		return true;
	}

	internal static (double X, double Y) GetDragThreshold() =>
		(SystemParameters.MinimumHorizontalDragDistance, SystemParameters.MinimumVerticalDragDistance);

	// A press or a key on a control that handles the input itself belongs to that control.
	internal static bool IsInteractive(object? source, Element boundary)
	{
		for (var node = source as DependencyObject; node is not null && !ReferenceEquals(node, boundary); node = GetParent(node))
		{
			if (node is ScrollBar or Thumb or TextBoxBase or Slider or ComboBox or DatePicker or ButtonBase or MenuBase or MenuItem)
				return true;
		}

		return false;
	}

	// The nearest source takes the press.
	internal static bool HasNearerSource(object? source, Element boundary)
	{
		for (var node = source as DependencyObject; node is not null && !ReferenceEquals(node, boundary); node = GetParent(node))
		{
			if (DragAndDropBehavior.GetIsDragSource(node))
				return true;
		}

		return false;
	}

	internal static DropAdorner? OpenAdorner(Element element)
	{
		if (AdornerLayer.GetAdornerLayer(element) is not { } layer)
			return null;

		DropAdorner adorner = new(element, layer);

		// The adorner sits in the layer of the window, outside the tree of the element, so an override on the element or on one of its ancestors would
		// not reach it. The indicator takes the value of each of its keys from the element once, and the templates still refer to the keys.
		foreach (ComponentResourceKey key in DragAndDropResourceKeys.IndicatorKeys)
		{
			if (element.TryFindResource(key) is { } value)
				adorner.Resources[key] = value;
		}

		layer.Add(adorner);

		return adorner;
	}

	// An enter of the next item follows the leave of the last at once, and what the dispatcher holds at input priority runs after both.
	internal static void Post(Element element, Action action) => _ = element.Dispatcher.BeginInvoke(DispatcherPriority.Input, action);

	private static SourceInput Read(MouseEventArgs e, Element element)
	{
		Point position = e.GetPosition(element);

		return new SourceInput(
			X: position.X,
			Y: position.Y,
			Modifiers: ReadModifiers(),
			IsPrimaryDown: e.LeftButton == MouseButtonState.Pressed,
			Source: e.OriginalSource,
			Event: e
		);
	}

	private static InputModifiers ReadModifiers()
	{
		InputModifiers modifiers = InputModifiers.None;

		if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
			modifiers |= InputModifiers.Control;

		if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
			modifiers |= InputModifiers.Shift;

		if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
			modifiers |= InputModifiers.Alt;

		return modifiers;
	}

	private static ItemBounds Measure(FrameworkElement container, int index, Element element)
	{
		Point origin = container.TranslatePoint(new Point(0.0, 0.0), element);
		return new ItemBounds(index, Left: origin.X, Top: origin.Y, Width: container.ActualWidth, Height: container.ActualHeight);
	}

	private static DependencyObject? GetParent(DependencyObject node) =>
		node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);

	// The panel that lays out the containers of the control, found below the template of the control.
	private static Panel? FindItemsHost(DependencyObject root)
	{
		int count = VisualTreeHelper.GetChildrenCount(root);

		for (int position = 0; position < count; position++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, position);

			if (child is Panel { IsItemsHost: true } panel)
				return panel;

			if (FindItemsHost(child) is { } found)
				return found;
		}

		return null;
	}

	private static ScrollViewer? FindScrollViewer(DependencyObject root)
	{
		int count = VisualTreeHelper.GetChildrenCount(root);

		for (int position = 0; position < count; position++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, position);

			if (child is ScrollViewer viewer)
				return viewer;

			if (FindScrollViewer(child) is { } found)
				return found;
		}

		return null;
	}

	private sealed class Subscription(Action detach) : IDisposable
	{
		public void Dispose() => detach();
	}
}
