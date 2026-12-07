#if AVALONIA
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows where a drop lands over an items control: a line between items, a highlight and the text beside the pointer.
/// </summary>
/// <param name="element">The control the indicator belongs to.</param>
/// <param name="layout">The layout that gives the bounds of the items.</param>
/// <remarks>
/// <para>
/// The three elements are the lookless controls of this package in an adorner over the control, so a theme
/// or a style of a host changes their look and the presenter only places them. The adorner exists while a drag
/// is over the control, and it clips to the bounds of the control. A control that has no adorner layer above it shows
/// no indicator and still takes the drop.
/// </para>
/// <para>
/// The members belong to the UI thread.
/// </para>
/// </remarks>
internal sealed class DropIndicatorPresenter(Element element, IItemsLayout layout)
{
	private const double HintOffsetX = 16.0;
	private const double HintOffsetY = 18.0;
	private const double HintAboveGap = 4.0;

	/// <summary>The adorner that holds the indicator, or <see langword="null"/> while none is shown.</summary>
	internal DropAdorner? Adorner { get; private set; }

	/// <summary>Draws the state of a drag over the control.</summary>
	/// <param name="state">What the pointer is doing over the control.</param>
	/// <param name="pointerX">The horizontal position of the pointer relative to the control.</param>
	/// <param name="pointerY">The vertical position of the pointer relative to the control.</param>
	internal void Update(DropState state, double pointerX, double pointerY)
	{
		if (!state.IsOver)
		{
			Hide();
			return;
		}

		Adorner ??= ItemsControlSeam.OpenAdorner(element);

		if (Adorner is not { } adorner)
			return;

		bool isAccepted = state.IsAccepted;

		ShowLine(adorner, isVisible: isAccepted && state.Indicator == DropIndicatorKind.Line, state);

		ShowHighlight(
			adorner,
			isVisible: isAccepted && state.Indicator is DropIndicatorKind.Item or DropIndicatorKind.Subtree or DropIndicatorKind.Target,
			state
		);

		ShowHint(adorner, text: state.Hint, effect: state.Effect, pointerX, pointerY);
	}

	/// <summary>
	/// Shows a text beside the pointer and nothing else, for a drag the control refuses before any policy was asked.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="pointerX">The horizontal position of the pointer relative to the control.</param>
	/// <param name="pointerY">The vertical position of the pointer relative to the control.</param>
	internal void ShowMessage(string text, double pointerX, double pointerY)
	{
		Adorner ??= ItemsControlSeam.OpenAdorner(element);

		if (Adorner is not { } adorner)
			return;

		adorner.HideLine();
		adorner.HideHighlight();

		ShowHint(adorner, text, effect: TransferEffects.None, pointerX, pointerY);
	}

	/// <summary>Removes the indicator.</summary>
	internal void Hide()
	{
		Adorner?.Close();
		Adorner = null;
	}

	private void ShowLine(DropAdorner adorner, bool isVisible, DropState state)
	{
		if (!isVisible || layout.GetBounds(state.IndicatorIndex) is not { } bounds)
		{
			adorner.HideLine();
			return;
		}

		bool isHorizontal = layout.IsHorizontal;
		bool isRightToLeft = ItemsControlSeam.IsRightToLeft(element);

		double thickness = adorner.Line.Thickness;

		if (!isHorizontal)
		{
			double y = state.IsIndicatorBelow ? bounds.Top + bounds.Height : bounds.Top;
			double indent = layout.GetLevelOffset(state.IndicatorIndex, state.IndicatorLevel);

			adorner.PlaceLine(
				left: bounds.Left + indent,
				top: y - (thickness / 2.0),
				length: Math.Max(0.0, bounds.Width - indent),
				isVertical: false
			);

			return;
		}

		bool isAtLeft = state.IsIndicatorBelow == isRightToLeft;
		double x = isAtLeft ? bounds.Left : bounds.Left + bounds.Width;

		// The line is a bar of one height, so a vertical one is the same bar turned a quarter around its middle.
		adorner.PlaceLine(
			left: x - (bounds.Height / 2.0),
			top: bounds.Top + (bounds.Height / 2.0) - (thickness / 2.0),
			length: bounds.Height,
			isVertical: true
		);
	}

	private void ShowHighlight(DropAdorner adorner, bool isVisible, DropState state)
	{
		if (!isVisible)
		{
			adorner.HideHighlight();
			return;
		}

		if (state.Indicator == DropIndicatorKind.Target)
		{
			(double width, double height) = ItemsControlSeam.GetSize(element);
			adorner.PlaceHighlight(left: 0.0, top: 0.0, width, height);

			return;
		}

		if (layout.GetHighlightBounds(state.IndicatorIndex, Math.Max(state.IndicatorCount, 1)) is { } bounds)
			adorner.PlaceHighlight(left: bounds.Left, top: bounds.Top, width: bounds.Width, height: bounds.Height);
		else
			adorner.HideHighlight();
	}

	private void ShowHint(DropAdorner adorner, string? text, TransferEffects effect, double pointerX, double pointerY)
	{
		if (string.IsNullOrEmpty(text))
		{
			adorner.HideHint();
			return;
		}

		// The preview of the drag stands at the pointer plus 16 and 16, so the hint begins below it, or above the pointer when it does not fit.
		adorner.PlaceHint(
			text,
			effect,
			left: pointerX + HintOffsetX,
			top: pointerY + HintOffsetY + DragPreviewPresenter.ShownHeight,
			aboveBottom: pointerY - HintAboveGap
		);
	}
}
