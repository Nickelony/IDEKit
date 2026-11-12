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
/// <summary>Draws where a drop would land: a line between rows, a highlight of the rows it goes inside, and the text of the decision.</summary>
internal sealed class TreeListDropOverlay
{
	private readonly Border _line = new() { Height = 2.0, IsHitTestVisible = false };
	private readonly Border _highlight = new() { BorderThickness = new Thickness(1.0), IsHitTestVisible = false };
	private readonly Border _hintFrame = new() { Padding = new Thickness(left: 6.0, top: 2.0, right: 6.0, bottom: 2.0), IsHitTestVisible = false };

	private readonly TextBlock _hint = new();

	internal TreeListDropOverlay(Canvas canvas)
	{
		_hintFrame.Child = _hint;

		foreach (Element element in new Element[] { _highlight, _line, _hintFrame })
		{
			TreeListSeam.SetVisible(element, false);
			TreeListSeam.SetZIndex(element, 10);
			canvas.Children.Add(element);
		}
	}

	internal void Update(TreeListDragState state, TreeListViewLayout layout, double offset, double height, double pointerX, double pointerY, TreeListTheme theme)
	{
		bool over = state.IsOver && state.IsAccepted;

		ShowLine(visible: over && state.Indicator == DropIndicatorKind.Line, state, layout, offset, theme);
		ShowHighlight(over, state, layout, offset, height, theme);
		ShowHint(state, pointerX, pointerY, width: layout.Width, theme);
	}

	private void ShowLine(bool visible, TreeListDragState state, TreeListViewLayout layout, double offset, TreeListTheme theme)
	{
		TreeListSeam.SetVisible(_line, visible);

		if (!visible)
			return;

		double left = (state.IndicatorLevel * layout.IndentWidth) + TreeListRowElement.ExpanderWidth;

		_line.Background = theme.DropLine;
		_line.Width = Math.Max(0.0, layout.Width - left);

		Canvas.SetLeft(_line, left);
		Canvas.SetTop(_line, ((state.IndicatorRowIndex + (state.IsIndicatorBelow ? 1 : 0)) * layout.RowHeight) - offset - 1.0);
	}

	private void ShowHighlight(bool over, TreeListDragState state, TreeListViewLayout layout, double offset, double height, TreeListTheme theme)
	{
		bool visible = over && state.Indicator is DropIndicatorKind.Row or DropIndicatorKind.Subtree or DropIndicatorKind.Root;

		TreeListSeam.SetVisible(_highlight, visible);

		if (!visible)
			return;

		bool isRoot = state.Indicator == DropIndicatorKind.Root;
		int rows = state.Indicator == DropIndicatorKind.Subtree ? Math.Max(state.IndicatorRowCount, 1) : 1;

		_highlight.Background = theme.DropHighlightBackground;
		_highlight.BorderBrush = theme.DropHighlightBorder;
		_highlight.Width = layout.Width;
		_highlight.Height = isRoot ? height : rows * layout.RowHeight;

		Canvas.SetLeft(_highlight, 0.0);
		Canvas.SetTop(_highlight, isRoot ? 0.0 : (state.IndicatorRowIndex * layout.RowHeight) - offset);
	}

	private void ShowHint(TreeListDragState state, double pointerX, double pointerY, double width, TreeListTheme theme)
	{
		bool visible = state.IsOver && !string.IsNullOrEmpty(state.Text);

		TreeListSeam.SetVisible(_hintFrame, visible);

		if (!visible)
			return;

		_hint.Text = state.Text;
		_hint.Foreground = theme.PreviewForeground;
		_hintFrame.Background = theme.PreviewBackground;

		Canvas.SetLeft(_hintFrame, Math.Max(0.0, Math.Min(pointerX + 16.0, width - 120.0)));
		Canvas.SetTop(_hintFrame, pointerY + 18.0);
	}
}
