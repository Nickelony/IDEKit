using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// The AvaloniaEdit binding of the shared <see cref="FoldingChevronMarginTestsBase"/> scenarios;
/// it supplies the Avalonia draw-pass and chevron-counting hooks and presses the margin with a routed pointer event
/// at the pressed row.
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

	protected override void MovePointerOver(TextEditor editor, bool overGutter)
	{
		TextArea textArea = editor.TextArea;
		TopLevel root = TopLevel.GetTopLevel(textArea) ?? throw new InvalidOperationException("The text area is not in a window.");

		double textViewLeft = textArea.TextView.TranslatePoint(new Point(0.0, 0.0), textArea)?.X ?? 0.0;
		var point = new Point(overGutter ? Math.Max(1.0, textViewLeft / 2.0) : textViewLeft + 10.0, 5.0);

		Point rootPosition =
			textArea.TranslatePoint(point, root)
			?? throw new InvalidOperationException("The text area is not in the coordinate space of its window.");

		textArea.RaiseEvent(CreatePointerEvent(routedEvent: InputElement.PointerMovedEvent, source: textArea, root, rootPosition));
	}

	protected override void LeaveTextArea(TextEditor editor)
	{
		TextArea textArea = editor.TextArea;
		TopLevel root = TopLevel.GetTopLevel(textArea) ?? throw new InvalidOperationException("The text area is not in a window.");

		textArea.RaiseEvent(
			CreatePointerEvent(routedEvent: InputElement.PointerExitedEvent, source: textArea, root, rootPosition: new Point(-1.0, -1.0))
		);
	}

	private static PointerEventArgs CreatePointerEvent(RoutedEvent routedEvent, Control source, TopLevel root, Point rootPosition)
	{
		return new(
			routedEvent,
			source,
			pointer: new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true),
			rootVisual: root,
			rootVisualPosition: rootPosition,
			timestamp: 0UL,
			properties: new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other),
			modifiers: KeyModifiers.None
		);
	}

	[TestMethod]
	[DoNotParallelize]
	public void TrackPointer_WhileTheSystemAsksForNoAnimation_ShowsAndHidesTheChevronsAtOnce()
	{
		MotionPreference.AreAnimationsEnabledOverride = false;

		try
		{
			var margin = new FoldingChevronMargin();

			margin.TrackPointer();

			Assert.AreEqual(1.0, margin.GetExpandedOpacity());

			margin.ForgetPointer();

			Assert.AreEqual(0.0, margin.GetExpandedOpacity());
		}
		finally
		{
			MotionPreference.AreAnimationsEnabledOverride = null;
		}
	}

	[TestMethod]
	public void ChevronPenProperty_NullValue_ReturnsToThePenOfTheKeys()
	{
		var margin = new FoldingChevronMargin();
		IPen themed = margin.ChevronPen;

		margin.SetValue(FoldingChevronMargin.ChevronPenProperty, null);

		Assert.AreSame(themed, margin.ChevronPen);
	}

	[TestMethod]
	public void ChevronPenProperty_HasNoValueOfItsOwn() =>
		Assert.IsNull(FoldingChevronMargin.ChevronPenProperty.GetDefaultValue(typeof(FoldingChevronMargin)));
}
