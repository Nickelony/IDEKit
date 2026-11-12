#if AVALONIATREELIST
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
using Element = Avalonia.Controls.Control;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Element = System.Windows.FrameworkElement;
#endif // AVALONIATREELIST

#if AVALONIATREELIST

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif

/// <summary>The elements of one row of the list: an indent, an expander, an icon and a label, reused for whichever row is on screen.</summary>
internal sealed class TreeListRowVisual
{
	internal const double ExpanderWidth = 16.0;
	internal const double IconWidth = 20.0;

	private readonly TreeListRowElement _root;
	private readonly Border _indent = new();

	private readonly TextBlock _expander = new() { Width = ExpanderWidth, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
	private readonly TextBlock _icon = new() { Width = IconWidth, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

	private readonly StackPanel _label = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

	internal TreeListRowVisual(TreeListView view)
	{
		StackPanel panel = new() { Orientation = Orientation.Horizontal };

		panel.Children.Add(_indent);
		panel.Children.Add(_expander);
		panel.Children.Add(_icon);
		panel.Children.Add(_label);

		_root = new TreeListRowElement(view) { Child = panel, BorderThickness = new Thickness(1.0), Background = Brushes.Transparent };
	}

	/// <summary>The element to place in the list.</summary>
	internal TreeListRowElement Element => _root;

	/// <summary>The index of the row that the visual shows, or -1 while it is unused.</summary>
	internal int RowIndex { get; private set; } = -1;

	internal void Bind(TreeListRow row, TreeListViewLayout layout, TreeListTheme theme, bool listHasFocus, string iconGlyph)
	{
		RowIndex = row.Index;
		_root.Height = layout.RowHeight;
		_root.Width = layout.Width;
		_indent.Width = row.Depth * layout.IndentWidth;

		Brush foreground = row.IsSelected ? (listHasFocus ? theme.SelectionForeground : theme.Foreground) : theme.Foreground;
		Brush muted = row.IsSelected && listHasFocus ? theme.SelectionForeground : theme.SecondaryForeground;

		bool isItem = row.Kind == TreeListRowKind.Item;

		_root.Background = row.IsSelected ? (listHasFocus ? theme.SelectionBackground : theme.InactiveSelectionBackground) : Brushes.Transparent;
		_root.BorderBrush = row.IsFocused && listHasFocus ? theme.FocusBorder : Brushes.Transparent;

		_expander.Text = row.IsExpandable ? (row.IsExpanded ? "\u25BE" : "\u25B8") : string.Empty;
		_expander.Foreground = muted;
		_icon.Text = iconGlyph;
		_icon.Foreground = isItem ? foreground : muted;

		BindLabel(row, isItem ? foreground : muted);
		TreeListSeam.SetToolTip(_root, row.Descriptor.Tooltip);
		_root.SetRow(row, listHasFocus);
	}

	internal void Clear()
	{
		RowIndex = -1;
		_root.SetRow(null, listHasFocus: false);
	}

	/// <summary>Gets the index of the segment of a compact label under a horizontal position, or -1 when the label has no segments.</summary>
	/// <param name="x">The position relative to the left edge of the row.</param>
	/// <param name="row">The row that the visual shows.</param>
	/// <param name="layout">The measures of the list.</param>
	internal int GetSegmentAt(double x, TreeListRow row, TreeListViewLayout layout)
	{
		if (row.Descriptor.Segments.Count < 2)
			return -1;

		double left = (row.Depth * layout.IndentWidth) + ExpanderWidth + IconWidth;

		for (int index = 0; index < _label.Children.Count; index++)
		{
			double width = TreeListSeam.GetWidth((Element)_label.Children[index]);

			if (index % 2 == 0 && x < left + width)
				return index / 2;

			left += width;
		}

		return row.Descriptor.Segments.Count - 1;
	}

	private void BindLabel(TreeListRow row, Brush foreground)
	{
		IReadOnlyList<string> segments = row.Descriptor.Segments.Count > 1 ? row.Descriptor.Segments : [row.Descriptor.Label];
		int needed = (segments.Count * 2) - 1;

		while (_label.Children.Count < needed)
			_label.Children.Add(new TextBlock { VerticalAlignment = VerticalAlignment.Center });

		while (_label.Children.Count > needed)
			_label.Children.RemoveAt(_label.Children.Count - 1);

		for (int index = 0; index < needed; index++)
		{
			TextBlock block = (TextBlock)_label.Children[index];

			block.Text = index % 2 == 0 ? segments[index / 2] : "/";
			block.Foreground = foreground;

			TreeListSeam.SetItalic(block, row.Kind != TreeListRowKind.Item || row.Descriptor.IsReadOnly);
		}
	}
}
