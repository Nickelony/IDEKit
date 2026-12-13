using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Folding;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// The AvalonEdit binding of the shared <see cref="FoldingChevronMarginTestsBase"/> scenarios; it supplies the WPF
/// draw-pass and chevron-counting hooks and presses the margin with a scripted pointer over it.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class FoldingChevronMarginTests : FoldingChevronMarginTestsBase
{
	private readonly ScriptedPointer _pointer = new();

	protected override FoldingChevronMargin CreateMargin() => new(_pointer.Primitives);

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
		_pointer.PlaceOver(margin, new Point(4.0, rowTop));

		var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
		{
			RoutedEvent = UIElement.MouseLeftButtonDownEvent,
		};

		margin.RaiseEvent(press);

		return press.Handled;
	}

	protected override void MovePointerOver(TextEditor editor, bool overGutter)
	{
		TextArea textArea = editor.TextArea;

		double textViewLeft = textArea.TextView.TranslatePoint(new Point(0.0, 0.0), textArea).X;
		var point = new Point(overGutter ? Math.Max(1.0, textViewLeft / 2.0) : textViewLeft + 10.0, 5.0);

		_pointer.PlaceOver(textArea, point);

		var move = new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseMoveEvent };
		textArea.RaiseEvent(move);
	}

	protected override void LeaveTextArea(TextEditor editor)
	{
		var leave = new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseLeaveEvent };
		editor.TextArea.RaiseEvent(leave);
	}

	[TestMethod]
	public void ChevronPenProperty_NullSetValue_ReturnsToThePenOfTheKeys()
	{
		var margin = new FoldingChevronMargin();
		Pen themed = margin.ChevronPen;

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
