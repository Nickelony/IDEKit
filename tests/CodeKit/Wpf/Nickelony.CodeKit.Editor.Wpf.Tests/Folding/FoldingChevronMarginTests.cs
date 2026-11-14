using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Folding;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// The AvalonEdit binding of the shared <see cref="FoldingChevronMarginTestsBase"/> scenarios; it supplies the WPF draw-pass and chevron-counting
/// hooks and presses the margin with the real cursor over it.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class FoldingChevronMarginTests : FoldingChevronMarginTestsBase
{
	protected override DrawingGroup? Draw(FoldingChevronMargin margin)
	{
		var visual = new DrawingVisual();

		using (DrawingContext drawingContext = visual.RenderOpen())
			margin.Draw(drawingContext);

		DrawingGroup? drawing = visual.Drawing;

		return drawing?.Children.Count > 0 ? drawing : null;
	}

	protected override int CountChevrons(DrawingGroup drawing) => drawing.Children.Count;

	protected override bool Press(FoldingChevronMargin margin, double rowTop)
	{
		using (TestCursor.MoveOver(margin, new Point(4.0, rowTop)))
		{
			var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
			{
				RoutedEvent = UIElement.MouseLeftButtonDownEvent,
			};

			margin.RaiseEvent(press);
			return press.Handled;
		}
	}

	[TestMethod]
	public void ChevronPenProperty_NullSetValue_ReturnsToThePenOfTheKeys()
	{
		var margin = new FoldingChevronMargin();
		var themed = margin.ChevronPen;

		margin.SetValue(FoldingChevronMargin.ChevronPenProperty, null);

		Assert.AreSame(themed, margin.ChevronPen);
	}

	[TestMethod]
	public void ChevronPenProperty_Metadata_AffectsRenderAndHasNoValueOfItsOwn()
	{
		var metadata = (FrameworkPropertyMetadata)FoldingChevronMargin.ChevronPenProperty.GetMetadata(typeof(FoldingChevronMargin));

		Assert.IsNull(metadata.DefaultValue);
		Assert.IsTrue(metadata.AffectsRender);
		Assert.IsFalse(metadata.AffectsMeasure);
	}
}
