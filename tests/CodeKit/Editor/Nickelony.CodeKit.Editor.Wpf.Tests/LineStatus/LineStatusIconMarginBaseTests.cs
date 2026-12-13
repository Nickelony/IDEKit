using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// The AvalonEdit binding of the shared <see cref="LineStatusIconMarginBaseTestsBase"/> icon-margin scenarios;
/// it supplies the WPF empty-geometry, draw-pass, and drawing hooks, and presses the margin with a scripted pointer
/// over it.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class LineStatusIconMarginBaseTests : LineStatusIconMarginBaseTestsBase
{
	private readonly ScriptedPointer _pointer = new();

	protected override void AssertDefaultIconGeometryIsEmpty(LineStatusIconMarginBase margin)
	{
		Assert.AreSame(Geometry.Empty, margin.IconGeometry);
		Assert.IsTrue(margin.IconGeometry.Bounds.IsEmpty);
	}

	protected override DrawingGroup? DrawMarker(LineStatusIconMarginBase margin, VisualLine visualLine)
	{
		var visual = new DrawingVisual();

		using (DrawingContext drawingContext = visual.RenderOpen())
			margin.DrawMarker(drawingContext, visualLine, 0.0);

		return visual.Drawing;
	}

	protected override void AssertDrawingPaints(DrawingGroup drawing) => Assert.IsFalse(drawing.Bounds.IsEmpty);

	protected override Geometry CreateCacheableIconGeometry(Rect bounds)
	{
		var geometry = new RectangleGeometry(bounds);
		geometry.Freeze();

		return geometry;
	}

	protected override Rect GetDrawingBounds(DrawingGroup drawing) => drawing.Bounds;

	[TestMethod]
	public void DrawMarker_UnfrozenGeometryMutatedBetweenPasses_DrawsTheMutatedBounds()
	{
		var margin = new MarkedIconMargin();
		var geometry = new RectangleGeometry(new Rect(x: 0.0, y: 0.0, width: 10.0, height: 9.0));
		var editor = new TextEditor { Document = new TextDocument("one\r\ntwo"), FontSize = 12.0 };

		margin.IconGeometry = geometry;

		using var host = new HostedMarginTestHost(editor, margin);

		VisualLine firstLine = editor.TextArea.TextView.VisualLines[0];

		Assert.IsFalse(geometry.IsFrozen, "The premise: a mutable geometry is not cached.");
		Assert.AreEqual(9.0, GetDrawingBounds(DrawMarker(margin, firstLine)!).Height, 0.001);

		// The mutated bounds reach the next pass.
		geometry.Rect = new Rect(x: 0.0, y: 0.0, width: 10.0, height: 6.0);

		Assert.AreEqual(6.0, GetDrawingBounds(DrawMarker(margin, firstLine)!).Height, 0.001);
	}

	[DataRow(true, DisplayName = "TheClickActionHandlesIt")]
	[DataRow(false, DisplayName = "TheClickActionDeclinesIt")]
	[TestMethod]
	public void MouseLeftButtonDown_OverALine_ReportsThePressHandledOnlyWhenTheClickActionHandlesIt(bool clickActionHandles)
	{
		var margin = new PressRecordingMargin(_pointer.Primitives) { Handles = clickActionHandles };
		var editor = new TextEditor { Document = new TextDocument("one\r\ntwo\r\nthree"), FontSize = 12.0 };

		using HostWindow window = TestHost.ShowEditorWithMargin(editor, margin);

		Assert.IsNotEmpty(editor.TextArea.TextView.VisualLines);

		VisualLine secondLine = editor.TextArea.TextView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);
		var position = new Point(4.0, secondLine.GetTextLineVisualYPosition(secondLine.TextLines[0], VisualYPosition.TextTop) + 2.0);

		_pointer.PlaceOver(margin, position);

		MouseButtonEventArgs press = RaiseLeftButtonDown(margin);

		// The handler reads the position through the pointer that the margin was given, so the second line resolves.
		Assert.AreEqual(1, margin.ClickCount);
		Assert.AreEqual(2, margin.ClickedLineNumber);
		Assert.AreEqual(clickActionHandles, press.Handled);
	}

	[TestMethod]
	public void MouseLeftButtonDown_BelowTheLastLine_LeavesThePressUnhandled()
	{
		var margin = new PressRecordingMargin(_pointer.Primitives) { Handles = true };
		var editor = new TextEditor { Document = new TextDocument("one\r\ntwo\r\nthree"), FontSize = 12.0 };

		using HostWindow window = TestHost.ShowEditorWithMargin(editor, margin);

		Assert.IsNotEmpty(editor.TextArea.TextView.VisualLines);

		VisualLine lastLine = editor.TextArea.TextView.VisualLines[^1];
		double belowTheText = lastLine.VisualTop + lastLine.Height + 40.0;

		_pointer.PlaceOver(margin, new Point(4.0, belowTheText));

		MouseButtonEventArgs press = RaiseLeftButtonDown(margin);

		Assert.AreEqual(0, margin.ClickCount);
		Assert.IsFalse(press.Handled);
	}

	[TestMethod]
	public void DrawHoverPreview_PointerOnAnUnmarkedRow_DrawsThePreview()
	{
		var margin = new MarkedIconMargin(_pointer.Primitives) { HoverPreviewOpacity = 0.4, IconGeometry = CreateIconGeometry() };

		var editor = new TextEditor { Document = new TextDocument("one\r\ntwo\r\nthree"), FontSize = 12.0 };

		using HostWindow window = TestHost.ShowEditorWithMargin(editor, margin);

		margin.UpdateLayout();

		VisualLine secondLine = editor.TextArea.TextView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);
		var position = new Point(4.0, secondLine.GetTextLineVisualYPosition(secondLine.TextLines[0], VisualYPosition.TextTop) + 2.0);

		// Nothing is previewed before the pointer reaches the margin.
		Assert.IsNull(DrawHoverPreview(margin));

		MovePointerOver(margin, position);

		Assert.IsNotNull(DrawHoverPreview(margin), "The margin previews its icon on the row under the pointer.");
	}

	[TestMethod]
	public void DrawHoverPreview_ZeroOpacity_DrawsNothingOnAnUnmarkedRow()
	{
		var margin = new MarkedIconMargin(_pointer.Primitives) { HoverPreviewOpacity = 0.4, IconGeometry = CreateIconGeometry() };

		var editor = new TextEditor { Document = new TextDocument("one\r\ntwo\r\nthree"), FontSize = 12.0 };

		using HostWindow window = TestHost.ShowEditorWithMargin(editor, margin);

		margin.UpdateLayout();

		VisualLine secondLine = editor.TextArea.TextView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);
		var position = new Point(4.0, secondLine.GetTextLineVisualYPosition(secondLine.TextLines[0], VisualYPosition.TextTop) + 2.0);

		MovePointerOver(margin, position);

		Assert.IsNotNull(DrawHoverPreview(margin));

		margin.HoverPreviewOpacity = 0.0;

		Assert.IsNull(DrawHoverPreview(margin));
	}

	[TestMethod]
	public void DrawHoverPreview_AfterScroll_PreviewFollowsThePointer()
	{
		var margin = new MarkedIconMargin(_pointer.Primitives) { HoverPreviewOpacity = 0.4, IconGeometry = CreateIconGeometry() };

		var editor = new TextEditor { Document = new TextDocument(string.Join("\r\n", Enumerable.Repeat("line", 300))), FontSize = 12.0 };

		using HostWindow window = TestHost.ShowEditorWithMargin(editor, margin);

		margin.UpdateLayout();

		VisualLine secondLine = editor.TextArea.TextView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);
		var position = new Point(4.0, secondLine.GetTextLineVisualYPosition(secondLine.TextLines[0], VisualYPosition.TextTop) + 2.0);

		MovePointerOver(margin, position);

		Assert.IsNotNull(DrawHoverPreview(margin));

		// The pointer rests where it was while the text scrolls, so the preview moves to the line that is now under it.
		editor.ScrollToLine(150);
		editor.UpdateLayout();

		TextView textView = editor.TextArea.TextView;
		VisualLine? lineUnderPointer = textView.GetVisualLineFromVisualTop(position.Y + textView.VerticalOffset);

		Assert.IsNotNull(lineUnderPointer);
		Assert.AreNotEqual(2, lineUnderPointer.FirstDocumentLine.LineNumber);

		DrawingGroup? drawing = DrawHoverPreview(margin);

		Assert.IsNotNull(drawing);

		double lineTop = lineUnderPointer.VisualTop - textView.VerticalOffset;

		Assert.IsGreaterThanOrEqualTo(lineTop, drawing.Bounds.Top);
		Assert.IsLessThanOrEqualTo(lineTop + lineUnderPointer.Height, drawing.Bounds.Bottom);
	}

	private static Geometry CreateIconGeometry()
	{
		var geometry = new RectangleGeometry(new Rect(x: 0.0, y: 0.0, width: 10.0, height: 9.0));
		geometry.Freeze();

		return geometry;
	}

	private static DrawingGroup? DrawHoverPreview(LineStatusIconMarginBase margin)
	{
		var visual = new DrawingVisual();

		using (DrawingContext drawingContext = visual.RenderOpen())
			margin.DrawHoverPreview(drawingContext);

		DrawingGroup? drawing = visual.Drawing;

		return drawing?.Children.Count > 0 ? drawing : null;
	}

	// The pointer rests over the point and the margin sees the move, as it does when the cursor of the desktop arrives there.
	private void MovePointerOver(UIElement margin, Point position)
	{
		_pointer.PlaceOver(margin, position);
		margin.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseMoveEvent });
	}

	private static MouseButtonEventArgs RaiseLeftButtonDown(UIElement margin)
	{
		var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
		{
			RoutedEvent = UIElement.MouseLeftButtonDownEvent,
		};

		margin.RaiseEvent(press);

		return press;
	}

	private sealed class MarkedIconMargin(PointerPrimitives? pointer = null) : LineStatusIconMarginBase(pointer ?? PointerPrimitives.Default)
	{
		protected override IReadOnlyList<int> GetMarkedLineNumbers() => [1];
	}

	/// <summary>An icon margin that records the click action it receives and reports a configured result.</summary>
	private sealed class PressRecordingMargin(PointerPrimitives pointer) : LineStatusIconMarginBase(pointer)
	{
		public bool Handles { get; init; }

		public int ClickCount { get; private set; }

		public int? ClickedLineNumber { get; private set; }

		protected override IReadOnlyList<int> GetMarkedLineNumbers() => [1];

		protected override bool OnIconClicked(VisualLine visualLine, Point position)
		{
			ClickCount++;
			ClickedLineNumber = visualLine.FirstDocumentLine.LineNumber;

			return Handles;
		}
	}
}
