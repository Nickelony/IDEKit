using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// The AvaloniaEdit binding of the shared <see cref="LineStatusIconMarginBaseTestsBase"/> icon-margin scenarios;
/// it supplies the empty-geometry, draw-pass, and drawing hooks, and raises the pointer events that drive
/// the hover preview.
/// </summary>
[AvaloniaTestClass]
public sealed class LineStatusIconMarginBaseTests : LineStatusIconMarginBaseTestsBase
{
	private static readonly Geometry s_iconGeometry = new RectangleGeometry(new Rect(x: 0.0, y: 0.0, width: 10.0, height: 9.0));

	protected override void AssertDefaultIconGeometryIsEmpty(LineStatusIconMarginBase margin)
	{
		// Avalonia's Geometry.Empty is a distinct StreamGeometry instance, so the default is asserted through empty bounds
		// rather than singleton identity.
		Rect bounds = margin.IconGeometry.Bounds;

		Assert.AreEqual(0.0, bounds.Width);
		Assert.AreEqual(0.0, bounds.Height);
	}

	protected override DrawingGroup? DrawMarker(LineStatusIconMarginBase margin, VisualLine visualLine)
	{
		// Avalonia has no DrawingVisual/RenderOpen; a DrawingGroup captures the same recorded drawing
		// content and exposes an empty Children collection when the margin drew nothing.
		var drawing = new DrawingGroup();

		using (DrawingContext drawingContext = drawing.Open())
			margin.DrawMarker(drawingContext, visualLine, 0.0);

		return drawing.Children.Count == 0 ? null : drawing;
	}

	protected override void AssertDrawingPaints(DrawingGroup drawing)
	{
		Rect bounds = drawing.GetBounds();

		Assert.IsGreaterThan(0.0, bounds.Width);
		Assert.IsGreaterThan(0.0, bounds.Height);
	}

	protected override Geometry CreateCacheableIconGeometry(Rect bounds) => new RectangleGeometry(bounds);

	protected override Rect GetDrawingBounds(DrawingGroup drawing) => drawing.GetBounds();

	[TestMethod]
	public void DrawHoverPreview_PointerOnAnUnmarkedRow_DrawsThePreview()
	{
		var margin = new MarkedIconMargin { HoverPreviewOpacity = 0.4, IconGeometry = s_iconGeometry };
		var editor = new TextEditor { Document = new TextDocument("one\r\ntwo\r\nthree"), FontSize = 12.0 };

		using var host = new HostedMarginTestHost(editor, margin);

		VisualLine secondLine = editor.TextArea.TextView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);

		// Nothing is previewed before the pointer reaches the margin.
		Assert.IsNull(DrawHoverPreview(margin));

		RaisePointerMoved(margin, GetRowPosition(secondLine));

		DrawingGroup? drawing = DrawHoverPreview(margin);

		Assert.IsNotNull(drawing);
		Assert.IsGreaterThan(0.0, drawing.GetBounds().Width);
	}

	[TestMethod]
	public void DrawHoverPreview_MarkedRowAndPointerExit_DrawNothing()
	{
		var margin = new MarkedIconMargin { HoverPreviewOpacity = 0.4, IconGeometry = s_iconGeometry };
		var editor = new TextEditor { Document = new TextDocument("one\r\ntwo\r\nthree"), FontSize = 12.0 };

		using var host = new HostedMarginTestHost(editor, margin);

		VisualLine firstLine = editor.TextArea.TextView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 1);
		Point firstRow = GetRowPosition(firstLine);

		// The marked row keeps its marker instead of a preview.
		RaisePointerMoved(margin, firstRow);
		Assert.IsNull(DrawHoverPreview(margin));

		// The next row carries no marker, so it previews the icon.
		RaisePointerMoved(margin, new Point(firstRow.X, firstRow.Y + firstLine.Height));
		Assert.IsNotNull(DrawHoverPreview(margin));

		RaisePointerExited(margin);
		Assert.IsNull(DrawHoverPreview(margin));
	}

	[TestMethod]
	public void DrawHoverPreview_ZeroOpacity_DrawsNothingOnAnUnmarkedRow()
	{
		var margin = new MarkedIconMargin { HoverPreviewOpacity = 0.4, IconGeometry = s_iconGeometry };
		var editor = new TextEditor { Document = new TextDocument("one\r\ntwo\r\nthree"), FontSize = 12.0 };

		using var host = new HostedMarginTestHost(editor, margin);

		VisualLine secondLine = editor.TextArea.TextView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);

		RaisePointerMoved(margin, GetRowPosition(secondLine));
		Assert.IsNotNull(DrawHoverPreview(margin));

		margin.HoverPreviewOpacity = 0.0;

		Assert.IsNull(DrawHoverPreview(margin));
	}

	[TestMethod]
	public void DrawHoverPreview_AfterScroll_PreviewFollowsThePointer()
	{
		var margin = new MarkedIconMargin { HoverPreviewOpacity = 0.4, IconGeometry = s_iconGeometry };
		var editor = new TextEditor { Document = new TextDocument(string.Join("\r\n", Enumerable.Repeat("line", 300))), FontSize = 12.0 };

		using var host = new HostedMarginTestHost(editor, margin);

		VisualLine secondLine = editor.TextArea.TextView.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 2);
		Point rowPosition = GetRowPosition(secondLine);

		RaisePointerMoved(margin, rowPosition);
		Assert.IsNotNull(DrawHoverPreview(margin));

		// The pointer rests where it was while the text scrolls, so the preview moves to the line that is now under it.
		editor.ScrollToLine(150);
		editor.UpdateLayout();

		TextView textView = editor.TextArea.TextView;
		VisualLine? lineUnderPointer = textView.GetVisualLineFromVisualTop(rowPosition.Y + textView.VerticalOffset);

		Assert.IsNotNull(lineUnderPointer);
		Assert.AreNotEqual(2, lineUnderPointer.FirstDocumentLine.LineNumber);

		DrawingGroup? drawing = DrawHoverPreview(margin);

		Assert.IsNotNull(drawing);

		double lineTop = lineUnderPointer.VisualTop - textView.VerticalOffset;
		Rect bounds = drawing.GetBounds();

		Assert.IsGreaterThanOrEqualTo(lineTop, bounds.Top);
		Assert.IsLessThanOrEqualTo(lineTop + lineUnderPointer.Height, bounds.Bottom);
	}

	private static Point GetRowPosition(VisualLine visualLine) =>
		new(4.0, visualLine.GetTextLineVisualYPosition(visualLine.TextLines[0], VisualYPosition.TextTop) + 2.0);

	private static void RaisePointerMoved(LineStatusIconMarginBase margin, Point position)
	{
		margin.RaiseEvent(
			new PointerEventArgs(
				routedEvent: InputElement.PointerMovedEvent,
				source: margin,
				pointer: null!,
				rootVisual: margin,
				rootVisualPosition: position,
				timestamp: 0,
				properties: default,
				modifiers: KeyModifiers.None
			)
		);
	}

	private static void RaisePointerExited(LineStatusIconMarginBase margin)
	{
		margin.RaiseEvent(
			new PointerEventArgs(
				routedEvent: InputElement.PointerExitedEvent,
				source: margin,
				pointer: null!,
				rootVisual: margin,
				rootVisualPosition: default,
				timestamp: 0,
				properties: default,
				modifiers: KeyModifiers.None
			)
		);
	}

	private static DrawingGroup? DrawHoverPreview(LineStatusIconMarginBase margin)
	{
		var drawing = new DrawingGroup();

		using (DrawingContext drawingContext = drawing.Open())
			margin.DrawHoverPreview(drawingContext);

		return drawing.Children.Count > 0 ? drawing : null;
	}

	/// <summary>An icon margin that marks one line, so the other rows are the ones a preview reaches.</summary>
	private sealed class MarkedIconMargin : LineStatusIconMarginBase
	{
		protected override IReadOnlyList<int> GetMarkedLineNumbers() => [1];
	}
}
