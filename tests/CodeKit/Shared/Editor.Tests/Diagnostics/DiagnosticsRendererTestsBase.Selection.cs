#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

// The scenarios that pin the paint order of the underline against the selection: a selection that covers the underlined text must not hide it.
public abstract partial class DiagnosticsRendererTestsBase
{
	[TestMethod]
	public void Draw_UnderASelectionThatCoversTheRange_StillShowsTheUnderline()
	{
		var editor = new TextEditor { Document = new TextDocument("call error here"), FontSize = 14.0 };

		// An opaque selection, so a squiggle that is painted below it cannot show through.
		editor.TextArea.SelectionBrush = new SolidColorBrush(Colors.Yellow);

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		DiagnosticsRenderer renderer = CreateRenderer(
			editor.TextArea.TextView,
			new DiagnosticSegment(TextRange.FromBounds(5, 10), DiagnosticSeverity.Error)
		);

		renderer.ErrorPen = CreateFrozenPen(Colors.Magenta);
		using IDisposable overlay = renderer.AttachAboveSelection();

		var bitmap = TestBitmapRendering.PumpAndRender(editor);

		Assert.IsTrue(
			TestBitmapRendering.TryGetColorColumnBounds(bitmap, stripWidth: int.MaxValue, target: Colors.Magenta, out _, out _),
			"Premise: the underline shows without a selection."
		);

		editor.Select(0, editor.Document.TextLength);

		bitmap = TestBitmapRendering.PumpAndRender(editor);

		Assert.IsTrue(
			TestBitmapRendering.TryGetColorColumnBounds(bitmap, stripWidth: int.MaxValue, target: Colors.Yellow, out _, out _),
			"Premise: the selection is painted."
		);

		Assert.IsTrue(
			TestBitmapRendering.TryGetColorColumnBounds(bitmap, stripWidth: int.MaxValue, target: Colors.Magenta, out int minColumn, out int maxColumn),
			"Expected the underline to stay visible over the selection."
		);

		Assert.IsGreaterThan(1, maxColumn - minColumn);
	}

	[TestMethod]
	public void AttachAboveSelection_DisposedLayer_ReturnsTheDrawingToTheLayerOfTheRenderer()
	{
		var editor = new TextEditor { Document = new TextDocument("call error here"), FontSize = 14.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		DiagnosticsRenderer renderer = CreateRenderer(
			editor.TextArea.TextView,
			new DiagnosticSegment(TextRange.FromBounds(5, 10), DiagnosticSeverity.Error)
		);

		renderer.ErrorPen = CreateFrozenPen(Colors.Magenta);
		editor.TextArea.TextView.BackgroundRenderers.Add(renderer);

		IDisposable overlay = renderer.AttachAboveSelection();

		Assert.IsNull(Render(renderer, editor.TextArea.TextView), "The background pass draws nothing while the layer is attached.");

		overlay.Dispose();
		overlay.Dispose();

		Assert.IsNotNull(Render(renderer, editor.TextArea.TextView));
	}

	[TestMethod]
	public void AttachAboveSelection_AttachedLayer_ThrowsInvalidOperationException()
	{
		var editor = new TextEditor { Document = new TextDocument("call error here"), FontSize = 14.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		DiagnosticsRenderer renderer = CreateRenderer(editor.TextArea.TextView);

		using IDisposable overlay = renderer.AttachAboveSelection();

		Assert.ThrowsExactly<InvalidOperationException>(() => renderer.AttachAboveSelection());
	}
}
