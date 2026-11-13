using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nickelony.CodeKit.Documents.Views.Tabs;

namespace Nickelony.Samples.Wpf;

/// <summary>Draws the groups of an editor layout as tab strips in nested grids, and keeps the strips in step with the layout.</summary>
/// <remarks>
/// The strips and the tab items are the window's to create and to restyle; this type only places them. A tab item that moves to another group
/// keeps its content, so an editor keeps its text and its caret when a tab moves.
/// </remarks>
internal sealed class SampleEditorGroups
{
	private const double SplitterSize = 5;

	private readonly EditorLayout _layout;
	private readonly Func<EditorTab, TabItem> _createTab;
	private readonly Action<EditorGroup, TabControl> _configure;
	private readonly Dictionary<EditorGroup, TabControl> _controls = [];
	private readonly Dictionary<EditorTab, TabItem> _items = [];
	private readonly Dictionary<EditorGroup, int> _numbers = [];
	private readonly List<Grid> _grids = [];
	private readonly ContentControl _host = new();

	private string _shape = string.Empty;

	/// <param name="layout">The layout to draw.</param>
	/// <param name="createTab">Creates the tab item of a tab, with its content, its header and its events.</param>
	/// <param name="configure">Prepares the strip of a new group, such as the handler of its selection.</param>
	internal SampleEditorGroups(EditorLayout layout, Func<EditorTab, TabItem> createTab, Action<EditorGroup, TabControl> configure)
	{
		_layout = layout;
		_createTab = createTab;
		_configure = configure;
	}

	/// <summary>The element that holds the strips, which the window places in its layout.</summary>
	internal UIElement Root => _host;

	/// <summary>Whether a sync is changing the strips, so a selection change that it causes is no choice of the person.</summary>
	internal bool IsSyncing { get; private set; }

	/// <summary>The tab items of every group, which the window restyles after a change.</summary>
	internal IReadOnlyList<TabItem> Items => [.. _items.Values];

	/// <summary>Finds the tab item of a tab.</summary>
	internal TabItem? ItemOf(EditorTab tab) => _items.GetValueOrDefault(tab);

	/// <summary>Finds the strip of a group.</summary>
	internal TabControl? ControlOf(EditorGroup group) => _controls.GetValueOrDefault(group);

	/// <summary>
	/// Makes the strips and their arrangement follow the layout: a new tab gets an item, a closed one loses it, and each strip shows its tab.
	/// </summary>
	internal void Sync()
	{
		IsSyncing = true;

		try
		{
			IReadOnlyList<EditorGroup> groups = _layout.Groups;

			foreach (EditorTab gone in _items.Keys.Where(tab => !tab.IsOpen).ToList())
			{
				foreach (TabControl control in _controls.Values)
					control.Items.Remove(_items[gone]);

				_items.Remove(gone);
			}

			foreach (EditorGroup gone in _controls.Keys.Except(groups).ToList())
				_controls.Remove(gone);

			foreach (EditorGroup group in groups)
				SyncGroup(group);

			Arrange(groups);
		}
		finally
		{
			IsSyncing = false;
		}
	}

	private void SyncGroup(EditorGroup group)
	{
		TabControl control = EnsureControl(group);
		IReadOnlyList<EditorTab> wanted = group.Tabs;

		foreach (TabItem stale in control.Items.Cast<TabItem>().Where(item => !wanted.Contains((EditorTab)item.Tag)).ToList())
			control.Items.Remove(stale);

		for (int index = 0; index < wanted.Count; index++)
		{
			TabItem item = EnsureItem(wanted[index]);
			int current = control.Items.IndexOf(item);

			if (current == index)
				continue;

			if (current >= 0)
				control.Items.RemoveAt(current);

			// A tab that moved from another group leaves that strip first, because an item has one parent.
			foreach (TabControl other in _controls.Values.Where(other => other != control))
				other.Items.Remove(item);

			control.Items.Insert(index, item);
		}

		control.SelectedItem = group.ActiveTab is { } active ? _items[active] : null;
	}

	private TabControl EnsureControl(EditorGroup group)
	{
		if (!_controls.TryGetValue(group, out TabControl? control))
		{
			control = new TabControl { Tag = group };

			_controls[group] = control;
			_numbers[group] = _numbers.Count + 1;

			_configure(group, control);
		}

		return control;
	}

	private TabItem EnsureItem(EditorTab tab)
	{
		if (!_items.TryGetValue(tab, out TabItem? item))
		{
			item = _createTab(tab);
			item.Tag = tab;

			_items[tab] = item;
		}

		return item;
	}

	// The strips go into new grids only when the arrangement changed, so a drag of a splitter holds while tabs open and close.
	private void Arrange(IReadOnlyList<EditorGroup> groups)
	{
		string shape = Describe(_layout.Root);

		if (shape != _shape)
		{
			_shape = shape;

			_host.Content = null;

			foreach (Grid grid in _grids)
				grid.Children.Clear();

			_grids.Clear();

			_host.Content = Build(_layout.Root);
		}

		// With one strip there is nothing to tell apart, and with several the strip of the active group is outlined.
		foreach ((EditorGroup group, TabControl control) in _controls)
		{
			control.BorderThickness = new Thickness(1);
			control.BorderBrush = groups.Count > 1 && group == _layout.ActiveGroup ? SystemColors.HighlightBrush : Brushes.Transparent;
		}
	}

	private string Describe(EditorLayoutNode node)
	{
		return node switch
		{
			EditorSplit split => $"{split.Kind}({Describe(split.First)},{Describe(split.Second)})",
			EditorGroup group => $"{_numbers[group]}",
			_ => string.Empty,
		};
	}

	private UIElement Build(EditorLayoutNode node)
	{
		if (node is EditorGroup group)
			return _controls[group];

		var split = (EditorSplit)node;
		bool isColumns = split.Kind == EditorSplitKind.Right;

		UIElement first = Build(split.First);
		UIElement second = Build(split.Second);

		var grid = new Grid();

		var splitter = new GridSplitter
		{
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			ResizeDirection = isColumns ? GridResizeDirection.Columns : GridResizeDirection.Rows,
		};

		if (isColumns)
		{
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SplitterSize) });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

			Grid.SetColumn(splitter, 1);
			Grid.SetColumn(second, 2);
		}
		else
		{
			grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
			grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(SplitterSize) });
			grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

			Grid.SetRow(splitter, 1);
			Grid.SetRow(second, 2);
		}

		grid.Children.Add(first);
		grid.Children.Add(splitter);
		grid.Children.Add(second);

		_grids.Add(grid);

		return grid;
	}
}
