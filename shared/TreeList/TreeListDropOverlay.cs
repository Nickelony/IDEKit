#if AVALONIA
using Avalonia.Controls;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else
using System.Windows.Controls;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif // AVALONIA
/// <summary>
/// Draws where a drop would land: a line between rows, a highlight of the rows it goes inside, and the text
/// of the decision.
/// </summary>
/// <remarks>
/// The three elements are the lookless controls of the drag and drop package, so a theme or a style of a host changes
/// their look and the overlay only places them.
/// </remarks>
internal sealed class TreeListDropOverlay
{
	private readonly DropLine _line = new();
	private readonly DropHighlight _highlight = new();
	private readonly DropHint _hint = new();

	internal TreeListDropOverlay(Canvas canvas)
	{
		foreach (Element element in new Element[] { _highlight, _line, _hint })
		{
			TreeListSeam.SetVisible(element, false);
			TreeListSeam.SetZIndex(element, 10);
			canvas.Children.Add(element);
		}
	}

	// The hint sits beside the pointer, 16 to the right and 18 below it. The drag preview, when one is shown, stands at 16 and 16, so the hint moves
	// down by the height of the preview and lies below it and not under it. A hint that would leave the canvas there goes above the pointer
	// instead, where no preview stands.
	internal void Update(DropState state, TreeListViewLayout layout, double offset, double height, double pointerX, double pointerY)
	{
		bool over = state.IsOver && state.IsAccepted;

		ShowLine(visible: over && state.Indicator == DropIndicatorKind.Line, state, layout, offset);
		ShowHighlight(over, state, layout, offset, height);
		ShowHint(state, pointerX, pointerY, width: layout.Width, height);
	}

	private void ShowLine(bool visible, DropState state, TreeListViewLayout layout, double offset)
	{
		TreeListSeam.SetVisible(_line, visible);

		if (!visible)
			return;

		double left = (state.IndicatorLevel * layout.IndentWidth) + layout.ExpanderWidth;

		_line.Width = Math.Max(0.0, layout.Width - left);

		Canvas.SetLeft(_line, left);
		Canvas.SetTop(_line, ((state.IndicatorIndex + (state.IsIndicatorBelow ? 1 : 0)) * layout.RowHeight) - offset - (_line.Thickness / 2.0));
	}

	private void ShowHighlight(bool over, DropState state, TreeListViewLayout layout, double offset, double height)
	{
		bool visible = over && state.Indicator is DropIndicatorKind.Item or DropIndicatorKind.Subtree or DropIndicatorKind.Target;

		TreeListSeam.SetVisible(_highlight, visible);

		if (!visible)
			return;

		bool isRoot = state.Indicator == DropIndicatorKind.Target;
		int rows = state.Indicator == DropIndicatorKind.Subtree ? Math.Max(state.IndicatorCount, 1) : 1;

		_highlight.Width = layout.Width;
		_highlight.Height = isRoot ? height : rows * layout.RowHeight;

		Canvas.SetLeft(_highlight, 0.0);
		Canvas.SetTop(_highlight, isRoot ? 0.0 : (state.IndicatorIndex * layout.RowHeight) - offset);
	}

	private void ShowHint(DropState state, double pointerX, double pointerY, double width, double height)
	{
		bool visible = state.IsOver && !string.IsNullOrEmpty(state.Hint);

		TreeListSeam.SetVisible(_hint, visible);

		if (!visible)
			return;

		_hint.Text = state.Hint ?? string.Empty;
		_hint.DropEffect = state.Effect;

		Canvas.SetLeft(_hint, Math.Max(0.0, Math.Min(pointerX + 16.0, width - 120.0)));

		// The preview is read here, where a hint is shown, so a refresh without a hint never looks at it.
		double top = pointerY + 18.0 + DragPreviewPresenter.ShownHeight;
		double hintHeight = TreeListSeam.MeasureHeight(_hint);

		if (top + hintHeight > height)
			top = Math.Max(0.0, pointerY - hintHeight - 4.0);

		Canvas.SetTop(_hint, top);
	}
}
