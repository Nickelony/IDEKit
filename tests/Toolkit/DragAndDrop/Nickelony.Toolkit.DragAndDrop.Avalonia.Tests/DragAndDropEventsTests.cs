using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.VisualTree;
using AvaloniaDragDrop = Avalonia.Input.DragDrop;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

/// <summary>
/// Drives the attached behavior with the events that the headless platform raises through the real drag device,
/// with no seam between the events and the handler, and runs one whole drag from a press to the drop.
/// </summary>
[TestClass]
public sealed class DragAndDropEventsTests
{
	private static readonly DataFormat<string> s_descriptorFormat = DataFormat.CreateStringApplicationFormat(DragHub.DescriptorFormatName);

	private static ListBox CreateList(out ObservableCollection<string> items, DragHub? hub = null)
	{
		items = ["a", "b", "c", "d"];

		ListBox list = new()
		{
			ItemsSource = items,
			Height = 160.0,
			SelectionMode = SelectionMode.Multiple,
		};

		DragAndDropBehavior.SetHub(list, hub);
		DragAndDropBehavior.SetIsDragSource(list, true);
		DragAndDropBehavior.SetIsDropTarget(list, true);

		return list;
	}

	private static DataTransfer CreateData(SystemDragRequest request)
	{
		DataTransfer data = new();

		data.Add(DataTransferItem.Create(s_descriptorFormat, request.DescriptorText));

		return data;
	}

	private static Point Center(ListBox list, int index, double along)
	{
		ItemBounds bounds = ItemsControlSeam.GetBounds(list, index)!.Value;

		// The events of the drag device name a position in the window, and the list sits in the middle of it.
		return AvaloniaToolkitTestHost.TranslatePointTo(
			list,
			new Point(bounds.Left + (bounds.Width / 2.0), bounds.Top + (bounds.Height * along)),
			TopLevel.GetTopLevel(list)!
		);
	}

	[TestMethod]
	public void AltDownOnAComboBoxInsideAnItem_OpensTheDropDown_AndReordersNothing()
	{
		ObservableCollection<string> items = ["a", "b", "c"];

		ListBox list = new() { ItemsSource = items, Height = 200.0 };

		list.ItemTemplate = new FuncDataTemplate<string>(
			(item, _) =>
				new ComboBox
				{
					ItemsSource = new[] { "x", "y" },
					Tag = item,
					Width = 80.0,
				}
		);

		DragAndDropBehavior.SetIsDragSource(list, true);
		DragAndDropBehavior.SetIsDropTarget(list, true);

		using HostWindow window = AvaloniaToolkitTestHost.ShowInHostWindow(list);

		list.SelectedIndex = 0;
		DispatcherTestHelpers.PumpUntilIdle();

		ComboBox combo = list.GetVisualDescendants().OfType<ComboBox>().First(box => (string?)box.Tag == "a");

		Assert.IsTrue(combo.Focus());
		DispatcherTestHelpers.PumpUntilIdle();

		window.KeyPress(key: Key.Down, modifiers: RawInputModifiers.Alt, physicalKey: PhysicalKey.ArrowDown, keySymbol: null);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(combo.IsDropDownOpen, "Alt+Down on the focused combo box opens it.");
		Assert.AreSequenceEqual(["a", "b", "c"], [.. items]);
	}

	[TestMethod]
	public void AltDownOnTheListItself_StillReordersTheSelectedItem()
	{
		DragHub hub = new();
		ListBox list = CreateList(out ObservableCollection<string> items, hub);

		using HostWindow window = AvaloniaToolkitTestHost.ShowInHostWindow(list);

		list.SelectedIndex = 0;
		Assert.IsTrue(list.ContainerFromIndex(0)!.Focus());
		DispatcherTestHelpers.PumpUntilIdle();

		window.KeyPress(key: Key.Down, modifiers: RawInputModifiers.Alt, physicalKey: PhysicalKey.ArrowDown, keySymbol: null);
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreSequenceEqual(["b", "a", "c", "d"], [.. items]);
	}

	[TestMethod]
	public void TheEventsOfTheDragDevice_ReorderTheList_AndAHandOverBetweenTwoItemsEndsNoHover()
	{
		DragHub hub = new();
		ListBox list = CreateList(out ObservableCollection<string> items, hub);

		using HostWindow window = AvaloniaToolkitTestHost.ShowInHostWindow(list);

		SystemDragRequest request = new DragSourceCoordinator(hub, new ListDragSourcePolicy()).StartDrag(
			source: list,
			items: ["a"],
			itemType: typeof(string),
			firstItemLabel: "a",
			keys: null,
			origin: items
		)!;

		List<DragDropEffects> effects = [];

		window.AddHandler(AvaloniaDragDrop.DragOverEvent, (_, e) => effects.Add(e.DragEffects), handledEventsToo: true);
		window.AddHandler(AvaloniaDragDrop.DropEvent, (_, e) => effects.Add(e.DragEffects), handledEventsToo: true);

		DragDropEffects allowed = DragDropEffects.Move | DragDropEffects.Copy;
		DragAndDropAttacher attacher = DragAndDropBehavior.GetAttacher(list)!;

		window.DragDrop(
			point: Center(list, index: 2, along: 0.75),
			type: RawDragEventType.DragEnter,
			data: CreateData(request),
			effects: allowed,
			modifiers: RawInputModifiers.None
		);

		Assert.IsTrue(attacher.State.IsOver);
		Assert.AreEqual(DropIndicatorKind.Line, attacher.State.Indicator);

		// A hand over arrives as the leave of one item and the enter of the next.
		window.DragDrop(
			point: Center(list, index: 2, along: 0.75),
			type: RawDragEventType.DragLeave,
			data: CreateData(request),
			effects: allowed,
			modifiers: RawInputModifiers.None
		);

		window.DragDrop(
			point: Center(list, index: 3, along: 0.25),
			type: RawDragEventType.DragEnter,
			data: CreateData(request),
			effects: allowed,
			modifiers: RawInputModifiers.None
		);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(attacher.State.IsOver);
		Assert.IsNotNull(attacher.Adorner);

		window.DragDrop(
			point: Center(list, index: 3, along: 0.25),
			type: RawDragEventType.DragLeave,
			data: CreateData(request),
			effects: allowed,
			modifiers: RawInputModifiers.None
		);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(attacher.State.IsOver, "A leave that no enter follows ends the hover.");
		Assert.IsNull(attacher.Adorner);

		window.DragDrop(
			point: Center(list, index: 2, along: 0.75),
			type: RawDragEventType.DragOver,
			data: CreateData(request),
			effects: allowed,
			modifiers: RawInputModifiers.None
		);

		window.DragDrop(
			point: Center(list, index: 2, along: 0.75),
			type: RawDragEventType.Drop,
			data: CreateData(request),
			effects: allowed,
			modifiers: RawInputModifiers.None
		);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(DragDropEffects.Move, effects[^1]);
		Assert.AreEqual("b,c,a,d", string.Join(",", items));
	}

	[TestMethod]
	public void AWholeDragFromAPress_ToTheRelease_ReordersTheList()
	{
		DragHub hub = new();
		ListBox list = CreateList(out ObservableCollection<string> items, hub);
		List<Exception> faults = [];

		DragAndDropBehavior.SetReportFault(list, faults.Add);

		using HostWindow window = AvaloniaToolkitTestHost.ShowInHostWindow(list);

		Point from = Center(list, index: 0, along: 0.5);
		Point to = Center(list, index: 2, along: 0.75);

		window.MouseDown(from, MouseButton.Left);
		window.MouseMove(new Point(from.X + 12.0, from.Y + 12.0), RawInputModifiers.LeftMouseButton);

		Assert.IsNotNull(hub.Active, "The press and the move past the threshold start the drag. " + string.Join(" ; ", faults));

		window.MouseMove(new Point(to.X, to.Y - 4.0), RawInputModifiers.LeftMouseButton);
		window.MouseMove(to, RawInputModifiers.LeftMouseButton);

		DispatcherTestHelpers.PumpUntilIdle();

		DragAndDropAttacher attacher = DragAndDropBehavior.GetAttacher(list)!;

		Assert.IsTrue(attacher.State.IsOver, "The drag started from the press and reached the list.");
		Assert.AreEqual(2, attacher.State.IndicatorIndex);

		window.MouseUp(to, MouseButton.Left);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("b,c,a,d", string.Join(",", items));
	}

	[TestMethod]
	public void TheEventsOfTheDragDevice_DropANodeInsideAGroupOfATreeView()
	{
		DragHub hub = new();

		FakeNode group = new("group", isGroup: true);
		FakeNode leaf = new("leaf");
		FakeNode other = new("other", isGroup: true);

		group.Children!.Add(new FakeNode("child"));

		ObservableCollection<FakeNode> roots = [group, leaf, other];
		TreeView tree = new() { ItemsSource = roots, Height = 200.0 };

		tree.DataTemplates.Add(new FuncTreeDataTemplate<FakeNode>((node, _) => new TextBlock { Text = node.Name }, node => node.Children ?? []));

		DragAndDropBehavior.SetHub(tree, hub);
		DragAndDropBehavior.SetIsDropTarget(tree, true);

		using HostWindow window = AvaloniaToolkitTestHost.ShowInHostWindow(tree);

		SystemDragRequest request = new DragSourceCoordinator(hub, new ListDragSourcePolicy()).StartDrag(
			source: tree,
			items: [leaf],
			itemType: typeof(FakeNode),
			firstItemLabel: "leaf",
			keys: null,
			origin: roots
		)!;

		List<TreeRow> rows = [];

		ItemsControlSeam.GetTreeRows(tree, rows);

		ItemBounds target = rows.Single(row => ReferenceEquals(row.Item, other)).Bounds;

		Point inside = AvaloniaToolkitTestHost.TranslatePointTo(
			tree,
			new Point(target.Left + 30.0, target.Top + (target.Height / 2.0)),
			TopLevel.GetTopLevel(tree)!
		);

		DragDropEffects allowed = DragDropEffects.Move | DragDropEffects.Copy;

		window.DragDrop(
			point: inside,
			type: RawDragEventType.DragEnter,
			data: CreateData(request),
			effects: allowed,
			modifiers: RawInputModifiers.None
		);

		DragAndDropAttacher attacher = DragAndDropBehavior.GetAttacher(tree)!;

		Assert.AreEqual(DropIndicatorKind.Item, attacher.State.Indicator, "The middle of a group is a drop inside it.");

		window.DragDrop(point: inside, type: RawDragEventType.Drop, data: CreateData(request), effects: allowed, modifiers: RawInputModifiers.None);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("group,other", string.Join(",", roots));
		Assert.AreEqual("leaf", string.Join(",", other.Children!));
	}
}
