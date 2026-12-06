using System.Collections;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

/// <summary>
/// Gives the shared items-control handler its Avalonia calls: the pointer events, the containers of an items control,
/// its selection and scroll.
/// </summary>
/// <remarks>
/// <para>
/// The engine packages declare the same members, so the shared source reads one set of names.
/// Avalonia numbers the containers of a control by the items it shows, and a recycled container that a virtualizing
/// panel keeps is hidden and has no index.
/// </para>
/// <para>
/// This file never names the Avalonia <c>DragDrop</c> class, which <c>DragAndDropSeam</c> owns.
/// </para>
/// </remarks>
internal static class ItemsControlSeam
{
	private const double DragThreshold = 4.0;
	private const double FallbackItemExtent = 20.0;

	internal static IDisposable AttachSource(
		Element element,
		Func<SourceInput, bool> pressed,
		Action<SourceInput> moved,
		Action<SourceInput> released,
		Func<int, bool> reordered
	)
	{
		void HandlePressed(object? sender, PointerPressedEventArgs e)
		{
			if (!e.GetCurrentPoint(element).Properties.IsLeftButtonPressed)
				return;

			if (pressed(Read(e, element, isPrimaryDown: true)))
				e.Handled = true;
		}

		void HandleMoved(object? sender, PointerEventArgs e) =>
			moved(Read(e, element, isPrimaryDown: e.GetCurrentPoint(element).Properties.IsLeftButtonPressed));

		void HandleReleased(object? sender, PointerReleasedEventArgs e)
		{
			if (e.InitialPressMouseButton == MouseButton.Left)
				released(Read(e, element, isPrimaryDown: false));
		}

		void HandleKeyDown(object? sender, KeyEventArgs e)
		{
			// Alt+Up and Alt+Down belong to a control inside an item that uses them, such as a combo box, which opens its drop-down with them.
			if (e.KeyModifiers != KeyModifiers.Alt || e.Key is not (Key.Up or Key.Down) || IsInteractive(e.Source, element))
				return;

			if (reordered(e.Key == Key.Up ? -1 : 1))
				e.Handled = true;
		}

		element.AddHandler(InputElement.PointerPressedEvent, HandlePressed, RoutingStrategies.Tunnel);

		element.AddHandler(
			routedEvent: InputElement.PointerMovedEvent,
			handler: HandleMoved,
			routes: RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
			handledEventsToo: true
		);

		element.AddHandler(
			routedEvent: InputElement.PointerReleasedEvent,
			handler: HandleReleased,
			routes: RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
			handledEventsToo: true
		);

		element.AddHandler(InputElement.KeyDownEvent, HandleKeyDown, RoutingStrategies.Tunnel);

		return new Subscription(() =>
		{
			element.RemoveHandler(InputElement.PointerPressedEvent, HandlePressed);
			element.RemoveHandler(InputElement.PointerMovedEvent, HandleMoved);
			element.RemoveHandler(InputElement.PointerReleasedEvent, HandleReleased);
			element.RemoveHandler(InputElement.KeyDownEvent, HandleKeyDown);
		});
	}

	internal static bool IsItemsControl(Element element) => element is ItemsControl;

	internal static IList? GetList(Element element) =>
		element is ItemsControl control ? control.ItemsSource as IList ?? (control.ItemsSource is null ? control.Items : null) : null;

	internal static int GetItemCount(Element element) => element is ItemsControl control ? control.ItemCount : 0;

	internal static object? GetItem(Element element, int index) =>
		element is ItemsControl control && index >= 0 && index < control.ItemCount ? control.Items[index] : null;

	// Avalonia has no sorting or grouping of a plain list, so the items always sit in the order of the source.
	internal static bool HasOrderedView(Element element) => false;

	internal static bool IsHorizontal(Element element)
	{
		return element is ItemsControl { ItemsPanelRoot: { } host }
			&& host switch
			{
				StackPanel panel => panel.Orientation == Orientation.Horizontal,
				VirtualizingStackPanel panel => panel.Orientation == Orientation.Horizontal,
				WrapPanel panel => panel.Orientation == Orientation.Horizontal,
				_ => false,
			};
	}

	internal static bool IsRightToLeft(Element element) => element.FlowDirection == FlowDirection.RightToLeft;

	internal static (double Width, double Height) GetSize(Element element) => (element.Bounds.Width, element.Bounds.Height);

	internal static object? GetDataContext(Element element) => element.DataContext;

	internal static void Focus(Element element) => _ = element.Focus();

	internal static void GetRealizedBounds(Element element, List<ItemBounds> bounds)
	{
		bounds.Clear();

		if (element is not ItemsControl { ItemsPanelRoot: { } host } control)
			return;

		foreach (Control child in host.Children)
		{
			if (!child.IsVisible)
				continue;

			int index = control.IndexFromContainer(child);

			if (index >= 0 && Measure(child, index, element) is { } measured)
				bounds.Add(measured);
		}
	}

	internal static ItemBounds? GetBounds(Element element, int index) =>
		element is ItemsControl control && control.ContainerFromIndex(index) is { } container ? Measure(container, index, element) : null;

	// A list box keeps a selection model of its own, and the other selecting controls hold one index.
	internal static IReadOnlyList<object> GetSelectedItems(Element element)
	{
		if (element is not SelectingItemsControl selecting)
			return [];

		IEnumerable<int> indexes =
			selecting is ListBox listBox ? listBox.Selection.SelectedIndexes
			: selecting.SelectedIndex >= 0 ? [selecting.SelectedIndex]
			: [];

		// The selection model lists the indexes in ascending order, which is the order the control shows.
		List<object> items = [];

		foreach (int index in indexes)
		{
			if (index >= 0 && index < selecting.ItemCount && selecting.Items[index] is { } item)
				items.Add(item);
		}

		return items;
	}

	internal static bool IsSelected(Element element, int index)
	{
		return element switch
		{
			ListBox listBox => listBox.Selection.IsSelected(index),
			SelectingItemsControl selecting => selecting.SelectedIndex == index,
			_ => false,
		};
	}

	internal static void SelectOnly(Element element, int index)
	{
		if (element is SelectingItemsControl selecting)
			selecting.SelectedIndex = index;
	}

	internal static void ToggleSelection(Element element, int index)
	{
		if (element is ListBox listBox)
		{
			if (listBox.Selection.IsSelected(index))
				listBox.Selection.Deselect(index);
			else
				listBox.Selection.Select(index);
		}
		else if (element is SelectingItemsControl selecting)
		{
			selecting.SelectedIndex = selecting.SelectedIndex == index ? -1 : index;
		}
	}

	internal static void SelectItems(Element element, IReadOnlyList<object> items)
	{
		if (element is ListBox listBox)
		{
			listBox.Selection.BeginBatchUpdate();

			try
			{
				listBox.Selection.Clear();

				foreach (object item in items)
				{
					int index = IndexOfInstance(listBox, item);

					if (index >= 0)
						listBox.Selection.Select(index);
				}
			}
			finally
			{
				listBox.Selection.EndBatchUpdate();
			}
		}
		else if (element is SelectingItemsControl selecting && items.Count > 0)
		{
			selecting.SelectedIndex = IndexOfInstance(selecting, items[0]);
		}
	}

	// The place of an item that two equal items share goes to the instance that was asked for, and an equal item stands in only for an instance the control lacks.
	private static int IndexOfInstance(ItemsControl control, object item)
	{
		for (int index = 0; index < control.ItemCount; index++)
		{
			if (ReferenceEquals(control.Items[index], item))
				return index;
		}

		return control.Items.IndexOf(item);
	}

	internal static bool IsTree(Element element) => element is TreeView;

	// The rows of a tree are its shown nodes in drawing order: a node shows its children only while it is expanded. The header of a node is the row, because
	// the container of a node also holds the containers of its children.
	internal static void GetTreeRows(Element element, List<TreeRow> rows)
	{
		rows.Clear();

		if (element is TreeView tree)
			AddTreeRows(parent: tree, siblings: GetList(tree), depth: 0, parentRow: -1, element, rows);
	}

	internal static void ExpandRow(Element element, object container)
	{
		if (container is not TreeViewItem item)
			return;

		item.IsExpanded = true;

		// The children get their containers at the next layout.
		element.UpdateLayout();
	}

	internal static bool IsRowSelected(Element element, object container, object? item) =>
		element is TreeView tree && item is not null && tree.SelectedItems is { } selected && selected.Contains(item);

	internal static void SelectRowOnly(Element element, object container, object? item)
	{
		if (element is TreeView tree && item is not null)
			tree.SelectedItem = item;
	}

	internal static void ToggleRow(Element element, object container, object? item)
	{
		if (element is not TreeView { SelectedItems: { } selected } || item is null)
			return;

		if (selected.Contains(item))
			selected.Remove(item);
		else
			selected.Add(item);
	}

	internal static IReadOnlyList<object> GetSelectedTreeItems(Element element) =>
		element is TreeView { SelectedItems: { } selected } ? [.. selected.Cast<object?>().OfType<object>()] : [];

	internal static void SelectRows(Element element, IReadOnlyList<TreeRow> rows)
	{
		if (element is not TreeView { SelectedItems: { } selected })
			return;

		selected.Clear();

		foreach (TreeRow row in rows)
		{
			if (row.Item is { } item)
				selected.Add(item);
		}
	}

	private static void AddTreeRows(ItemsControl parent, IList? siblings, int depth, int parentRow, Element element, List<TreeRow> rows)
	{
		for (int position = 0; position < parent.ItemCount; position++)
		{
			if (parent.ContainerFromIndex(position) is not TreeViewItem container)
				continue;

			object? item = parent.Items[position];

			// A node that a template built takes drops inside only when the template gave it a list of children, and a node that is a container
			// holds its own items.
			IList? children =
				container.ItemsSource as IList ?? (container.ItemsSource is null && ReferenceEquals(item, container) ? container.Items : null);

			Control header =
				container.GetVisualDescendants().OfType<Control>().FirstOrDefault(candidate => candidate.Name == "PART_Header") ?? container;

			if (header.TranslatePoint(new Point(0.0, 0.0), element) is not { } origin)
				continue;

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
					Bounds: new ItemBounds(Index: row, Left: origin.X, Top: origin.Y, Width: header.Bounds.Width, Height: header.Bounds.Height)
				)
			);

			if (container.IsExpanded)
				AddTreeRows(parent: container, siblings: children, depth: depth + 1, parentRow: row, element, rows);
		}
	}

	// The scroll viewer of Avalonia scrolls by pixel.
	internal static double GetScrollUnit(Element element, bool isHorizontal) => 1.0;

	internal static bool ScrollBy(Element element, double amount, bool isHorizontal)
	{
		if (FindScrollViewer(element) is not { } viewer)
			return false;

		double before = isHorizontal ? viewer.Offset.X : viewer.Offset.Y;
		double maxOffset = isHorizontal ? viewer.Extent.Width - viewer.Viewport.Width : viewer.Extent.Height - viewer.Viewport.Height;
		double target = Math.Clamp(before + amount, 0.0, Math.Max(0.0, maxOffset));

		if (target == before)
			return false;

		viewer.Offset = isHorizontal ? new Vector(target, viewer.Offset.Y) : new Vector(viewer.Offset.X, target);

		// The containers move with the offset at the next layout, and the caller measures them again right after.
		element.UpdateLayout();

		return true;
	}

	internal static (double X, double Y) GetDragThreshold() => (DragThreshold, DragThreshold);

	// A press or a key on a control that handles the input itself belongs to that control.
	internal static bool IsInteractive(object? source, Element boundary)
	{
		for (var node = source as Visual; node is not null && !ReferenceEquals(node, boundary); node = node.GetVisualParent())
		{
			if (
				node
				is ScrollBar
					or Thumb
					or TextBox
					or Slider
					or ComboBox
					or DatePicker
					or CalendarDatePicker
					or Button
					or ToggleButton
					or MenuItem
					or NumericUpDown
			)
			{
				return true;
			}
		}

		return false;
	}

	// The nearest source takes the press.
	internal static bool HasNearerSource(object? source, Element boundary)
	{
		for (var node = source as Visual; node is not null && !ReferenceEquals(node, boundary); node = node.GetVisualParent())
		{
			if (node is Control control && DragAndDropBehavior.GetIsDragSource(control))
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
		// not reach it. The indicator takes the value of each of its keys from the element once, in the variant of the element, and the templates
		// still refer to the keys.
		foreach (string key in DragAndDropResourceKeys.IndicatorKeys)
		{
			if (element.TryFindResource(key, element.ActualThemeVariant, out object? value) && value is not null)
				adorner.Resources[key] = value;
		}

		layer.Children.Add(adorner);

		return adorner;
	}

	// An enter of the next item follows the leave of the last at once, and what the dispatcher holds at input priority runs after both.
	internal static void Post(Element element, Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.Input);

	private static SourceInput Read(PointerEventArgs e, Element element, bool isPrimaryDown)
	{
		Point position = e.GetPosition(element);

		return new SourceInput(
			X: position.X,
			Y: position.Y,
			Modifiers: ReadModifiers(e.KeyModifiers, OperatingSystem.IsMacOS()),
			isPrimaryDown,
			Source: e.Source,
			Event: e
		);
	}

	// The modifier that toggles a selection is the command key of the platform: Control, and Command on macOS, where Avalonia reports it as Meta and
	// the Control key stands for the secondary click. The two swap places there, so the engine-free code reads one meaning.
	internal static InputModifiers ReadModifiers(KeyModifiers keys, bool isMacOS)
	{
		(KeyModifiers command, KeyModifiers other) = isMacOS ? (KeyModifiers.Meta, KeyModifiers.Control) : (KeyModifiers.Control, KeyModifiers.Meta);

		InputModifiers modifiers = InputModifiers.None;

		if (keys.HasFlag(command))
			modifiers |= InputModifiers.Primary;

		if (keys.HasFlag(KeyModifiers.Shift))
			modifiers |= InputModifiers.Shift;

		if (keys.HasFlag(KeyModifiers.Alt))
			modifiers |= InputModifiers.Alt;

		if (keys.HasFlag(other))
			modifiers |= InputModifiers.Secondary;

		return modifiers;
	}

	private static ItemBounds? Measure(Control container, int index, Element element)
	{
		Point? origin = container.TranslatePoint(new Point(0.0, 0.0), element);

		return origin is { } point
			? new ItemBounds(index, Left: point.X, Top: point.Y, Width: container.Bounds.Width, Height: container.Bounds.Height)
			: null;
	}

	private static ScrollViewer? FindScrollViewer(Element element) => element.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

	private sealed class Subscription(Action detach) : IDisposable
	{
		public void Dispose() => detach();
	}
}
