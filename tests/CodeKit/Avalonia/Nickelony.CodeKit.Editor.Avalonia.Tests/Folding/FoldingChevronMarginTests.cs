using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Folding;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// The AvaloniaEdit binding of the shared <see cref="FoldingChevronMarginTestsBase"/> scenarios; it supplies the Avalonia draw-pass
/// and chevron-counting hooks and presses the margin with a routed pointer event at the pressed row.
/// </summary>
[AvaloniaTestClass]
public sealed class FoldingChevronMarginTests : FoldingChevronMarginTestsBase
{
	protected override DrawingGroup? Draw(FoldingChevronMargin margin)
	{
		var drawing = new DrawingGroup();

		using (DrawingContext drawingContext = drawing.Open())
			margin.Draw(drawingContext);

		return drawing.Children.Count > 0 ? drawing : null;
	}

	protected override int CountChevrons(DrawingGroup drawing) => drawing.Children.Count;

	protected override bool Press(FoldingChevronMargin margin, double rowTop)
	{
		TopLevel root = TopLevel.GetTopLevel(margin) ?? throw new InvalidOperationException("The margin is not in a window.");

		// The event carries the position in the space of the root visual, so the pressed row is translated from the margin's space.
		Point rootPosition =
			margin.TranslatePoint(new Point(4.0, rowTop), root)
			?? throw new InvalidOperationException("The margin is not in the coordinate space of its window.");

		var press = new PointerPressedEventArgs(
			source: margin,
			pointer: new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true),
			rootVisual: root,
			rootVisualPosition: rootPosition,
			timestamp: 0UL,
			properties: new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
			modifiers: KeyModifiers.None
		);

		margin.RaiseEvent(press);

		return press.Handled;
	}

	[TestMethod]
	public void ChevronPenProperty_NullValue_IsRejected()
	{
		var margin = new FoldingChevronMargin();
		Assert.ThrowsExactly<ArgumentException>(() => margin.SetValue(FoldingChevronMargin.ChevronPenProperty, null!));
	}

	[TestMethod]
	public void ChevronPenProperty_Default_IsTheSamplePen()
	{
		var margin = new FoldingChevronMargin();
		Assert.AreSame(FoldingChevronMargin.SampleChevronPen, margin.GetValue(FoldingChevronMargin.ChevronPenProperty));
	}
}
